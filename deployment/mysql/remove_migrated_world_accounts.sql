-- MySQL 8.4 post-migration cleanup. Run once per reviewed world in a fresh,
-- fail-fast mysql session. See the account cutover runbook for prerequisites.
-- @expected_server_uuid = verified server UUID
-- @cleanup_world_schema = 'nighthaven_prod' or 'nighthaven_test'
-- @cleanup_world_accounts = 'REMOVE_MIGRATED_WORLD_ACCOUNTS'

SET @nh_authorized = COALESCE(
    CAST(@expected_server_uuid AS BINARY) = CAST(@@GLOBAL.server_uuid AS BINARY)
    AND CAST(@cleanup_world_schema AS BINARY) IN ('nighthaven_prod', 'nighthaven_test')
    AND CAST(@cleanup_world_accounts AS BINARY) = _binary'REMOVE_MIGRATED_WORLD_ACCOUNTS'
    AND @@SESSION.foreign_key_checks = 1,
    0
);
SET @cleanup_world_accounts = NULL;
SET @nh_world = IF(@nh_authorized, @cleanup_world_schema, NULL);
SET @nh_data_ok = 0, @nh_scope_ok = 0;
SET @nh_statement = IF(@nh_authorized, 'DO 0', 'NH_ACCOUNT_CLEANUP_BLOCKED_CHECK_TARGET_AND_CONFIRMATION');
PREPARE nh_cleanup FROM @nh_statement;
EXECUTE nh_cleanup;
DEALLOCATE PREPARE nh_cleanup;

SET TRANSACTION ISOLATION LEVEL SERIALIZABLE;
START TRANSACTION READ WRITE;

SELECT COUNT(*), COALESCE(SUM(TABLE_TYPE = 'BASE TABLE' AND ENGINE = 'InnoDB'), 0)
INTO @nh_local_tables, @nh_innodb_tables
FROM information_schema.TABLES
WHERE CAST(TABLE_SCHEMA AS BINARY) = CAST(@nh_world AS BINARY)
  AND CAST(TABLE_NAME AS BINARY) IN ('accounts', 'account_credentials');

-- Check the actor can see the expected world and keep its character table
-- locked for the duration. Local account tables can be absent as in prod v1.
SET @nh_layout_ok = (@nh_local_tables = 0 OR (@nh_local_tables = 2 AND @nh_innodb_tables = 2))
    AND EXISTS (
        SELECT 1 FROM information_schema.TABLES
        WHERE CAST(TABLE_SCHEMA AS BINARY) = CAST(@nh_world AS BINARY)
          AND CAST(TABLE_NAME AS BINARY) = _binary'characters'
          AND TABLE_TYPE = 'BASE TABLE' AND ENGINE = 'InnoDB'
    );
SET @nh_statement = IF(@nh_layout_ok, 'DO 0', 'NH_ACCOUNT_CLEANUP_BLOCKED_UNEXPECTED_WORLD_SCHEMA');
PREPARE nh_cleanup FROM @nh_statement;
EXECUTE nh_cleanup;
DEALLOCATE PREPARE nh_cleanup;

SET @nh_characters = CONCAT(@nh_world, '.characters'),
    @nh_accounts = CONCAT(@nh_world, '.accounts'),
    @nh_credentials = CONCAT(@nh_world, '.account_credentials');
SET @nh_statement = CONCAT('SELECT COUNT(*) INTO @nh_characters_before FROM ', @nh_characters, ' FOR SHARE');
PREPARE nh_cleanup FROM @nh_statement;
EXECUTE nh_cleanup;
DEALLOCATE PREPARE nh_cleanup;

SET @nh_accounts_before = 0, @nh_credentials_before = 0;
SET @nh_statement = IF(@nh_local_tables = 2,
    CONCAT('SELECT COUNT(*) INTO @nh_accounts_before FROM ', @nh_accounts, ' FOR UPDATE'), 'DO 0');
PREPARE nh_cleanup FROM @nh_statement;
EXECUTE nh_cleanup;
DEALLOCATE PREPARE nh_cleanup;
SET @nh_statement = IF(@nh_local_tables = 2,
    CONCAT('SELECT COUNT(*) INTO @nh_credentials_before FROM ', @nh_credentials, ' FOR UPDATE'), 'DO 0');
PREPARE nh_cleanup FROM @nh_statement;
EXECUTE nh_cleanup;
DEALLOCATE PREPARE nh_cleanup;

-- The only permitted inbound FK is the known credential-to-account link.
-- Inspect global InnoDB metadata so FKs from other schemas also block cleanup.
SET @nh_scope_ok = @nh_layout_ok AND NOT EXISTS (
    SELECT 1 FROM information_schema.TRIGGERS
    WHERE CAST(EVENT_OBJECT_SCHEMA AS BINARY) = CAST(@nh_world AS BINARY)
      AND CAST(EVENT_OBJECT_TABLE AS BINARY) IN ('accounts', 'account_credentials')
) AND NOT EXISTS (
    SELECT 1 FROM information_schema.INNODB_FOREIGN
    WHERE CAST(REF_NAME AS BINARY) IN (
        CAST(CONCAT(@nh_world, '/accounts') AS BINARY),
        CAST(CONCAT(@nh_world, '/account_credentials') AS BINARY)
    )
      AND NOT (
          CAST(REF_NAME AS BINARY) = CAST(CONCAT(@nh_world, '/accounts') AS BINARY)
          AND CAST(FOR_NAME AS BINARY) = CAST(CONCAT(@nh_world, '/account_credentials') AS BINARY)
      )
);
SET @nh_statement = IF(@nh_scope_ok, 'DO 0', 'NH_ACCOUNT_CLEANUP_BLOCKED_CHECK_TRIGGERS_AND_FOREIGN_KEYS');
PREPARE nh_cleanup FROM @nh_statement;
EXECUTE nh_cleanup;
DEALLOCATE PREPARE nh_cleanup;

