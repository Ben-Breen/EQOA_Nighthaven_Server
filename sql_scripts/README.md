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

This grant covers readiness. Plan character access separately when its repository is implemented. Use a different MySQL account for migrations and give the world's runtime identity privileges only on the tables it uses. Keep `nighthaven_test` with its own accounts and lifecycle. [MySQL CREATE USER](https://dev.mysql.com/doc/refman/8.4/en/create-user.html)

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

4. Confirm all three tables are empty and that the test runtime account retains its expected grants. The reset deletes rows in foreign-key order and preserves tables, grants and auto-increment counters. Resume Grease Monkey after its readiness and test-world smoke checks pass. If the reset needs reversal, keep writers stopped and follow the fresh-instance restore procedure using the pre-reset snapshot.
