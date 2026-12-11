-- Run as a MySQL administrator after add_gm_provisioning.sql.
-- The MySQL login must already exist. If its Host is localhost rather than
-- 127.0.0.1, change the host in both GRANT statements and SHOW GRANTS below.
SELECT User, Host, ssl_type, account_locked
FROM mysql.user
WHERE User = 'nighthaven_gm_provisioning';

GRANT EXECUTE ON PROCEDURE nighthaven_accounts.provision_verified_gm
    TO 'nighthaven_gm_provisioning'@'127.0.0.1';
GRANT EXECUTE ON PROCEDURE nighthaven_accounts.get_gm_provisioning_receipt
    TO 'nighthaven_gm_provisioning'@'127.0.0.1';

SHOW GRANTS FOR 'nighthaven_gm_provisioning'@'127.0.0.1';

-- Set the approved operator's shared username. NULL reuses an existing mapping.
-- Set the second option to TRUE to bootstrap a missing operator identity.
-- This creates an audit identity without a game password or GM grant.
SET @gm_operator_username = NULL;
SET @gm_create_operator_identity = FALSE;

START TRANSACTION;

INSERT INTO nighthaven_accounts.accounts (account_id, username, enabled)
SELECT RANDOM_BYTES(16), CONVERT(@gm_operator_username USING utf8mb4), TRUE
WHERE @gm_create_operator_identity = TRUE
  AND CHAR_LENGTH(CONVERT(@gm_operator_username USING utf8mb4)) BETWEEN 1 AND 64
  AND CHAR_LENGTH(TRIM(CONVERT(@gm_operator_username USING utf8mb4))) > 0
  AND NOT REGEXP_LIKE(CONVERT(@gm_operator_username USING utf8mb4), '[[:cntrl:]]')
  AND NOT EXISTS (
      SELECT 1 FROM nighthaven_accounts.accounts AS a
      WHERE a.username = CONVERT(@gm_operator_username USING utf8mb4) COLLATE utf8mb4_0900_as_ci
  )
  AND NOT EXISTS (
      SELECT 1 FROM nighthaven_accounts.gm_provisioning_operators AS o
      WHERE o.mysql_username = 'nighthaven_gm_provisioning'
  );

INSERT INTO nighthaven_accounts.gm_provisioning_operators (mysql_username, account_id)
SELECT 'nighthaven_gm_provisioning', a.account_id
FROM nighthaven_accounts.accounts AS a
WHERE a.username = CONVERT(@gm_operator_username USING utf8mb4) COLLATE utf8mb4_0900_as_ci
  AND a.enabled = TRUE
  AND NOT EXISTS (
      SELECT 1 FROM nighthaven_accounts.gm_provisioning_operators AS o
      WHERE o.mysql_username = 'nighthaven_gm_provisioning' OR o.account_id = a.account_id
  );

INSERT INTO nighthaven_accounts.gm_provisioning_scopes (mysql_username, world_id)
SELECT o.mysql_username, 'grease_monkey'
FROM nighthaven_accounts.gm_provisioning_operators AS o
JOIN nighthaven_accounts.accounts AS a ON a.account_id = o.account_id
WHERE o.mysql_username = 'nighthaven_gm_provisioning'
  AND o.enabled = TRUE
  AND a.enabled = TRUE
  AND (@gm_operator_username IS NULL OR
       a.username = CONVERT(@gm_operator_username USING utf8mb4) COLLATE utf8mb4_0900_as_ci)
  AND NOT EXISTS (
      SELECT 1 FROM nighthaven_accounts.gm_provisioning_scopes AS s
      WHERE s.mysql_username = o.mysql_username AND s.world_id = 'grease_monkey'
  );

COMMIT;

-- This reports one row even when the setup could not add a mapping or scope.
SELECT CASE
           WHEN @gm_operator_username IS NOT NULL AND a.account_id IS NOT NULL
                AND a.username <> CONVERT(@gm_operator_username USING utf8mb4) COLLATE utf8mb4_0900_as_ci
               THEN 'OPERATOR_LOGIN_MAPPED_TO_DIFFERENT_ACCOUNT'
           WHEN o.mysql_username IS NULL AND @gm_operator_username IS NULL THEN 'SET_OPERATOR_USERNAME'
           WHEN o.mysql_username IS NULL AND candidate.account_id IS NULL THEN 'SHARED_ACCOUNT_NOT_FOUND'
           WHEN o.mysql_username IS NULL AND candidate.enabled = FALSE THEN 'SHARED_ACCOUNT_DISABLED'
           WHEN o.mysql_username IS NULL THEN 'SHARED_ACCOUNT_MAPPED_TO_ANOTHER_LOGIN'
           WHEN o.enabled = FALSE THEN 'OPERATOR_MAPPING_DISABLED'
           WHEN a.enabled = FALSE THEN 'SHARED_ACCOUNT_DISABLED'
           WHEN s.world_id IS NULL THEN 'GREASE_MONKEY_SCOPE_MISSING'
           ELSE 'READY'
       END AS provisioning_status,
       a.username AS mapped_operator, o.enabled AS mapping_enabled,
       a.enabled AS account_enabled, s.world_id AS granted_world
FROM (SELECT 'nighthaven_gm_provisioning' AS mysql_username) AS expected
LEFT JOIN nighthaven_accounts.gm_provisioning_operators AS o ON o.mysql_username = expected.mysql_username
LEFT JOIN nighthaven_accounts.accounts AS a ON a.account_id = o.account_id
LEFT JOIN nighthaven_accounts.accounts AS candidate
       ON candidate.username = CONVERT(@gm_operator_username USING utf8mb4) COLLATE utf8mb4_0900_as_ci
LEFT JOIN nighthaven_accounts.gm_provisioning_scopes AS s
       ON s.mysql_username = o.mysql_username AND s.world_id = 'grease_monkey';