-- Compare legacy ownership with the reviewed mapping, including accounts
-- with no characters. Check the Argon2id marker for enabled legacy accounts.
-- The login service must verify actual credentials during the cutover drill.
SET @nh_statement = IF(@nh_local_tables = 2, CONCAT(
    'SELECT NOT EXISTS (SELECT 1 FROM ', @nh_accounts, ' AS a ',
    'LEFT JOIN nighthaven_accounts.world_account_migration AS m ',
    'ON CAST(m.source_schema AS BINARY) = CAST(@nh_world AS BINARY) AND m.legacy_account_id = a.account_id ',
    'LEFT JOIN nighthaven_accounts.accounts AS s ON s.account_id = m.shared_account_ref ',
    'LEFT JOIN nighthaven_accounts.account_credentials AS v ON v.account_id = s.account_id ',
    'WHERE s.account_id IS NULL OR (a.enabled <> 0 AND ',
    '(COALESCE(s.enabled, 0) <> 1 OR v.password_hash IS NULL ',
    'OR CAST(LEFT(v.password_hash, 10) AS BINARY) <> _binary''$argon2id$''))) ',
    'AND NOT EXISTS (SELECT 1 FROM ', @nh_credentials, ' AS old ',
    'LEFT JOIN ', @nh_accounts, ' AS legacy_account ON legacy_account.account_id = old.account_id ',
    'WHERE legacy_account.account_id IS NULL) ',
    'AND NOT EXISTS (SELECT 1 FROM ', @nh_characters, ' AS c ',
    'LEFT JOIN nighthaven_accounts.world_account_migration AS m ',
    'ON CAST(m.source_schema AS BINARY) = CAST(@nh_world AS BINARY) AND m.legacy_account_id = c.account_id ',
    'LEFT JOIN nighthaven_accounts.accounts AS s ON s.account_id = m.shared_account_ref ',
    'WHERE s.account_id IS NULL OR c.account_ref IS NULL ',
    'OR CAST(c.account_ref AS BINARY) <> CAST(s.account_id AS BINARY)) ',
    'INTO @nh_data_ok'
), 'SET @nh_data_ok = 1');
PREPARE nh_cleanup FROM @nh_statement;
EXECUTE nh_cleanup;
DEALLOCATE PREPARE nh_cleanup;
SET @nh_statement = IF(@nh_data_ok, 'DO 0', 'NH_ACCOUNT_CLEANUP_BLOCKED_INCOMPLETE_MIGRATION');
PREPARE nh_cleanup FROM @nh_statement;
EXECUTE nh_cleanup;
DEALLOCATE PREPARE nh_cleanup;

SET @nh_can_delete = @nh_authorized AND @nh_scope_ok AND @nh_data_ok AND @nh_local_tables = 2;
SET @nh_statement = IF(@nh_can_delete, CONCAT('DELETE FROM ', @nh_credentials), 'DO 0');
PREPARE nh_cleanup FROM @nh_statement;
EXECUTE nh_cleanup;
SET @nh_credentials_deleted = ROW_COUNT();
DEALLOCATE PREPARE nh_cleanup;
SET @nh_statement = IF(@nh_can_delete, CONCAT('DELETE FROM ', @nh_accounts), 'DO 0');
PREPARE nh_cleanup FROM @nh_statement;
EXECUTE nh_cleanup;
SET @nh_accounts_deleted = ROW_COUNT();
DEALLOCATE PREPARE nh_cleanup;

SET @nh_statement = CONCAT('SELECT COUNT(*) INTO @nh_characters_after FROM ', @nh_characters);
PREPARE nh_cleanup FROM @nh_statement;
EXECUTE nh_cleanup;
DEALLOCATE PREPARE nh_cleanup;
SET @nh_verified = @nh_authorized AND @nh_scope_ok AND @nh_data_ok
    AND @nh_credentials_deleted = @nh_credentials_before
    AND @nh_accounts_deleted = @nh_accounts_before
    AND @nh_characters_after = @nh_characters_before;
SET @nh_statement = IF(@nh_verified, 'COMMIT', 'DO 0');
PREPARE nh_cleanup FROM @nh_statement;
EXECUTE nh_cleanup;
DEALLOCATE PREPARE nh_cleanup;
ROLLBACK;
SET @nh_statement = IF(@nh_verified, 'DO 0', 'NH_ACCOUNT_CLEANUP_ROLLED_BACK_CHECK_ROW_COUNTS');
PREPARE nh_cleanup FROM @nh_statement;
EXECUTE nh_cleanup;
DEALLOCATE PREPARE nh_cleanup;

SELECT @nh_world AS world_schema, @nh_accounts_deleted AS accounts_removed,
       @nh_credentials_deleted AS credentials_removed, @nh_characters_after AS characters_preserved;
