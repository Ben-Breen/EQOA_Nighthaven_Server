-- MySQL 8.4. Apply once, after create_nighthaven_accounts.sql, in fail-fast batch mode.
USE nighthaven_accounts;

CREATE TABLE gm_worlds (
    world_id VARCHAR(32) CHARACTER SET ascii COLLATE ascii_bin PRIMARY KEY
) ENGINE = InnoDB;

INSERT INTO gm_worlds VALUES ('nighthaven'), ('grease_monkey');

CREATE TABLE gm_provisioning_operators (
    mysql_username VARCHAR(32) CHARACTER SET ascii COLLATE ascii_bin PRIMARY KEY,
    account_id VARBINARY(128) NOT NULL UNIQUE,
    enabled BOOLEAN NOT NULL DEFAULT TRUE,
    FOREIGN KEY (account_id) REFERENCES accounts (account_id) ON DELETE RESTRICT,
    CHECK (enabled IN (0, 1))
) ENGINE = InnoDB;

CREATE TABLE gm_provisioning_scopes (
    mysql_username VARCHAR(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    world_id VARCHAR(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    PRIMARY KEY (mysql_username, world_id),
    FOREIGN KEY (mysql_username) REFERENCES gm_provisioning_operators (mysql_username),
    FOREIGN KEY (world_id) REFERENCES gm_worlds (world_id)
) ENGINE = InnoDB;

CREATE TABLE gm_authorizations (
    account_id VARBINARY(128) NOT NULL,
    world_id VARCHAR(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    status ENUM('active', 'suspended', 'revoked') NOT NULL,
    authorization_version BIGINT UNSIGNED NOT NULL DEFAULT 1,
    PRIMARY KEY (account_id, world_id),
    FOREIGN KEY (account_id) REFERENCES accounts (account_id) ON DELETE RESTRICT,
    FOREIGN KEY (world_id) REFERENCES gm_worlds (world_id),
    CHECK (authorization_version > 0)
) ENGINE = InnoDB;

CREATE TABLE gm_role_capabilities (
    capability VARCHAR(64) CHARACTER SET ascii COLLATE ascii_bin PRIMARY KEY
) ENGINE = InnoDB;

INSERT INTO gm_role_capabilities VALUES
    ('gm.duty'), ('gm.display'), ('moderation.warn'), ('moderation.mute'),
    ('moderation.kick'), ('moderation.reports.read');

CREATE TABLE gm_provisioning_audit (
    request_id BINARY(16) PRIMARY KEY,
    occurred_at_utc DATETIME(6) NOT NULL,
    actor_account_id VARBINARY(128) NOT NULL,
    actor_mysql_identity VARCHAR(288) CHARACTER SET utf8mb4 NOT NULL,
    target_account_id VARBINARY(128) NOT NULL,
    world_id VARCHAR(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    outcome ENUM('granted', 'created', 'already_verified') NOT NULL,
    approval_ref VARCHAR(96) CHARACTER SET ascii COLLATE ascii_bin NOT NULL
) ENGINE = InnoDB;

CREATE USER 'nighthaven_gm_routine'@'localhost' ACCOUNT LOCK;
GRANT SELECT, INSERT ON nighthaven_accounts.accounts TO 'nighthaven_gm_routine'@'localhost';
GRANT SELECT (account_id), INSERT (account_id, password_hash)
    ON nighthaven_accounts.account_credentials TO 'nighthaven_gm_routine'@'localhost';
GRANT SELECT, INSERT ON nighthaven_accounts.gm_authorizations TO 'nighthaven_gm_routine'@'localhost';
GRANT SELECT ON nighthaven_accounts.gm_role_capabilities TO 'nighthaven_gm_routine'@'localhost';
GRANT SELECT ON nighthaven_accounts.gm_provisioning_operators TO 'nighthaven_gm_routine'@'localhost';
GRANT SELECT ON nighthaven_accounts.gm_provisioning_scopes TO 'nighthaven_gm_routine'@'localhost';
GRANT SELECT, INSERT ON nighthaven_accounts.gm_provisioning_audit TO 'nighthaven_gm_routine'@'localhost';

-- Read contract for the authenticated dashboard and server command dispatcher.
CREATE DEFINER = 'nighthaven_gm_routine'@'localhost' SQL SECURITY DEFINER VIEW active_gm_authorizations AS
SELECT gm.account_id, gm.world_id, 'game_master' AS role, gm.authorization_version, capability
FROM gm_authorizations AS gm
JOIN accounts AS a ON a.account_id = gm.account_id AND a.enabled = TRUE
JOIN account_credentials AS c ON c.account_id = a.account_id
CROSS JOIN gm_role_capabilities
WHERE gm.status = 'active';

DELIMITER $$

CREATE DEFINER = 'nighthaven_gm_routine'@'localhost' PROCEDURE provision_verified_gm (
    IN p_server_uuid CHAR(36) CHARACTER SET ascii,
    IN p_request_id VARBINARY(16),
    IN p_operation VARCHAR(8) CHARACTER SET ascii COLLATE ascii_bin,
    IN p_username VARCHAR(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_as_ci,
    IN p_world_id VARCHAR(32) CHARACTER SET ascii COLLATE ascii_bin,
    IN p_approval_ref VARCHAR(96) CHARACTER SET ascii COLLATE ascii_bin,
    IN p_password_hash VARCHAR(255) CHARACTER SET ascii COLLATE ascii_bin
)
SQL SECURITY DEFINER
MODIFIES SQL DATA
BEGIN
    DECLARE v_actor VARBINARY(128);
    DECLARE v_target VARBINARY(128);
    DECLARE v_enabled BOOLEAN;
    DECLARE v_status VARCHAR(9);
    DECLARE v_outcome VARCHAR(16);
    DECLARE EXIT HANDLER FOR SQLEXCEPTION
    BEGIN
        ROLLBACK;
        RESIGNAL;
    END;

    IF NOT (p_server_uuid <=> @@server_uuid) THEN
        SIGNAL SQLSTATE '45000' SET MYSQL_ERRNO = 60001, MESSAGE_TEXT = 'Unexpected account server';
    END IF;
    IF p_operation IS NULL OR CAST(p_operation AS BINARY) NOT IN (_binary'grant', _binary'create')
        OR p_request_id IS NULL OR OCTET_LENGTH(p_request_id) <> 16
        OR p_username IS NULL OR CHAR_LENGTH(TRIM(p_username)) = 0 OR REGEXP_LIKE(p_username, '[[:cntrl:]]')
        OR p_approval_ref IS NULL
        OR NOT REGEXP_LIKE(p_approval_ref, '^[a-zA-Z0-9][a-zA-Z0-9_.:/-]{2,95}$', 'c')
        OR REGEXP_LIKE(p_approval_ref, '[^a-zA-Z0-9_.:/-]', 'c')
        OR (p_operation = 'grant' AND p_password_hash IS NOT NULL)
        OR (p_operation = 'create' AND (p_password_hash IS NULL OR LENGTH(p_password_hash) <> 97
            OR NOT REGEXP_LIKE(p_password_hash,
                '^[$]argon2id[$]v=19[$]m=19456,t=2,p=1[$][A-Za-z0-9+/]{21}[AQgw][$][A-Za-z0-9+/]{42}[AEIMQUYcgkosw048]$', 'c'))) THEN
        SIGNAL SQLSTATE '45000' SET MYSQL_ERRNO = 60002, MESSAGE_TEXT = 'Invalid provisioning request';
    END IF;

    START TRANSACTION;

    -- Operators use dedicated, non-proxied, named MySQL logins.
    SELECT o.account_id INTO v_actor
    FROM gm_provisioning_operators AS o
    JOIN gm_provisioning_scopes AS s ON s.mysql_username = o.mysql_username
        AND CAST(s.world_id AS BINARY) = CAST(p_world_id AS BINARY)
    JOIN accounts AS a ON a.account_id = o.account_id AND a.enabled = TRUE
    WHERE @@proxy_user IS NULL AND o.enabled = TRUE
        AND CAST(USER() AS BINARY) = CONCAT(CAST(o.mysql_username AS BINARY), '@', SUBSTRING_INDEX(USER(), '@', -1))
    FOR SHARE;

    IF v_actor IS NULL THEN
        SIGNAL SQLSTATE '45000' SET MYSQL_ERRNO = 60003, MESSAGE_TEXT = 'Operator lacks world scope';
    END IF;

    SELECT account_id, enabled INTO v_target, v_enabled FROM accounts WHERE username = p_username FOR SHARE;

    IF p_operation = 'create' THEN
        IF v_target IS NOT NULL THEN
            SIGNAL SQLSTATE '45000' SET MYSQL_ERRNO = 60004, MESSAGE_TEXT = 'Account already exists';
        END IF;
        SET v_target = RANDOM_BYTES(16);
        INSERT INTO accounts (account_id, username, enabled, created_at_utc)
        VALUES (v_target, p_username, TRUE, UTC_TIMESTAMP(6));
        INSERT INTO account_credentials (account_id, password_hash) VALUES (v_target, p_password_hash);
        SET v_outcome = 'created';
    ELSE
        IF v_target IS NULL THEN
            SIGNAL SQLSTATE '45000' SET MYSQL_ERRNO = 60005, MESSAGE_TEXT = 'Account does not exist';
        END IF;
        IF v_target = v_actor THEN
            SIGNAL SQLSTATE '45000' SET MYSQL_ERRNO = 60006, MESSAGE_TEXT = 'Self-grant denied';
        END IF;
        IF v_enabled <> TRUE OR NOT EXISTS (
            SELECT 1 FROM account_credentials WHERE account_id = v_target FOR SHARE
        ) THEN
            SIGNAL SQLSTATE '45000' SET MYSQL_ERRNO = 60007, MESSAGE_TEXT = 'Account cannot receive a grant';
        END IF;
        SELECT status INTO v_status FROM gm_authorizations
        WHERE account_id = v_target AND world_id = p_world_id FOR SHARE;
        IF v_status IS NOT NULL AND v_status <> 'active' THEN
            SIGNAL SQLSTATE '45000' SET MYSQL_ERRNO = 60008, MESSAGE_TEXT = 'Existing staff restriction';
        END IF;
        SET v_outcome = IF(v_status = 'active', 'already_verified', 'granted');
    END IF;

    IF v_outcome <> 'already_verified' THEN
        INSERT INTO gm_authorizations (account_id, world_id, status) VALUES (v_target, p_world_id, 'active');
    END IF;
    INSERT INTO gm_provisioning_audit
        (request_id, occurred_at_utc, actor_account_id, actor_mysql_identity,
         target_account_id, world_id, outcome, approval_ref)
    VALUES (p_request_id, UTC_TIMESTAMP(6), v_actor, USER(), v_target, p_world_id, v_outcome, p_approval_ref);

    COMMIT;
    SELECT v_outcome AS outcome, HEX(v_target) AS account_id, p_world_id AS world_id;
END$$

CREATE DEFINER = 'nighthaven_gm_routine'@'localhost' PROCEDURE get_gm_provisioning_receipt (
    IN p_server_uuid CHAR(36) CHARACTER SET ascii,
    IN p_request_id VARBINARY(16)
)
SQL SECURITY DEFINER
READS SQL DATA
BEGIN
    IF NOT (p_server_uuid <=> @@server_uuid) THEN
        SIGNAL SQLSTATE '45000' SET MYSQL_ERRNO = 60001, MESSAGE_TEXT = 'Unexpected account server';
    END IF;
    SELECT audit.outcome, HEX(audit.target_account_id) AS account_id, audit.world_id
    FROM gm_provisioning_audit AS audit
    JOIN gm_provisioning_operators AS o ON o.account_id = audit.actor_account_id AND o.enabled = TRUE
    JOIN accounts AS a ON a.account_id = o.account_id AND a.enabled = TRUE
    WHERE audit.request_id = p_request_id AND @@proxy_user IS NULL
        AND CAST(USER() AS BINARY) = CONCAT(CAST(o.mysql_username AS BINARY), '@', SUBSTRING_INDEX(USER(), '@', -1));
END$$

DELIMITER ;

GRANT EXECUTE ON PROCEDURE nighthaven_accounts.provision_verified_gm TO 'nighthaven_gm_routine'@'localhost';
GRANT EXECUTE ON PROCEDURE nighthaven_accounts.get_gm_provisioning_receipt TO 'nighthaven_gm_routine'@'localhost';
