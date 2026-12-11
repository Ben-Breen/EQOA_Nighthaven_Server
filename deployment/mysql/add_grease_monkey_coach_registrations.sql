-- Install as schema administrator on the Grease-Monkey MySQL server.
CREATE TABLE IF NOT EXISTS nighthaven_test.character_coach_registrations (
    account_ref VARBINARY(128) NOT NULL,
    stop_id VARCHAR(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    registered_at_utc DATETIME(6) NOT NULL,
    PRIMARY KEY (account_ref, stop_id),
    CONSTRAINT ck_coach_registration_account CHECK (OCTET_LENGTH(account_ref) > 0)
) ENGINE = InnoDB;

GRANT SELECT, INSERT ON nighthaven_test.character_coach_registrations TO 'grease_monkey_world'@'127.0.0.1';
