# Nighthaven MySQL deployment and recovery

Version 1 creates the dedicated `nighthaven_prod` schema on MySQL 8.4. It creates a single world identity and schema version row, plus an empty character identity table. The schema records owner references from an eventual account service, character names and creation catalogue labels. It keeps the owner and name comparison policy in the application. Appearance, progression, inventory, economy, and the production account service require later migrations.

## Create the schema

From the repository root, use a migration administrator on the intended MySQL server. Replace the example hostname, port, CA path and account. The client prompts for the administrator password.

```powershell
mysql --no-defaults --no-login-paths --skip-reconnect --protocol=TCP --host=db.example.com --port=3306 --ssl-mode=VERIFY_IDENTITY --ssl-ca=C:/path/to/mysql-ca.pem --user=schema_admin --password --execute="source deployment/mysql/create_nighthaven_prod.sql"
if ($LASTEXITCODE -ne 0) { throw 'Nighthaven bootstrap failed. Inspect the target schema before retrying.' }
```

Use batch mode with the default stop-on-error behavior. The bootstrap requires a new schema and an existing `nighthaven_prod` produces an error. MySQL commits DDL independently. If the bootstrap fails after schema creation, inspect the partial schema and use a reviewed recovery or forward migration. The version row is the final write.

Verify with `SELECT singleton_id, world_id, schema_version FROM nighthaven_prod.world_metadata;`. The expected row is `(1, 'nighthaven', 1)`. Use `SHOW TABLES FROM nighthaven_prod;` to confirm `characters` and `world_metadata`. [MySQL batch mode](https://dev.mysql.com/doc/refman/8.4/en/batch-mode.html) · [MySQL encrypted connections](https://dev.mysql.com/doc/refman/8.4/en/using-encrypted-connections.html)

## Provision the runtime account

When ready to qualify the runtime account, use a DBA identity and substitute the world's actual MySQL source host for the loopback example. Capture the generated password directly into the service secret store and provide it to the world process through its configured `password_env` reference.

```sql
CREATE USER 'nighthaven_world'@'127.0.0.1' IDENTIFIED BY RANDOM PASSWORD REQUIRE SSL;
GRANT SELECT ON nighthaven_prod.world_metadata TO 'nighthaven_world'@'127.0.0.1';
SHOW GRANTS FOR 'nighthaven_world'@'127.0.0.1';
```

This grant covers readiness. Plan character access separately when its repository is implemented. Use a different MySQL account for migrations and give the world's runtime identity privileges only on the tables it uses. Keep `nighthaven_test` on its own MySQL service credentials and schema lifecycle. [MySQL CREATE USER](https://dev.mysql.com/doc/refman/8.4/en/create-user.html)

## Prepare Grease-Monkey for Release startup

The existing `nighthaven_test` schema needs a `world_metadata` row before `--run-world` can report ready. If the table already exists, inspect it and verify the row instead of sourcing the script. For a schema that lacks the table, replace the example UUID with the independently verified target's UUID and use a migration administrator. [Testing world metadata SQL](add_grease_monkey_world_metadata.sql)

In MySQL Workbench, run `SELECT @@GLOBAL.server_uuid;` to inspect the connected server. Once you have verified that it is the intended server, set `@expected_server_uuid` to the verified UUID and execute the complete script in the same connection. A missing or mismatched UUID produces a `migration_error` result and a failed singleton check.

```powershell
$target = "SET @expected_server_uuid = '11111111-1111-4111-8111-111111111111'"
mysql --no-defaults --no-login-paths --skip-reconnect --protocol=TCP --host=127.0.0.1 --port=3306 --ssl-mode=REQUIRED --user=schema_admin --password --batch --init-command=$target --execute="source deployment/mysql/add_grease_monkey_world_metadata.sql"
if ($LASTEXITCODE -ne 0) { throw 'Grease-Monkey metadata setup failed. Inspect the target before retrying.' }
```

Verify `SELECT singleton_id, world_id, schema_version FROM nighthaven_test.world_metadata;` returns `(1, 'grease_monkey', 1)`. The additive script preserves existing account and character data. The `grease_monkey_world` runtime account should require TLS and needs `SELECT` on `nighthaven_test.world_metadata`. Provide its password through `GREASE_MONKEY_WORLD_DB_PASSWORD`. [Release startup](../../README.md#run-a-configured-world-from-the-release-build)

For the Grease-Monkey coach pilot, run [the account-wide coach ledger migration](add_grease_monkey_coach_registrations.sql) on the verified test instance. The ledger keeps the stable account reference and stop ID in `nighthaven_test`. Character deletion preserves registrations. The guarded baseline reset refuses expanded schemas, so review the extended schema before any test-data reset. [Coach pilot operations](../../docs/development/operations-tools.md#grease-monkey-coach-travel)

## Alpha backups

Nighthaven uses `nighthaven_prod`. Grease Monkey uses the existing `nighthaven_test`. Create an independent snapshot for each schema and keep it on encrypted, access-restricted storage outside the MySQL machine. Confirm that the backup destination is available, that the snapshot is readable from the recovery environment, and that previous snapshots remain available under the chosen retention policy.

Use PowerShell 7.2 or later and MySQL 8.4 client tools. The private option file uses one `[client]` group containing the account, password, `ssl-mode=VERIFY_IDENTITY`, and `ssl-ca` path. Use a backup account authorized to read the schema's tables and dump its views, triggers, events, and routines. Confirm the MySQL server UUID against the deployment record and prevent schema changes during the snapshot. The script requires InnoDB base tables. [MySQL snapshot consistency and privileges](https://dev.mysql.com/doc/refman/8.4/en/mysqldump.html)

```powershell
$backupServer = @{
    MySqlBin = 'C:/Tools/MySQL/bin'
    ClientDefaultsFile = 'C:/Nighthaven/Secrets/mysql-backup.cnf'
    ServerHost = 'db.example.com'
    ServerPort = 3306
    ExpectedServerUuid = '11111111-1111-4111-8111-111111111111'
}

& ./deployment/mysql/Backup-NighthavenMySql.ps1 @backupServer -Schema nighthaven_prod -BackupDirectory '//backup.example.com/nighthaven/prod'
& ./deployment/mysql/Backup-NighthavenMySql.ps1 @backupServer -Schema nighthaven_test -BackupDirectory '//backup.example.com/nighthaven/test'
```

Replace the example values with the approved connection and existing backup directories. Supply the correct connection separately if the schemas live on different servers. Keep each snapshot directory intact with both `world.sql` and `snapshot.json`. Record its location and capture time. A future health report can show the last successful backup and restore drill. Backup creation can run independently of the health monitor.

## Restore and verify

1. Choose the snapshot for the affected schema and provision a fresh, trusted MySQL 8.4 instance. Keep it isolated from application writers. Restore under the exact name recorded by the snapshot. The script refuses to overwrite an existing schema.
2. Use an authorized restore account, private client option file and the recovery server's verified UUID. Provision the required definer accounts before importing views, routines, triggers, or events. Keep the event scheduler off when restoring event definitions and review their schedules before enabling it. [MySQL stored object access control](https://dev.mysql.com/doc/refman/8.4/en/stored-objects-security.html)

   ```powershell
   $restoreServer = @{
       MySqlBin = 'C:/Tools/MySQL/bin'
       ClientDefaultsFile = 'C:/Nighthaven/Secrets/mysql-restore.cnf'
       ServerHost = 'recovery-db.example.com'
       ServerPort = 3306
       ExpectedServerUuid = '22222222-2222-4222-8222-222222222222'
   }

   & ./deployment/mysql/Restore-NighthavenMySql.ps1 @restoreServer -SnapshotDirectory '//backup.example.com/nighthaven/prod/<snapshot>'
   ```

3. Review the restoration result and compare the schema and row counts against the snapshot record. For `nighthaven_prod`, confirm the expected `world_metadata` row. Recover MySQL accounts and grants separately from the deployment record and restore the service secrets. Verify access with the intended runtime account and check world readiness before reconnecting application writers.
4. If TLS verification, import, or smoke checks fail, keep the recovery instance isolated. Inspect the failure and retry against a fresh target after resolving it. Keep the original snapshot available throughout recovery.

Each restore recovers the selected snapshot's point in time. Account for later writes before making that data active. Recovering writes after a snapshot requires a separate, tested binary-log retention and replay procedure. Run the supplied drill on disposable databases before Alpha. [MySQL point-in-time recovery](https://dev.mysql.com/doc/refman/8.4/en/point-in-time-recovery.html)

```powershell
pwsh -File tests/Test-MySqlReadiness.ps1 -RecoveryOnly
```

## Reset Grease Monkey during approved maintenance

1. Confirm the approved scope and the UUID of the MySQL instance holding `nighthaven_test`. Stop Grease Monkey and all other writers to that schema. Record the row counts for `characters`, `account_credentials` and `accounts`.
2. Create a fresh `nighthaven_test` backup on the off-machine storage. Restore it on a separate instance and compare the three counts before deciding to proceed.
3. Run the reset in the approved maintenance window from the repository root. Replace the example UUID and connection values. Keep `source` as the only `--execute` command so its SQL errors propagate to the shell. The maintenance account needs visibility into table and trigger definitions, plus `PROCESS` for the check for inbound InnoDB foreign keys.

   ```powershell
   $resetConfirmation = "SET @expected_server_uuid='11111111-1111-4111-8111-111111111111', @reset_nighthaven_test='ERASE_nighthaven_test'"
   mysql --no-defaults --no-login-paths --skip-reconnect --protocol=TCP --host=db.example.com --port=3306 --ssl-mode=VERIFY_IDENTITY --ssl-ca=C:/path/to/mysql-ca.pem --user=test_maintenance --password "--init-command=$resetConfirmation" --execute="source deployment/mysql/reset_nighthaven_test.sql"
   if ($LASTEXITCODE -ne 0) { throw 'Grease Monkey reset failed. Keep writers stopped and inspect the result.' }
   ```

4. Confirm all three tables are empty and that the test runtime account retains its expected grants. The reset deletes rows in foreign-key order and preserves tables, grants, auto-increment counters and the optional `world_metadata` record. Resume Grease Monkey after its readiness and test-world smoke checks pass. If the reset needs reversal, keep writers stopped and follow the fresh-instance restore procedure using the pre-reset snapshot.

## Migrate world accounts to the shared schema

Use [the shared-account bootstrap](create_nighthaven_accounts.sql) and [the migration SQL](migrate_world_accounts.sql) on the MySQL 8.4 instance that hosts the shared schema and source worlds. The source must be `nighthaven_prod` or `nighthaven_test`. The current production v1 layout has no local account tables, so the migration reports zero accounts copied there. Either schema can be migrated when it contains the supported legacy account and character layout.

1. Verify the MySQL server UUID and take a restorable backup of each source schema and any existing shared schema. Stop the account and world writers for the cutover. Pause schema changes during the migration. The world snapshot scripts accept the two world names. Take a separately reviewed snapshot for the shared schema.
2. Create `nighthaven_accounts` if it is new. From the repository root, replace the example connection details and run as a schema administrator. The script requires an absent schema. MySQL commits each DDL statement independently, so inspect the schema before retrying after a bootstrap failure. [MySQL implicit commits](https://dev.mysql.com/doc/refman/8.4/en/implicit-commit.html)

   ```powershell
   mysql --no-defaults --no-login-paths --skip-reconnect --protocol=TCP --host=db.example.com --port=3306 --ssl-mode=VERIFY_IDENTITY --ssl-ca=C:/path/to/mysql-ca.pem --user=schema_admin --password --execute="source deployment/mysql/create_nighthaven_accounts.sql"
   if ($LASTEXITCODE -ne 0) { throw 'Shared-account bootstrap failed. Inspect the target schema before retrying.' }
   ```

3. For a legacy world, add a nullable `VARBINARY(128)` column named `account_ref` to its `characters` table if the column is absent. Keep the numeric `account_id` and its legacy foreign key through the copy. Review any existing reference values before proceeding. On Grease-Monkey, run the preparation script once before opening the migration connection. [Grease-Monkey character reference SQL](add_grease_monkey_character_account_ref.sql)

   ```sql
   ALTER TABLE nighthaven_test.characters ADD COLUMN account_ref VARBINARY(128) NULL;
   ```

4. Run the migration in a fresh fail-fast session once per verified schema. Keep `source` as the only `--execute` command. Use a maintenance identity with read access to the migration tables, permission to update character references and timestamps, permission to insert shared accounts and mappings, `CREATE TEMPORARY TABLES` on the shared schema, and visibility into triggers on the tables the script writes. The script copies unmapped account identities and their creation times with new ASCII UUIDs, records their mappings, and backfills character references in one transaction. It preserves character update timestamps. New shared accounts start disabled and require password enrollment. The source account and credential rows remain available through cutover. [MySQL timestamp behavior](https://dev.mysql.com/doc/refman/8.4/en/timestamp-initialization.html)

   ```powershell
   $migration = "SET @expected_server_uuid='11111111-1111-4111-8111-111111111111', @migration_world_schema='nighthaven_test'"
   mysql --no-defaults --no-login-paths --skip-reconnect --protocol=TCP --host=db.example.com --port=3306 --ssl-mode=VERIFY_IDENTITY --ssl-ca=C:/path/to/mysql-ca.pem --user=account_maintenance --password "--init-command=$migration" --execute="source deployment/mysql/migrate_world_accounts.sql"
   if ($LASTEXITCODE -ne 0) { throw 'Account migration failed. Keep services stopped and inspect the result.' }
   ```

   In MySQL Workbench, open a fresh database connection and enable **Query → Stop Script Execution On Errors**. Run the `SET` statement with the verified UUID and chosen source schema, then run the complete SQL file in that same connection. If Workbench reports error 3819, run `SELECT @nh_migration_error AS migration_error;` for a setup error, or read the `migration_error` result immediately before the failing statement. Close the connection before retrying a failed run to roll back any pending migration and clear its temporary tables. [MySQL Workbench Query menu](https://dev.mysql.com/doc/workbench/en/wb-sql-editor-main-menu.html)

5. Review conflicts before retrying. Shared usernames compare case-insensitively and accent-sensitively. A name collision stops the migration. Link a legacy ID to an existing shared account by adding a pre-reviewed row to `nighthaven_accounts.world_account_migration` only after verifying the identity behind both records. Record the reason for the link. If the accounts belong to different people, resolve the username conflict explicitly before migration. Existing shared accounts keep their status and credentials.
6. Compare the counts of accounts created, mappings created, and characters linked against the planned changes. A repeat on the same successfully migrated rows should report zero new writes. Enroll or reset passwords through the shared login service to create Argon2id verifiers, then enable accounts as appropriate. Verify logins and character ownership in each world before detaching its legacy ownership foreign key and running cleanup. The SQL scripts prepare data for that cutover. Shared client login requires the account service.

Run the disposable migration drill with `pwsh -NoProfile -File tests/Test-WorldAccountCleanup.ps1 -MigrationOnly`.

### Prepare shared accounts for Station

With account writers stopped, run [the Station ID migration](add_station_account_ids.sql) against the verified shared-account database. It assigns IDs to shared accounts that lack one and preserves already assigned IDs. Rerun it after creating accounts outside Station. Accounts registered through Station get an ID in the same transaction as their account and verifier.

Create or reuse separate TLS-required MySQL identities for these roles. Grant the reader `SELECT` on the three tables and the writer `INSERT` on the fields it writes. Use the actual MySQL account hosts from deployment.

```sql
GRANT SELECT ON nighthaven_accounts.accounts TO 'nighthaven_accounts_reader'@'127.0.0.1';
GRANT SELECT ON nighthaven_accounts.account_credentials TO 'nighthaven_accounts_reader'@'127.0.0.1';
GRANT SELECT ON nighthaven_accounts.station_account_ids TO 'nighthaven_accounts_reader'@'127.0.0.1';
GRANT INSERT (account_id, username, enabled) ON nighthaven_accounts.accounts TO 'nighthaven_accounts_register'@'127.0.0.1';
GRANT INSERT (account_id, password_hash) ON nighthaven_accounts.account_credentials TO 'nighthaven_accounts_register'@'127.0.0.1';
GRANT INSERT (account_id) ON nighthaven_accounts.station_account_ids TO 'nighthaven_accounts_register'@'127.0.0.1';
```

### Enroll and verify a shared account privately

The private `nighthaven-accounts` tool connects to `nighthaven_accounts` on loopback over TLS and checks the configured MySQL server UUID. From the repository root, build it with the .NET 10 SDK.

```powershell
dotnet restore tools/Nighthaven.Accounts.Cli --locked-mode
dotnet build tools/Nighthaven.Accounts.Cli --configuration Release --no-restore --warnaserror
$env:NIGHTHAVEN_ACCOUNTS_DB_SERVER_UUID = '11111111-1111-4111-8111-111111111111'
$env:NIGHTHAVEN_ACCOUNTS_DB_USER = 'account_enrollment_operator'
dotnet tools/Nighthaven.Accounts.Cli/bin/Release/net10.0/nighthaven-accounts.dll enroll
```

Use the deployment's verified UUID and the authorized enrollment MySQL identity. Set `NIGHTHAVEN_ACCOUNTS_DB_PORT` if the loopback port differs from 3306. The tool prompts privately for the database password when `NIGHTHAVEN_ACCOUNTS_DB_PASSWORD` is unset. Confirm the account owner's identity and obtain the full hexadecimal account ID using `HEX(account_id)` from the reviewed shared account record.

The `enroll` command accepts a disabled account with no existing credential. It stores an Argon2id verifier and enables the account in one transaction. A subsequent attempt leaves the existing credential and status intact. If the connection drops during enrollment, verify the account before attempting any further changes. The profile matches GM provisioning and uses 19 MiB, two iterations, one lane, and a random salt. [OWASP password storage guidance](https://cheatsheetseries.owasp.org/cheatsheets/Password_Storage_Cheat_Sheet.html#argon2id)

For `verify`, set `NIGHTHAVEN_ACCOUNTS_DB_USER` to the authentication reader and use that reader's database password. This command checks the password for an enabled account and reports acceptance or rejection. The reader needs `SELECT` on the account and credential tables. The enrollment role additionally needs `UPDATE` on account enablement and its update timestamp, and `INSERT` on credentials. Use separate MySQL identities for these roles.

To test account-to-world handoff privately, start the development directory and register a ready development world. Set the same `NIGHTHAVEN_DEVELOPMENT_LOGIN_TOKEN` in the CLI and directory process environments. With the reader's MySQL settings, run `nighthaven-accounts handoff <world-id> <directory-port>` in a private terminal. The CLI prompts for the account credentials and displays a ten-second single-use grant after successful authentication and directory issuance. The world redeems the grant to recover the original binary account ID. [Development handoff contract](../../README.md#qualify-the-development-account-handoff)

Run the account checks on disposable MySQL before deploying the account tool. The checks use generated fixture credentials and the same account repository and development directory as the CLI. Build `Nighthaven.World` in Release before running them.

```powershell
dotnet restore tests/Nighthaven.Accounts.Smoke --locked-mode
dotnet build tests/Nighthaven.Accounts.Smoke --configuration Release --no-restore --warnaserror
pwsh -NoProfile -File tests/Test-WorldAccountCleanup.ps1 -AuthenticationOnly
```

## Retire local account data after the shared-account cutover

Use [the account cleanup SQL](remove_migrated_world_accounts.sql) after the shared login service is working. This procedure assumes the shared account schema and the world being cleaned up are on the same MySQL instance. The configured production schema is `nighthaven_prod`, and Grease-Monkey uses `nighthaven_test`. Production v1 already keeps character ownership in `account_ref` and has no local account or credential tables. The cleanup reports zero removals for that layout.

1. Complete the [shared-account migration](#migrate-world-accounts-to-the-shared-schema). Verify that enabled accounts can authenticate through the shared login service. The cleanup checks the Argon2id format marker for enabled legacy accounts. [OWASP password storage guidance](https://cheatsheetseries.owasp.org/cheatsheets/Password_Storage_Cheat_Sheet.html)
2. Review the recorded `nighthaven_accounts.world_account_migration` mappings and confirm that the runtime uses `characters.account_ref`. Retain the legacy numeric `characters.account_id` during this cleanup so the script can compare the backfill to the mapping. Detach the character table's legacy ownership foreign key after the shared references are verified.
3. Stop account writers and both world services. Take and rehearse restoring backups of the shared account schema and affected world schemas. Use a reviewed separate snapshot for the shared schema. The world snapshot scripts accept the two world names. Use a maintenance account with `SELECT` on the relevant tables, `DELETE` on the targeted legacy tables, and visibility into triggers and foreign keys. The InnoDB foreign-key check requires `PROCESS`. Changes to any schema stay paused through cleanup. [MySQL privilege reference](https://dev.mysql.com/doc/refman/8.4/en/privileges-provided.html)
4. Run the script once per verified schema in a fresh fail-fast MySQL session. Replace the example server UUID and connection details.

   ```powershell
   $cleanup = "SET @expected_server_uuid='11111111-1111-4111-8111-111111111111', @cleanup_world_schema='nighthaven_test', @cleanup_world_accounts='REMOVE_MIGRATED_WORLD_ACCOUNTS'"
   mysql --no-defaults --no-login-paths --skip-reconnect --protocol=TCP --host=db.example.com --port=3306 --ssl-mode=VERIFY_IDENTITY --ssl-ca=C:/path/to/mysql-ca.pem --user=account_maintenance --password "--init-command=$cleanup" --execute="source deployment/mysql/remove_migrated_world_accounts.sql"
   if ($LASTEXITCODE -ne 0) { throw 'Account cleanup failed. Keep services stopped and inspect the result.' }
   ```

5. Review the removal counts, confirm the shared login still loads the right characters, and resume the services. The script deletes rows from the local `account_credentials` and `accounts` tables in one transaction. It leaves both table definitions available for a separately reviewed migration and leaves character rows intact.
