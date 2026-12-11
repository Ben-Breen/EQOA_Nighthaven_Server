-- MySQL 8.4. Copy one world's legacy accounts into nighthaven_accounts.
-- Run from a fresh, fail-fast connection after taking backups and stopping
-- account and character writers. Set the following values in that connection.
-- Example setup for Grease-Monkey. Replace the UUID and run this SET in the same connection:
-- SET @expected_server_uuid = '<verified MySQL server UUID>',
--     @migration_world_schema = 'nighthaven_test';

SET @nh_setup_issue = CASE
    WHEN @expected_server_uuid IS NULL
        THEN 'set_server_uuid'
    WHEN CAST(@expected_server_uuid AS BINARY) <> CAST(@@GLOBAL.server_uuid AS BINARY)
        THEN 'match_server_uuid'
    WHEN NOT COALESCE(CAST(@migration_world_schema AS BINARY) IN ('nighthaven_prod', 'nighthaven_test'), FALSE)
        THEN 'select_world_schema'
    WHEN @@SESSION.foreign_key_checks <> 1
        THEN 'enable_foreign_keys'
END;
SET @nh_migration_authorized = @nh_setup_issue IS NULL;
SET @nh_world = IF(@nh_migration_authorized, @migration_world_schema, NULL);
SET @nh_migration_error = CASE @nh_setup_issue
    WHEN 'set_server_uuid' THEN 'Set @expected_server_uuid to the verified MySQL server UUID in this connection.'
    WHEN 'match_server_uuid' THEN 'The supplied @expected_server_uuid does not match this MySQL server.'
    WHEN 'select_world_schema' THEN 'Set @migration_world_schema to nighthaven_prod or nighthaven_test.'
    WHEN 'enable_foreign_keys' THEN 'Enable foreign_key_checks in this connection before migrating accounts.'
END;
SELECT @nh_migration_error AS migration_error WHERE NOT @nh_migration_authorized;

-- A failed check raises a named MySQL constraint error in fail-fast clients.
-- Passing checks add no rows. This table exists only in the current session.
CREATE TEMPORARY TABLE nighthaven_accounts.nh_world_account_checks (
    failed_check VARCHAR(20) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    CONSTRAINT ck_nh_migration_set_server_uuid CHECK (failed_check <> 'set_server_uuid'),
    CONSTRAINT ck_nh_migration_match_server_uuid CHECK (failed_check <> 'match_server_uuid'),
    CONSTRAINT ck_nh_migration_select_world_schema CHECK (failed_check <> 'select_world_schema'),
    CONSTRAINT ck_nh_migration_enable_foreign_keys CHECK (failed_check <> 'enable_foreign_keys'),
    CONSTRAINT ck_nh_migration_schema_layout CHECK (failed_check <> 'schema_layout'),
    CONSTRAINT ck_nh_migration_username_collision CHECK (failed_check <> 'username_collision'),
    CONSTRAINT ck_nh_migration_character_ownership CHECK (failed_check <> 'character_ownership'),
    CONSTRAINT ck_nh_migration_row_counts CHECK (failed_check <> 'row_counts')
) ENGINE = InnoDB;

INSERT INTO nighthaven_accounts.nh_world_account_checks (failed_check)
SELECT @nh_setup_issue WHERE NOT @nh_migration_authorized;

SET TRANSACTION ISOLATION LEVEL SERIALIZABLE;
START TRANSACTION READ WRITE;

SELECT COUNT(*), COALESCE(SUM(TABLE_TYPE = 'BASE TABLE' AND ENGINE = 'InnoDB'), 0)
INTO @nh_local_tables, @nh_local_innodb
FROM information_schema.TABLES
WHERE CAST(TABLE_SCHEMA AS BINARY) = CAST(@nh_world AS BINARY)
  AND CAST(TABLE_NAME AS BINARY) IN ('accounts', 'account_credentials');

