-- Run as the schema owner on the verified shared-account MySQL server.
-- Pause account writers during backfill. Keep assigned Station IDs stable.

CREATE TABLE IF NOT EXISTS nighthaven_accounts.station_account_ids (
    station_id INT UNSIGNED NOT NULL AUTO_INCREMENT,
    account_id VARBINARY(128) NOT NULL,
    PRIMARY KEY (station_id),
    UNIQUE KEY uq_station_account (account_id),
    CONSTRAINT fk_station_account FOREIGN KEY (account_id)
        REFERENCES nighthaven_accounts.accounts (account_id) ON DELETE RESTRICT
) ENGINE = InnoDB;

INSERT INTO nighthaven_accounts.station_account_ids (account_id)
SELECT a.account_id
FROM nighthaven_accounts.accounts AS a
LEFT JOIN nighthaven_accounts.station_account_ids AS s ON s.account_id = a.account_id
WHERE s.account_id IS NULL
ORDER BY a.account_id;
