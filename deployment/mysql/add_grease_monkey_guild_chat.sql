-- Run as the schema administrator against the Grease-Monkey MySQL server.
-- Guild management is operator-provisioned. The world service reads these tables.
CREATE TABLE IF NOT EXISTS nighthaven_test.guild_chat_guilds (
    guild_id BIGINT UNSIGNED NOT NULL AUTO_INCREMENT,
    guild_name VARCHAR(48) NOT NULL,
    message_of_the_day VARCHAR(180) NOT NULL DEFAULT '',
    PRIMARY KEY (guild_id),
    UNIQUE KEY uq_guild_chat_name (guild_name)
) ENGINE = InnoDB DEFAULT CHARSET = utf8mb4;

CREATE TABLE IF NOT EXISTS nighthaven_test.guild_chat_members (
    character_id BIGINT UNSIGNED NOT NULL,
    guild_id BIGINT UNSIGNED NOT NULL,
    PRIMARY KEY (character_id),
    KEY ix_guild_chat_members_guild (guild_id),
    CONSTRAINT fk_guild_chat_members_character FOREIGN KEY (character_id)
        REFERENCES nighthaven_test.characters (character_id) ON DELETE CASCADE,
    CONSTRAINT fk_guild_chat_members_guild FOREIGN KEY (guild_id)
        REFERENCES nighthaven_test.guild_chat_guilds (guild_id) ON DELETE CASCADE
) ENGINE = InnoDB;

GRANT SELECT ON nighthaven_test.guild_chat_guilds TO 'grease_monkey_world'@'127.0.0.1';
GRANT SELECT ON nighthaven_test.guild_chat_members TO 'grease_monkey_world'@'127.0.0.1';
