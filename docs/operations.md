# Svitlo_Api operations

Administrator procedures for the API server (requirements FR-2, FR-28, FR-32, Q24, Q25, Q26). Run every command in PowerShell on the API server unless stated otherwise.

## 1. Configuration on the server

The API reads its secrets from machine-level environment variables, never from a committed `appsettings*.json` file.

| Variable | Value |
|---|---|
| `ASPNETCORE_ENVIRONMENT` | `Production` |
| `ConnectionStrings__Svitlo` | `Server=<sql-server>;Database=SvitloDesktop;Integrated Security=True;Encrypt=True` |
| `Jwt__SigningKey` | A random key of at least 32 bytes, base64-encoded (see below) |
| `Anthropic__ApiKey` | Optional. The Anthropic API key for Ask (FR-31). Without it, Ask answers 503 and everything else works |

Create the signing key once and store it as a machine environment variable. Don't paste it anywhere else:

```powershell
$key = [Convert]::ToBase64String([System.Security.Cryptography.RandomNumberGenerator]::GetBytes(48))
[Environment]::SetEnvironmentVariable('Jwt__SigningKey', $key, 'Machine')
Remove-Variable key
```

- Replacing the key signs everyone out of their current access token. The desktop app then renews its tokens automatically with its refresh token.
- Without a key, the API refuses to start in any environment other than Development.

Set the Anthropic key the same way, from a prompt so that it is not left in the PowerShell history:

```powershell
$secure = Read-Host -AsSecureString "Anthropic API key"
[Environment]::SetEnvironmentVariable("Anthropic__ApiKey", [System.Net.NetworkCredential]::new("", $secure).Password, "Machine")
Remove-Variable secure
```

- Restart the API afterwards. The API logs a warning at startup when no key is set.
- Questions and the schedule data they need are sent to Anthropic. No login, account id or token is sent (FR-32).
- The model is `Anthropic:Model` in `appsettings.json`, `claude-opus-5-5` by default. The limits are `RateLimits:AskPerMinute` (5 per account per minute), `RateLimits:AskPerAccountPerDay` (50) and `RateLimits:AskServerPerMinute` (20 for all accounts together) and `RateLimits:AskServerPerDay` (500 for all accounts together). `AskServerPerDay` is the hard cap on daily Anthropic spending: each question makes two Claude calls. Lower it to spend less.
- On a developer machine, use user secrets instead: `dotnet user-secrets set "Anthropic:ApiKey" "<key>" --project Svitlo_Api`.

The API runs under a group managed service account (Q24).
- That account needs a SQL Server login with SELECT, INSERT, UPDATE and DELETE on the application tables, for example the `db_datareader` and `db_datawriter` roles.
- It must not have DDL permissions.

## 2. Database migrations

The API applies migrations only in Development. In Production, an administrator applies them before starting a new API version.

1. On a build machine with the repository checked out:

   ```powershell
   dotnet tool restore
   dotnet ef migrations script --idempotent --project Svitlo_Api --output migrate.sql
   ```

2. Run `migrate.sql` against the production database with an account that has DDL rights, for example with `sqlcmd -S <sql-server> -d SvitloDesktop -E -i migrate.sql`. The script is idempotent, so running it twice is safe.

3. Start the API and check `GET https://<api-host>/health`:
   - **200 with `"Healthy"`:** the schema matches.
   - **503 with "Database schema mismatch":** a migration is missing, or the database is newer than the API. The API log has a critical entry listing the migrations. The API checks the schema only once, so restart it after applying the missing migrations.

## 3. Resetting a forgotten password (FR-28)

Run the API executable with the `reset-password` command. Use the same environment variables as the service, under an account that can write to the database:

```powershell
& 'C:\Services\Svitlo_Api\Svitlo_Api.exe' reset-password <login>
```

- The command asks for the new password twice and doesn't echo it.
- Never put the password on the command line.
- When the password is reset:
  - the lockout is cleared
  - every session of the account is signed out; an access token already issued keeps working for at most 15 minutes
  - the account GUID stays the same
- The user then signs in with the new password and should change it in the app (FR-27).

## 4. Deleting one account's versions (Q25)

If an account submitted bad data, delete the versions it created. Their intervals are deleted with them (cascade).

```sql
DECLARE @Login nvarchar(32) = N'<login>';
DECLARE @AccountId uniqueidentifier = (SELECT Id FROM Users WHERE NormalizedLogin = UPPER(@Login));

SELECT Queue, ScheduleDate, Version FROM ScheduleSnapshots WHERE CreatedByUserId = @AccountId ORDER BY ScheduleDate, Queue, Version;

BEGIN TRANSACTION;
DELETE FROM ScheduleSnapshots WHERE CreatedByUserId = @AccountId;
COMMIT TRANSACTION;
```

- Check the `SELECT` output before running the `DELETE`.
- The deletion leaves gaps in the version numbers. History and diffs still work, because they compare each version with the next lower one that still exists.
- The next submission of a deleted day is compared with the latest version that remains.
- To stop the account from submitting again, reset its password (section 3). Its current access token keeps working for at most 15 more minutes, so check again after that time and delete any later versions.

## 5. Retention

- The API deletes versions whose schedule date is more than `Retention:Days` days (default 7) before today in Kyiv. It runs at startup and then every 24 hours.
- It also removes expired refresh tokens.
- Accounts and settings are never deleted.
- An invalid `Retention:Days` turns pruning off and logs a warning.

## 6. Desktop app configuration

The desktop app reads `appsettings.json` next to `Svitlo_Desktop.exe`. It has no connection string and no secrets.

- **API address:** set `Api:BaseUrl` to the API's https address, for example `https://svitlo-api.example.local/`. You can also set it per user or machine with the `Api__BaseUrl` environment variable. Without it, the app runs in limited mode with the banner "Server not configured".
- **Certificate:** the API's TLS certificate must be trusted by the PC. The app never skips certificate validation.
- **Files:** the app keeps its files under `%LocalAppData%\Svitlo_Desktop`:
  - `settings.json`: the last selected queue
  - `session.dat`: the refresh token, encrypted with DPAPI for the Windows user
  - `WebView2\`: the browser data
  - `logs\`: the log files

  Deleting `session.dat` signs the user out on that PC.
- **Event Log:** to log to the Windows Event Log instead of the files, set `Log:Sink` to `EventLog`. Then register the event source once, from an elevated PowerShell:

  ```powershell
  New-EventLog -LogName Application -Source Svitlo_Desktop
  ```

  If the source is missing, the app keeps logging to the files and writes a warning there.
