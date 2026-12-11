-- Run against the intended local MySQL instance as root.
-- Run the CREATE block by itself. Save the generated password privately.
CREATE USER 'Jack'@'127.0.0.1' IDENTIFIED BY RANDOM PASSWORD REQUIRE SSL;

-- Run these statements only after CREATE above succeeds.
-- The account is instance-wide so it can recover other admin logins.
GRANT ALL PRIVILEGES ON *.* TO 'Jack'@'127.0.0.1' WITH GRANT OPTION;
SHOW GRANTS FOR 'Jack'@'127.0.0.1';

-- Verify in a fresh TLS connection as Jack at 127.0.0.1 before closing root.
-- SELECT CURRENT_USER();
-- SHOW GRANTS;
-- SHOW SESSION STATUS LIKE 'Ssl_cipher';
