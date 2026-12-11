-- Prepare Grease-Monkey's existing legacy character table for the shared-account migration.
-- Run once on the verified MySQL server before migrate_world_accounts.sql.
-- The migration fills this nullable column. Keep account_id and its foreign key during the copy.

ALTER TABLE nighthaven_test.characters
    ADD COLUMN account_ref VARBINARY(128) NULL;
