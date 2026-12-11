-- Run as the schema administrator on the Grease-Monkey MySQL server.
-- The selected-world handler scopes each DELETE to the authenticated account.
GRANT DELETE ON nighthaven_test.characters TO 'grease_monkey_world'@'127.0.0.1';

-- If this schema uses the optional split creation-metadata table, also run:
-- GRANT DELETE ON nighthaven_test.character_creation_v4 TO 'grease_monkey_world'@'127.0.0.1';
