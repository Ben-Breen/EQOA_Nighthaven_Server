# Nighthaven Keyforge

Keyforge is the Nighthaven GM provisioning companion. Use **Open Keyforge** in the updated launcher or run `nighthaven-gm-gui.exe` directly.

`nighthaven-gm` and the Windows companion `nighthaven-gm-gui` share the same provisioning code and MySQL authorization. An authorized operator can grant Verified GM status to an enabled, enrolled account, or create an account and grant that status in the same transaction. Each request records one world and an approval reference.

## Set up the account authority

Apply [the shared account bootstrap](../../deployment/mysql/create_nighthaven_accounts.sql) if the shared schema is new. Then apply [the GM provisioning migration](../../deployment/mysql/add_gm_provisioning.sql) once to the same MySQL 8.4 instance. Use a migration administrator with identity-verified TLS. Follow the deployment procedure on a disposable instance before scheduling a live change. [MySQL deployment notes](../../deployment/mysql/README.md)

```powershell
mysql --no-defaults --no-login-paths --skip-reconnect --protocol=TCP --host=db.example.com --port=3306 --ssl-mode=VERIFY_IDENTITY --ssl-ca=C:/path/to/mysql-ca.pem --user=schema_admin --password --execute="source deployment/mysql/add_gm_provisioning.sql"
```

Give each operator a dedicated, named MySQL login restricted to their private source host. Use the same login name in the operator record and grant only the two routines. Use each MySQL username for one operator across host entries. Assign the actual shared account ID and insert one scope row for each world the operator is authorized to manage. The issuing DBA controls these mappings.

```sql
CREATE USER 'nh_provision_alice'@'approved-operator-host'
    IDENTIFIED BY RANDOM PASSWORD REQUIRE SSL;
GRANT EXECUTE ON PROCEDURE nighthaven_accounts.provision_verified_gm
    TO 'nh_provision_alice'@'approved-operator-host';
GRANT EXECUTE ON PROCEDURE nighthaven_accounts.get_gm_provisioning_receipt
    TO 'nh_provision_alice'@'approved-operator-host';

SET @operator_account_id = UNHEX('<approved shared account ID in hex>');
START TRANSACTION;
INSERT INTO nighthaven_accounts.gm_provisioning_operators (mysql_username, account_id)
VALUES ('nh_provision_alice', @operator_account_id);
INSERT INTO nighthaven_accounts.gm_provisioning_scopes (mysql_username, world_id)
VALUES ('nh_provision_alice', 'nighthaven');
COMMIT;
```