SET @nh_migration_error = CASE
    WHEN NOT EXISTS (
        SELECT 1 FROM information_schema.TABLES
        WHERE CAST(TABLE_SCHEMA AS BINARY) = CAST(@nh_world AS BINARY)
          AND CAST(TABLE_NAME AS BINARY) = _binary'characters'
          AND TABLE_TYPE = 'BASE TABLE' AND ENGINE = 'InnoDB'
    ) THEN 'The source schema must contain an InnoDB characters table.'
    WHEN (SELECT COUNT(*) FROM information_schema.TABLES
         WHERE CAST(TABLE_SCHEMA AS BINARY) = _binary'nighthaven_accounts'
           AND CAST(TABLE_NAME AS BINARY) IN ('accounts', 'account_credentials', 'world_account_migration')
           AND TABLE_TYPE = 'BASE TABLE' AND ENGINE = 'InnoDB') <> 3
        THEN 'Check the shared accounts, account_credentials and world_account_migration tables and read permissions.'
    WHEN @nh_local_tables <> 0 AND (@nh_local_tables <> 2 OR @nh_local_innodb <> 2)
        THEN 'A legacy source must have both InnoDB accounts and account_credentials tables.'
    WHEN @nh_local_tables = 2 AND NOT EXISTS (
        SELECT 1 FROM information_schema.COLUMNS
        WHERE CAST(TABLE_SCHEMA AS BINARY) = CAST(@nh_world AS BINARY)
          AND CAST(TABLE_NAME AS BINARY) = _binary'characters'
          AND CAST(COLUMN_NAME AS BINARY) = _binary'account_ref'
          AND DATA_TYPE = 'varbinary' AND CHARACTER_MAXIMUM_LENGTH = 128
    ) THEN 'The legacy characters table needs an account_ref VARBINARY(128) column before migration.'
    WHEN EXISTS (
        SELECT 1 FROM information_schema.TRIGGERS
        WHERE (CAST(EVENT_OBJECT_SCHEMA AS BINARY) = CAST(@nh_world AS BINARY)
               AND CAST(EVENT_OBJECT_TABLE AS BINARY) = _binary'characters')
           OR (CAST(EVENT_OBJECT_SCHEMA AS BINARY) = _binary'nighthaven_accounts'
               AND CAST(EVENT_OBJECT_TABLE AS BINARY) IN ('accounts', 'world_account_migration'))
    ) THEN 'Review the triggers on characters, shared accounts or world_account_migration before migrating.'
END;
SET @nh_layout_ok = @nh_migration_error IS NULL;
SELECT @nh_migration_error AS migration_error WHERE NOT @nh_layout_ok;
INSERT INTO nighthaven_accounts.nh_world_account_checks (failed_check)
SELECT 'schema_layout' WHERE NOT @nh_layout_ok;

