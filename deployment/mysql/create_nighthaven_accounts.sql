-- Initial shared account schema for MySQL 8.4.
-- Run on the intended server with a migration administrator in fail-fast batch mode.
-- This script expects a new schema. An existing schema is an error.

CREATE DATABASE nighthaven_accounts
    CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_as_ci;

CREATE TABLE nighthaven_accounts.accounts (
    account_id VARBINARY(128) NOT NULL,
    username VARCHAR(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_as_ci NOT NULL,
    enabled BOOLEAN NOT NULL DEFAULT FALSE,
    created_at_utc DATETIME(6) NOT NULL DEFAULT (UTC_TIMESTAMP(6)),
    updated_at_utc DATETIME(6) NOT NULL DEFAULT (UTC_TIMESTAMP(6)),
    PRIMARY KEY (account_id),
    UNIQUE KEY uq_shared_accounts_username (username),
    CONSTRAINT ck_shared_accounts_id CHECK (OCTET_LENGTH(account_id) > 0),
    CONSTRAINT ck_shared_accounts_username CHECK (CHAR_LENGTH(TRIM(username)) > 0),
    CONSTRAINT ck_shared_accounts_enabled CHECK (enabled IN (0, 1))
) ENGINE = InnoDB;

-- The application stores the complete Argon2id PHC verifier after enrollment.
CREATE TABLE nighthaven_accounts.account_credentials (
    account_id VARBINARY(128) NOT NULL,
    password_hash VARCHAR(512) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    changed_at_utc DATETIME(6) NOT NULL DEFAULT (UTC_TIMESTAMP(6)),
    PRIMARY KEY (account_id),
    CONSTRAINT fk_shared_credentials_account FOREIGN KEY (account_id)
        REFERENCES nighthaven_accounts.accounts (account_id) ON DELETE RESTRICT,
    CONSTRAINT ck_shared_credentials_argon2id CHECK (
        CAST(LEFT(password_hash, 10) AS BINARY) = _binary'$argon2id$'
    )
) ENGINE = InnoDB;

CREATE TABLE nighthaven_accounts.world_account_migration (
    source_schema VARCHAR(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    legacy_account_id BIGINT UNSIGNED NOT NULL,
    shared_account_ref VARBINARY(128) NOT NULL,
    PRIMARY KEY (source_schema, legacy_account_id),
    UNIQUE KEY uq_world_migration_shared_account (source_schema, shared_account_ref),
    CONSTRAINT fk_world_migration_shared_account FOREIGN KEY (shared_account_ref)
        REFERENCES nighthaven_accounts.accounts (account_id) ON DELETE RESTRICT,
    CONSTRAINT ck_world_migration_schema CHECK (
        CAST(source_schema AS BINARY) IN (_binary'nighthaven_prod', _binary'nighthaven_test')
    )
) ENGINE = InnoDB;
