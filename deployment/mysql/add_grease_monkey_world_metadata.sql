-- Add Release readiness metadata to the existing nighthaven_test schema on MySQL 8.4.
-- Set @expected_server_uuid in the same connection before running the script.
-- SET @expected_server_uuid = '<verified MySQL server UUID>';
-- An existing table is an error. Inspect its contents before retrying.

SELECT CASE WHEN @expected_server_uuid IS NULL
    THEN 'Set @expected_server_uuid to the verified MySQL server UUID in this connection.'
    ELSE 'The supplied @expected_server_uuid does not match this MySQL server.'
END AS migration_error
WHERE NOT (CAST(@expected_server_uuid AS BINARY) <=> CAST(@@GLOBAL.server_uuid AS BINARY));

-- Create and seed in one InnoDB statement. An unverified server produces an
-- invalid singleton ID, so the CHECK rejects the row and rolls back the CREATE.
CREATE TABLE nighthaven_test.world_metadata (
    singleton_id TINYINT UNSIGNED NOT NULL,
    world_id VARCHAR(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    schema_version INT UNSIGNED NOT NULL,
    PRIMARY KEY (singleton_id),
    CONSTRAINT ck_world_metadata_singleton CHECK (singleton_id = 1),
    CONSTRAINT ck_world_metadata_grease_monkey CHECK (CAST(world_id AS BINARY) = _binary'grease_monkey'),
    CONSTRAINT ck_world_metadata_version CHECK (schema_version > 0)
) ENGINE = InnoDB AS
SELECT IF(CAST(@expected_server_uuid AS BINARY) <=> CAST(@@GLOBAL.server_uuid AS BINARY), 1, 0) AS singleton_id,
       'grease_monkey' AS world_id,
       1 AS schema_version;