-- Session-local plan. UUIDs are opaque identifiers. Explicit reviewed mappings
-- can reuse a shared identity and preserve that account's credentials/status.
CREATE TEMPORARY TABLE nighthaven_accounts.nh_world_account_plan (
    legacy_account_id BIGINT UNSIGNED NOT NULL PRIMARY KEY,
    shared_account_ref VARBINARY(128) NOT NULL UNIQUE,
    username VARCHAR(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_as_ci NOT NULL,
    created_at_utc DATETIME(6) NOT NULL,
    new_account BOOLEAN NOT NULL
) ENGINE = InnoDB;

SET @nh_statement = IF(@nh_layout_ok AND @nh_local_tables = 2, CONCAT(
    'INSERT INTO nighthaven_accounts.nh_world_account_plan ',
    '(legacy_account_id, shared_account_ref, username, created_at_utc, new_account) ',
    'SELECT a.account_id, COALESCE(m.shared_account_ref, CAST(UUID() AS BINARY)), ',
    'a.username, a.created_at_utc, m.legacy_account_id IS NULL FROM ', @nh_world, '.accounts AS a ',
    'LEFT JOIN nighthaven_accounts.world_account_migration AS m ',
    'ON CAST(m.source_schema AS BINARY) = CAST(@nh_world AS BINARY) AND m.legacy_account_id = a.account_id'
), 'DO 0');
PREPARE nh_migration FROM @nh_statement;
EXECUTE nh_migration;
DEALLOCATE PREPARE nh_migration;

SET @nh_username_conflict = EXISTS (
    SELECT 1 FROM nighthaven_accounts.nh_world_account_plan AS p
    JOIN nighthaven_accounts.accounts AS s ON s.username = p.username
    WHERE p.new_account
);
SET @nh_duplicate_username = EXISTS (
    SELECT 1 FROM nighthaven_accounts.nh_world_account_plan
    WHERE new_account GROUP BY username HAVING COUNT(*) > 1
);
SELECT 'A username collides with another account. Review the mapping or resolve the name conflict.' AS migration_error
WHERE @nh_username_conflict OR @nh_duplicate_username;
INSERT INTO nighthaven_accounts.nh_world_account_checks (failed_check)
SELECT 'username_collision' WHERE @nh_username_conflict OR @nh_duplicate_username;

SET @nh_chars_to_link = 0, @nh_ownership_ok = 0;
SET @nh_statement = IF(@nh_layout_ok AND @nh_local_tables = 2, CONCAT(
    'SELECT NOT EXISTS (SELECT 1 FROM ', @nh_world, '.characters AS c ',
    'LEFT JOIN nighthaven_accounts.nh_world_account_plan AS p ON p.legacy_account_id = c.account_id ',
    'WHERE p.legacy_account_id IS NULL OR (c.account_ref IS NOT NULL ',
    'AND c.account_ref <> p.shared_account_ref)) INTO @nh_ownership_ok'
), 'SET @nh_ownership_ok = 1');
PREPARE nh_migration FROM @nh_statement;
EXECUTE nh_migration;
DEALLOCATE PREPARE nh_migration;
SELECT 'A character has a missing or conflicting account mapping. Review character ownership.' AS migration_error
WHERE NOT @nh_ownership_ok;
INSERT INTO nighthaven_accounts.nh_world_account_checks (failed_check)
SELECT 'character_ownership' WHERE NOT @nh_ownership_ok;

SET @nh_write = @nh_migration_authorized AND @nh_layout_ok AND @nh_ownership_ok
    AND NOT @nh_username_conflict AND NOT @nh_duplicate_username;
SET @nh_statement = IF(@nh_write AND @nh_local_tables = 2,
    CONCAT('SELECT COUNT(*) INTO @nh_chars_to_link FROM ', @nh_world, '.characters WHERE account_ref IS NULL FOR UPDATE'),
    'DO 0');
PREPARE nh_migration FROM @nh_statement;
EXECUTE nh_migration;
DEALLOCATE PREPARE nh_migration;
SELECT COUNT(*) INTO @nh_accounts_to_create FROM nighthaven_accounts.nh_world_account_plan WHERE new_account;

-- The two inserts and character backfill commit together. New accounts stay
-- disabled until Argon2id enrollment. The source credentials are never read.
INSERT INTO nighthaven_accounts.accounts (account_id, username, created_at_utc, enabled)
SELECT shared_account_ref, username, created_at_utc, FALSE
FROM nighthaven_accounts.nh_world_account_plan WHERE @nh_write AND new_account;
SET @nh_accounts_created = ROW_COUNT();

INSERT INTO nighthaven_accounts.world_account_migration (source_schema, legacy_account_id, shared_account_ref)
SELECT @nh_world, legacy_account_id, shared_account_ref
FROM nighthaven_accounts.nh_world_account_plan WHERE @nh_write AND new_account;
SET @nh_mappings_created = ROW_COUNT();

SET @nh_statement = IF(@nh_write AND @nh_local_tables = 2, CONCAT(
    'UPDATE ', @nh_world, '.characters AS c ',
    'JOIN nighthaven_accounts.nh_world_account_plan AS p ON p.legacy_account_id = c.account_id ',
    'SET c.account_ref = p.shared_account_ref, c.updated_at_utc = c.updated_at_utc ',
    'WHERE c.account_ref IS NULL'
), 'DO 0');
PREPARE nh_migration FROM @nh_statement;
EXECUTE nh_migration;
SET @nh_chars_linked = ROW_COUNT();
DEALLOCATE PREPARE nh_migration;

SET @nh_verified = @nh_write AND @nh_accounts_created = @nh_accounts_to_create
    AND @nh_mappings_created = @nh_accounts_to_create AND @nh_chars_linked = @nh_chars_to_link;
SET @nh_statement = IF(@nh_verified, 'COMMIT', 'DO 0');
PREPARE nh_migration FROM @nh_statement;
EXECUTE nh_migration;
DEALLOCATE PREPARE nh_migration;
ROLLBACK;
DROP TEMPORARY TABLE nighthaven_accounts.nh_world_account_plan;
SELECT 'Migration rolled back. Compare the planned and written row counts before retrying.' AS migration_error
WHERE NOT COALESCE(@nh_verified, FALSE);
INSERT INTO nighthaven_accounts.nh_world_account_checks (failed_check)
SELECT 'row_counts' WHERE NOT COALESCE(@nh_verified, FALSE);
DROP TEMPORARY TABLE nighthaven_accounts.nh_world_account_checks;

SELECT @nh_world AS world_schema, @nh_accounts_created AS accounts_created,
       @nh_mappings_created AS mappings_created, @nh_chars_linked AS characters_linked
WHERE @nh_verified;
