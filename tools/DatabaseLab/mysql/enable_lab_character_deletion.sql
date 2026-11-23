-- Disposable nighthaven_test lab only. Execute using the schema owner in Workbench.
-- Does not delete data, change schema or grant ALTER/root access.
-- Needed for the operator-authorized character-deletion experiment.
GRANT DELETE ON nighthaven_test.characters TO 'nighthaven_lab'@'127.0.0.1';

-- Optional owner cleanup after completing deletion experiments:
-- REVOKE DELETE ON nighthaven_test.characters FROM 'nighthaven_lab'@'127.0.0.1';