The routines run with a locked definer account. Keep EXECUTE grants limited to the named operator logins and leave each operator without table, proxy, or temporary-table privileges in the shared schema. Use row-based binary logging and restrict access to database logs that could capture credential verifiers. [MySQL stored object security](https://dev.mysql.com/doc/refman/8.4/en/stored-objects-security.html)

## Run the Windows companion

From the repository root, build and open the companion.

```powershell
dotnet restore tools/Nighthaven.GmProvisioning.Gui/Nighthaven.GmProvisioning.Gui.csproj --locked-mode
dotnet run --project tools/Nighthaven.GmProvisioning.Gui --configuration Release --no-restore
```

1. In **Connection**, select a saved profile or enter the MySQL host, port, operator username, trusted CA file, and expected server UUID. Enter the masked MySQL password or select your client PFX and supply its passphrase if needed. Select **Connect** to verify the database identity.
2. In **Provision**, choose whether to grant an existing account or create a Verified GM account. Select **Grease-Monkey** or **Nighthaven**, enter the shared account username and approval reference, and select **Review request**. Creating an account requires entering its initial password twice in masked fields.
3. In **Confirm**, verify the account, world, and approval, then select **Confirm and submit**. The companion shows the request ID and committed receipt after a successful submission.
4. In **Receipt lookup**, paste a request ID and select **Look up receipt**. If a submission loses its connection, the app keeps its request ID in this tab. Reconnect with the same operator and look up that ID before retrying.

After a receipt is verified, the companion saves its request ID, world, and verification time for your Windows account. In **Receipt lookup**, select it from **Saved receipts** and click **Look up receipt** to verify it again with the connected operator.

### Saved connection profiles

Select **Save…** in **Connection** and name the profile, for example `Grease-Monkey GM`. Keep the suggested name to update the selected profile, or enter a new name to save a copy. The app reopens with the last selected profile. Select **Remove** while disconnected to delete a saved profile.

Profiles store connection settings and certificate paths in `%LOCALAPPDATA%\Nighthaven\GmProvisioning\profiles.json` for your Windows account. Enter passwords and PFX passphrases in the masked field when connecting. The **(Manual connection)** option starts with the non-secret `NIGHTHAVEN_GM_DB_*` environment settings.

## Run the CLI

Set the database endpoint, trust root, expected server UUID, and operator username in the private terminal. Obtain the UUID from the deployment record. The tool opens its MySQL session on the first submitted request. It prompts for the operator password once, unless the process already received `NIGHTHAVEN_GM_DB_PASSWORD` from a secret provider or was configured for a client certificate.

```powershell
$env:NIGHTHAVEN_GM_DB_HOST = 'db.example.com'
$env:NIGHTHAVEN_GM_DB_PORT = '3306'
$env:NIGHTHAVEN_GM_DB_CA = 'C:/path/to/mysql-ca.pem'
$env:NIGHTHAVEN_GM_DB_SERVER_UUID = '<expected MySQL server UUID>'
$env:NIGHTHAVEN_GM_DB_USER = 'nh_provision_alice'

dotnet restore tools/Nighthaven.GmProvisioning/Nighthaven.GmProvisioning.csproj --locked-mode
dotnet run --project tools/Nighthaven.GmProvisioning --configuration Release --no-restore
```

- **Grant existing account** uses the shared account username. Existing credentials are preserved.
- **Create Verified GM** uses the specified username and an initial password entered twice with asterisks. Creation stores the shared account service's salted Argon2id verifier.
- **Check receipt** looks up a previously committed request from the same authorized operator. Keep the request ID for reconciliation if a connection fails during submission.

Enter the canonical world ID, `nighthaven` or `grease_monkey`, and a ticket or other approval reference. Confirm each change and use the menu again for additional requests. Type `exit` at the menu to close the database session. Prompts and results use color in a terminal. Set `NO_COLOR=1` to turn color off.

For a live Grease-Monkey test, have the DBA use the [Grease-Monkey provisioning setup](../../deployment/mysql/grant_grease_monkey_gm_provisioning.sql) with the approved operator's shared account username. Read the final `provisioning_status` result. `SET_OPERATOR_USERNAME` asks for that shared account, and `GREASE_MONKEY_SCOPE_MISSING` identifies a missing world assignment. Once it reads `READY`, grant a separate enrolled test account in `grease_monkey` using an approved test reference such as `NH-GM_Test-0000001`. Keep the request ID and use **Check receipt** to verify the committed grant.

For a new provisioning operator, the DBA can set `@gm_create_operator_identity = TRUE` with the approved shared username in that script. This creates the shared audit identity and assigns Grease-Monkey provisioning scope. Game login for that identity requires separate password enrollment. Use the companion to create or grant the target GM account after the setup returns `READY`.

A success result includes the shared account ID in hex, the world, and the request ID. The process reports the highest status encountered in the session. Status `0` means success, `1` means cancellation or failure, `2` means a configuration or terminal issue, and `3` means a commit was unconfirmed. If the connection fails during submission, open a new session and check the receipt before retrying.

### Certificate login without a MySQL password

Set `NIGHTHAVEN_GM_DB_CLIENT_PFX` to the private operator certificate bundle. Clear `NIGHTHAVEN_GM_DB_PASSWORD`. For a protected bundle, supply `NIGHTHAVEN_GM_DB_CLIENT_PFX_PASSWORD` through the process secret provider. The bundle password unlocks the local certificate key. MySQL authenticates the session using the certificate over TLS.

Have the DBA issue the dedicated login with `IDENTIFIED BY '' REQUIRE ISSUER '<operator CA DN>' AND SUBJECT '<operator certificate DN>'` in the example above. Use an operator-specific subject from a trusted issuer and retain the same routine grants and scope mapping. Protect the bundle with OS permissions and a passphrase. [MySqlConnector TLS options](https://mysqlconnector.net/connection-options/#ssltls-options)

## Connect GM commands

The `nighthaven_accounts.active_gm_authorizations` view supplies the account ID, world ID, role, authorization version, and one row per capability. Give the future command service a read-only identity for this view. The dispatcher must resolve the account from an authenticated session, verify the world and capability for each command, and enforce duty state. A suspended or revoked assignment, a disabled account, or an account without an enrolled credential drops out of the view.

The Release host checks the live view for certificate-authenticated operators mapped to shared accounts. The private NOD console supports GM status and audited duty entry and exit. Grease-Monkey also has an opt-in native command rehearsal pending original-client qualification. Use a separately authorized process for suspension and revocation. [Operator setup](../../docs/development/operations-tools.md#operator-diagnostics-and-gm-authority) · [Native command rehearsal](../../docs/feature-requests/NH-FR-001.md) · [Verified GM feature request](../../docs/feature-requests/NH-SEC-GM-001.md)

For the installed Grease-Monkey setup, use [the GM authority reader SQL](../../deployment/mysql/create_gm_authority_reader.sql) in your administrator connection. Save the generated reader password privately and read the server UUID and Jack's shared account reference from the final queries. From your launcher Windows account, run the setup script below. It maps the existing local developer certificate to that shared account and saves the reader password using Windows credential encryption.

```powershell
$serverUuid = Read-Host 'Verified MySQL server UUID'
$accountRef = Read-Host 'Authorized GM account reference in hex'
pwsh -NoProfile -File tools/Enable-GreaseMonkeyGmAuthority.ps1 -ServerUuid $serverUuid -AccountRef $accountRef
```

Restart Grease-Monkey from the launcher and check GM authorization in the NOD console. The existing passkey requirement still applies to duty activation.

## Verify on a disposable database

```powershell
dotnet build tools/Nighthaven.GmProvisioning/Nighthaven.GmProvisioning.csproj --configuration Release --no-restore
pwsh -File tests/Test-GmProvisioning.ps1 -MySqlBin '<MySQL 8.4 bin directory>'
```

Build `tools/Nighthaven.Accounts.Cli` in Release and add `-InteractiveCreate` from a terminal to exercise both hidden password prompts and verify the new login through the shared account CLI. The test provisions only synthetic accounts on its own loopback MySQL instance.
