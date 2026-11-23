-- Initial Nighthaven production schema for MySQL 8.4.
-- Run against the intended server as a migration administrator in fail-fast batch mode.
-- This script expects a new schema. An existing schema is an error.

CREATE DATABASE nighthaven_prod
    CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_bin;

CREATE TABLE nighthaven_prod.world_metadata (
    singleton_id TINYINT UNSIGNED NOT NULL,
    world_id VARCHAR(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    schema_version INT UNSIGNED NOT NULL,
    PRIMARY KEY (singleton_id),
    CONSTRAINT ck_world_metadata_singleton CHECK (singleton_id = 1),
    CONSTRAINT ck_world_metadata_nighthaven CHECK (CAST(world_id AS BINARY) = _binary'nighthaven'),
    CONSTRAINT ck_world_metadata_version CHECK (schema_version > 0)
) ENGINE = InnoDB;

-- The account reference and name key are opaque application values.
-- The database enforces storage identity, while account and naming policy belong to the application.
CREATE TABLE nighthaven_prod.characters (
    character_id BIGINT UNSIGNED NOT NULL AUTO_INCREMENT,
    account_ref VARBINARY(128) NOT NULL,
    display_name VARCHAR(64) NOT NULL,
    name_key VARBINARY(256) NOT NULL,
    race_key VARCHAR(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    class_key VARCHAR(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    origin_key VARCHAR(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    revision BIGINT UNSIGNED NOT NULL DEFAULT 1,
    created_at_utc DATETIME(6) NOT NULL DEFAULT (UTC_TIMESTAMP(6)),
    updated_at_utc DATETIME(6) NOT NULL DEFAULT (UTC_TIMESTAMP(6)),
    PRIMARY KEY (character_id),
    UNIQUE KEY uq_characters_name_key (name_key),
    KEY ix_characters_account (account_ref, character_id),
    CONSTRAINT ck_characters_account_ref CHECK (OCTET_LENGTH(account_ref) > 0),
    CONSTRAINT ck_characters_name CHECK (CHAR_LENGTH(TRIM(display_name)) > 0),
    CONSTRAINT ck_characters_name_key CHECK (OCTET_LENGTH(name_key) > 0),
    CONSTRAINT ck_characters_revision CHECK (revision > 0)
) ENGINE = InnoDB;

-- Record the version after the schema objects are present.
INSERT INTO nighthaven_prod.world_metadata (singleton_id, world_id, schema_version)
VALUES (1, 'nighthaven', 1);
