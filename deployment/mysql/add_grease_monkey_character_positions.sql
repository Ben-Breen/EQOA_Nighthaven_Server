-- Run as the schema administrator against the Grease-Monkey MySQL server.
-- This adds one optional logout checkpoint per character.
CREATE TABLE IF NOT EXISTS nighthaven_test.character_positions (
    character_id BIGINT UNSIGNED NOT NULL,
    session_revision BIGINT UNSIGNED NOT NULL DEFAULT 1,
    world_index TINYINT UNSIGNED NULL,
    position_x DOUBLE NULL,
    position_y DOUBLE NULL,
    position_z DOUBLE NULL,
    heading DOUBLE NULL,
    saved_at_utc DATETIME(6) NULL,
    PRIMARY KEY (character_id),
    CONSTRAINT fk_character_positions_character
        FOREIGN KEY (character_id) REFERENCES nighthaven_test.characters (character_id) ON DELETE CASCADE,
    CONSTRAINT ck_character_positions_values CHECK (
        (saved_at_utc IS NULL AND world_index IS NULL AND position_x IS NULL
            AND position_y IS NULL AND position_z IS NULL AND heading IS NULL)
        OR
        (saved_at_utc IS NOT NULL AND world_index IS NOT NULL AND world_index IN (0, 1)
            AND position_x IS NOT NULL AND position_x BETWEEN -4000 AND 32000
            AND position_y IS NOT NULL AND position_y BETWEEN -1000 AND 1000
            AND position_z IS NOT NULL AND position_z BETWEEN -4000 AND 32000
            AND heading IS NOT NULL AND heading BETWEEN -3.141593 AND 3.141593)
    )
) ENGINE = InnoDB;

GRANT SELECT, INSERT, UPDATE ON nighthaven_test.character_positions TO 'grease_monkey_world'@'127.0.0.1';
