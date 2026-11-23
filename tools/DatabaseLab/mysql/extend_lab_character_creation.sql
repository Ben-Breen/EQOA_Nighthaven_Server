-- Disposable nighthaven_test only; this is not the production character schema.
-- Run in Workbench using a schema owner after reviewing the target below.
-- Stop on errors. Do not rerun after the columns/key have been added.
-- Requires ALTER; the scoped lab user retains its existing SELECT/INSERT grants.
-- Existing rows are not backfilled, deleted, or changed by application DML.
-- Nullable columns preserve scaffold rows without inventing gameplay defaults.
-- The lab adapter must populate the new fields for client-created test characters.

USE nighthaven_test;
SELECT DATABASE() AS schema_name, @@hostname AS server_host,
       @@port AS server_port, CURRENT_USER() AS database_account;

ALTER TABLE nighthaven_test.characters
    -- Decoded client inputs. These numeric IDs are separate from race_key/class_key.
    ADD COLUMN client_level INT NULL,
    ADD COLUMN client_race_id INT NULL,
    ADD COLUMN client_class_id INT NULL,
    ADD COLUMN client_gender_id INT NULL,
    ADD COLUMN client_hair_color_id INT NULL,
    ADD COLUMN client_hair_length_id INT NULL,
    ADD COLUMN client_hair_style_id INT NULL,
    ADD COLUMN client_face_id INT NULL,
    -- Meaning remains provisional; the reference calls this HumanType.
    ADD COLUMN client_variant_id INT NULL,

    -- Creation-point allocations, not computed totals for a character's stats.
    -- Field labels/order follow the reference parser; do not infer base stats.
    ADD COLUMN creation_strength_points INT NULL,
    ADD COLUMN creation_stamina_points INT NULL,
    ADD COLUMN creation_agility_points INT NULL,
    ADD COLUMN creation_dexterity_points INT NULL,
    ADD COLUMN creation_wisdom_points INT NULL,
    ADD COLUMN creation_intelligence_points INT NULL,
    ADD COLUMN creation_charisma_points INT NULL,

    -- Provenance and duplicate-request protection for the isolated lab adapter.
    ADD COLUMN creation_profile VARCHAR(64) CHARACTER SET ascii COLLATE ascii_bin NULL,
    ADD COLUMN creation_request_sha256 BINARY(32) NULL,
    ADD COLUMN creation_input_json JSON NULL,
    ADD UNIQUE KEY uq_lab_character_creation_request (account_id, creation_request_sha256);

-- The JSON stores the complete versioned decoded creation input. Typed columns
-- support inspection/queries; the adapter must keep both representations aligned.
-- The SHA-256 is the binary 32-byte digest of the creation application payload.
-- Retransmissions of the same account/request must read back the existing row.
-- The digest contains only the creation-message payload, never account credentials.
-- No character defaults, models, items, world data, sample characters or grants
-- are imported here. No database backend choice for production is implied.

SELECT column_name, column_type, is_nullable
FROM information_schema.columns
WHERE table_schema='nighthaven_test' AND table_name='characters'
ORDER BY ordinal_position;

SELECT index_name, non_unique, seq_in_index, column_name
FROM information_schema.statistics
WHERE table_schema='nighthaven_test' AND table_name='characters'
  AND index_name='uq_lab_character_creation_request'
ORDER BY seq_in_index;
