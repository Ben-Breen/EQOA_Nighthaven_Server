-- Data-only reset for the current nighthaven_test schema on MySQL 8.4.
-- Use a fresh mysql batch connection with stop-on-error after a verified
-- backup and restore drill. Stop application writers and schema changes first.
-- The maintenance account needs full schema and trigger visibility plus PROCESS
-- for the InnoDB foreign-key check.
--
-- Supply these as a single mysql --init-command and use a separate
-- --execute argument containing only the source command. Disable reconnect.
-- SET @expected_server_uuid = '<verified UUID>', @reset_nighthaven_test = 'ERASE_nighthaven_test';

SET @nh_reset_authorized = COALESCE(
    CAST(@expected_server_uuid AS BINARY) = CAST(@@GLOBAL.server_uuid AS BINARY)
    AND CAST(@reset_nighthaven_test AS BINARY) = _binary'ERASE_nighthaven_test'
    AND @@SESSION.foreign_key_checks = 1,
    0
);
SET @reset_nighthaven_test = NULL;

-- An invalid prepared statement makes a failed check surface as a batch error.
-- Consume the authorization above so a second source requires a fresh confirmation.
SET @nh_reset_statement = IF(@nh_reset_authorized,
    'DO 0', 'NIGHTHAVEN_TEST_RESET_BLOCKED_CHECK_UUID_CONFIRMATION_AND_FOREIGN_KEYS');
PREPARE nh_reset_guard FROM @nh_reset_statement;
EXECUTE nh_reset_guard;
DEALLOCATE PREPARE nh_reset_guard;

SET @nh_reset_scope_ok = 0;
SET TRANSACTION ISOLATION LEVEL SERIALIZABLE;
START TRANSACTION READ WRITE;

-- Hold the table metadata and row locks through the scope check and deletes.
SELECT COUNT(*) INTO @nh_reset_accounts_before FROM nighthaven_test.accounts FOR UPDATE;
SELECT COUNT(*) INTO @nh_reset_credentials_before FROM nighthaven_test.account_credentials FOR UPDATE;
SELECT COUNT(*) INTO @nh_reset_characters_before FROM nighthaven_test.characters FOR UPDATE;

SET @nh_reset_scope_ok =
    (SELECT COUNT(*) = SUM(
                TABLE_TYPE = 'BASE TABLE' AND ENGINE = 'InnoDB'
                AND CAST(TABLE_NAME AS BINARY) IN ('accounts', 'account_credentials', 'characters', 'world_metadata')
            ) AND
            SUM(
                TABLE_TYPE = 'BASE TABLE' AND ENGINE = 'InnoDB'
                AND CAST(TABLE_NAME AS BINARY) IN ('accounts', 'account_credentials', 'characters')
            ) = 3
     FROM information_schema.TABLES
     WHERE CAST(TABLE_SCHEMA AS BINARY) = _binary'nighthaven_test')
    AND NOT EXISTS (
        SELECT 1 FROM information_schema.TRIGGERS
        WHERE CAST(EVENT_OBJECT_SCHEMA AS BINARY) = _binary'nighthaven_test'
    )
    AND NOT EXISTS (
        SELECT 1 FROM information_schema.INNODB_FOREIGN
        WHERE CAST(REF_NAME AS BINARY) IN (
            'nighthaven_test/accounts', 'nighthaven_test/account_credentials', 'nighthaven_test/characters'
        )
        AND CAST(FOR_NAME AS BINARY) NOT IN (
            'nighthaven_test/accounts', 'nighthaven_test/account_credentials', 'nighthaven_test/characters'
        )
    );

SET @nh_reset_statement = IF(@nh_reset_scope_ok,
    'DO 0', 'NIGHTHAVEN_TEST_RESET_BLOCKED_CHECK_TABLES_TRIGGERS_AND_FOREIGN_KEYS');
PREPARE nh_reset_guard FROM @nh_reset_statement;
EXECUTE nh_reset_guard;
DEALLOCATE PREPARE nh_reset_guard;

SELECT @nh_reset_accounts_before AS accounts_before,
       @nh_reset_credentials_before AS account_credentials_before,
       @nh_reset_characters_before AS characters_before;

-- Clear children before accounts. DELETE preserves table definitions and IDs.
DELETE FROM nighthaven_test.characters WHERE @nh_reset_authorized AND @nh_reset_scope_ok;
SET @nh_reset_characters_deleted = ROW_COUNT();
DELETE FROM nighthaven_test.account_credentials WHERE @nh_reset_authorized AND @nh_reset_scope_ok;
SET @nh_reset_credentials_deleted = ROW_COUNT();
DELETE FROM nighthaven_test.accounts WHERE @nh_reset_authorized AND @nh_reset_scope_ok;
SET @nh_reset_accounts_deleted = ROW_COUNT();

SELECT COUNT(*) INTO @nh_reset_accounts_after FROM nighthaven_test.accounts;
SELECT COUNT(*) INTO @nh_reset_credentials_after FROM nighthaven_test.account_credentials;
SELECT COUNT(*) INTO @nh_reset_characters_after FROM nighthaven_test.characters;

SET @nh_reset_verified = @nh_reset_authorized AND @nh_reset_scope_ok
    AND @nh_reset_accounts_deleted = @nh_reset_accounts_before
    AND @nh_reset_credentials_deleted = @nh_reset_credentials_before
    AND @nh_reset_characters_deleted = @nh_reset_characters_before
    AND @nh_reset_accounts_after = 0
    AND @nh_reset_credentials_after = 0
    AND @nh_reset_characters_after = 0;

SET @nh_reset_statement = IF(@nh_reset_verified, 'COMMIT', 'DO 0');
PREPARE nh_reset_finish FROM @nh_reset_statement;
EXECUTE nh_reset_finish;
DEALLOCATE PREPARE nh_reset_finish;
-- On an unsuccessful verification the transaction is still open.
ROLLBACK;

SET @nh_reset_statement = IF(@nh_reset_verified,
    'DO 0', 'NIGHTHAVEN_TEST_RESET_ROLLED_BACK_CHECK_ROW_COUNTS');
PREPARE nh_reset_guard FROM @nh_reset_statement;
EXECUTE nh_reset_guard;
DEALLOCATE PREPARE nh_reset_guard;

SELECT @nh_reset_accounts_after AS accounts_after,
       @nh_reset_credentials_after AS account_credentials_after,
       @nh_reset_characters_after AS characters_after;
