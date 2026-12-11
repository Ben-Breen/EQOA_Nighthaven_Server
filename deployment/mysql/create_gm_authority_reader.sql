-- Run as a MySQL administrator on the shared Grease-Monkey account server.
-- Run CREATE alone first and save its generated password privately.
CREATE USER 'nighthaven_gm_reader'@'127.0.0.1' IDENTIFIED BY RANDOM PASSWORD REQUIRE SSL;

-- Run these after CREATE succeeds.
GRANT SELECT ON nighthaven_accounts.active_gm_authorizations TO 'nighthaven_gm_reader'@'127.0.0.1';
SHOW GRANTS FOR 'nighthaven_gm_reader'@'127.0.0.1';

-- Configuration inputs for the pinned certificate's GM duty association.
SELECT @@GLOBAL.server_uuid AS server_uuid;
SELECT DISTINCT HEX(a.account_id) AS account_ref, g.world_id
FROM nighthaven_accounts.accounts AS a
JOIN nighthaven_accounts.active_gm_authorizations AS g USING (account_id)
WHERE a.username = 'Jack_Codemonkey' AND g.world_id = 'grease_monkey';
