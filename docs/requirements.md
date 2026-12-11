# Requirements: DTEK Kyiv Region shutdown schedule viewer with an API server, accounts and shared change history

> Status: **v3, all questions answered (Q1–Q30, see 7.0). FR-31 and FR-32 (Ask, with Claude) added 2026-12-11.** A separate ASP.NET Core Web API owns the database, and the desktop app has no database access. Users sign in with an account (login and password). Where a requirement below still says "follows Qn", the decision for Qn in 7.0 applies. Work starts with the prerequisite tasks PT-1 and PT-2, whose results must be written back here before the parser and fetcher are built.
>
> All paths in this document are relative to the repository root.

## 1. Summary

**Goal.** Build a WPF desktop app and an ASP.NET Core Web API in one solution.
- The desktop app reads the electricity shutdown schedule published by DTEK Kyiv Region on https://www.dtek-krem.com.ua/ua/shutdowns and shows it for the power queue (GPV group) the user picks.
- The desktop app sends each fetched schedule to the API.
- The API saves every changed version of each queue's schedule to SQL Server through EF Core.
- The desktop app shows how a day's shutdown intervals changed between saved versions:
  - outage time that was added is marked red
  - outage time that was removed is marked green
  - a change between a Definite and a Possible outage gets an orange "kind changed" border

All change history is computed from database data, which the desktop gets through the API.

**Actors.**
- **Signed-in user.** Has an account created by self-registration and signs in with a login and password. The API identifies the account by a random GUID. A signed-in user gets saving, history and a queue setting stored on the server.
- **Anonymous user.** Chose not to sign in. Uses limited mode: live view only, with no saving and no history.
- **Developer.** Runs the API (`Development`, LocalDB) and the desktop app (`Development`, local API URL).
- **Deployer / administrator.** Hosts the API (Q24), applies production migrations with a deployment step and registers the Event Log source once.

**Fixed decisions (from the user, not re-opened here).**
- The solution contains these projects:
  - `Svitlo_Desktop`: the WPF app on `net10.0-windows`, built on the existing template
  - `Svitlo_Api`: an ASP.NET Core Web API on .NET 10
  - `Svitlo_Contracts`: the DTOs shared by the desktop app and the API
- EF Core with the SQL Server provider exists only in `Svitlo_Api`. Development uses LocalDB.
- The desktop app has no EF Core or SQL packages and no connection string. It talks to the API only, over HTTPS, through a typed `HttpClient` behind an interface.
- The desktop app uses MVVM (CommunityToolkit.Mvvm), and DI and configuration through Microsoft.Extensions.Hosting.
- The desktop app fetches the page through an embedded WebView2 control using `ExecuteScriptAsync`. Bot protection is never spoofed or bypassed.
- Authentication uses a login and password:
  - The API creates a random GUID for each account at registration. Changing the password keeps the GUID.
  - The password is sent only at sign-in. The API returns a short-lived access token and a long-lived refresh token.
  - The desktop app caches only the refresh token, encrypted with DPAPI (CurrentUser), under `%LocalAppData%\Svitlo_Desktop`. The password is never stored on disk.
  - At startup the app signs in silently with the cached refresh token.
- Users create accounts themselves from a Register screen in the desktop app. Logins are unique. There is a minimum password length. Passwords are hashed on the server with ASP.NET Core Identity's `PasswordHasher` (PBKDF2).
- Limited mode applies when the API is unreachable, the API URL is not configured, or the user is not signed in. Limited mode shows the live schedule and nothing else: no saving and no history.
- Schedule versions are shared. Each version is stored once per queue and date, with a server-assigned `Version` and `RecordedAtUtc`. Each user's selected queue is stored on the server per account and also cached locally.
- Every refresh sends all queues present in the fetched data. Only the selected queue is displayed.
- Refresh happens only when the user clicks the Refresh button.
- The xUnit tests have a `DisplayName` on every test. The `dotnet-code-conventions` rules apply.
- PT-1 (real data fixture) and PT-2 (WebView2 spike) come before the main work.

**Analyst decisions in this version (reviewers may object).**
- The desktop app posts the raw schedule JSON. The API parses it again (FR-9).
- The parser, merge, hash and diff live in one shared class library, `Svitlo_Core` (FR-21).
- Reasons:
  - The desktop app needs the parser for limited mode (FR-17).
  - The API must compute the content hash and the version itself (Q21).
  - Re-parsing on the server means only data that passes the parser's checks is stored.
  - One shared library avoids duplicate code (.claude/skills/dotnet-code-conventions/SKILL.md, "Reuse existing code").

**In scope.** PT-1 and PT-2, plus the following.
- **API:**
  - configuration and migrations, with a schema check at startup
  - health endpoint
  - registration, sign-in and token refresh
  - schedule submission with server-side parsing, duplicate skipping and safe handling of concurrent writes
  - read endpoints for dates, history and snapshots
  - per-account queue setting
  - background retention pruning
  - logging
- **Desktop:**
  - sign-in and Register screens, silent sign-in, encrypted refresh-token cache
  - API client
  - limited mode with a Retry button
  - local queue cache
  - WebView2 fetching and challenge panel
  - the main window: queue and date selectors, Refresh button, status bar, banner, 48-cell timeline, interval list, history list, diff and whole-day diff with a legend
  - logging to a rolling file or the Event Log
- **Tests:** parser, merge, hash, diff, duplicate skipping, concurrent saving, authentication and the API client.

**Out of scope.**
- Automatic or scheduled refresh, notifications and live push between clients.
- Showing more than one queue at the same time.
- Looking up a queue from an address. Other DTEK regions or sites.
- Bypassing bot protection.
- The API fetching the DTEK page itself. The page is behind Incapsula.
- Any database access from the desktop app, and any local database on the desktop.
- Roles, an admin UI, and external identity providers (Windows, Entra ID, OAuth).
- Email, and any password-recovery flow that needs email (see Q28).
- Showing in the UI which user created a version.
- Provisioning or backing up the database server. Hosting the API is open (Q24).
- Buffering data fetched in limited mode for saving later.
- Exporting data, localizing the UI into more than one language, and installers.

## 2. Existing code investigated

The repository holds only the template WPF project plus documentation and tooling. There is no domain code, API, database code, tests or `appsettings*.json`.

| Area | Files (path:line) | What it does today |
|---|---|---|
| Solution | Svitlo_Desktop.slnx:1-3 | One project, `Svitlo_Desktop/Svitlo_Desktop.csproj` (line 2). |
| Desktop project | Svitlo_Desktop/Svitlo_Desktop.csproj:1-11 | `Microsoft.NET.Sdk` (line 1), `WinExe` (4), `net10.0-windows` (5), `Nullable` (6), `ImplicitUsings` (7), `UseWPF` (8). No `PackageReference` or content items. |
| User project file | Svitlo_Desktop/Svitlo_Desktop.csproj.user:1-4 | Empty `PropertyGroup`. Git-ignored through `*.user` (.gitignore:9). |
| Application | Svitlo_Desktop/App.xaml:1-9 | `x:Class="Svitlo_Desktop.App"` (line 1). `StartupUri="MainWindow.xaml"` (line 5). Empty resources (lines 6-8). |
| Application code-behind | Svitlo_Desktop/App.xaml.cs:1-14 | Empty `partial class App` (lines 10-12). Unused usings `System.Configuration` and `System.Data` (lines 1-2). |
| Main window | Svitlo_Desktop/MainWindow.xaml:1-12 | `Title="MainWindow"`, 450×800 (line 8). Empty `Grid` (lines 9-11). |
| Main window code-behind | Svitlo_Desktop/MainWindow.xaml.cs:1-24 | A parameterless constructor that only calls `InitializeComponent()` (lines 19-22). Mostly unused usings (lines 1-10). |
| Assembly info | Svitlo_Desktop/AssemblyInfo.cs:3-10 | `ThemeInfo` (no theme dictionaries; generic dictionary in the source assembly). |
| Project rules | CLAUDE.md | Purpose: "saves … to a database". Stack: "EF Core … on LocalDB", WebView2 because of Incapsula, one test project. `dotnet ef` commands target `Svitlo_Desktop`. Desktop folder layout including `Data/`. Rules: conventions, review before commit, code-behind limits, `IScheduleSource`, Kyiv dates and UTC timestamps, no bypass, no committed secrets, LocalDB integrated security, requirements before code. |
| Coding conventions | .claude/skills/dotnet-code-conventions/SKILL.md | No `var` for simple types or method results. Braces on every `if`. One type per file. Reuse existing code. xUnit `DisplayName`. |
| Review checklist | .claude/skills/independent-code-review/references/review-checklist.md | Rates as High: weak or missing password hashing, disabled certificate validation, hardcoded keys. Flags a missing `[Authorize]`, disabled JWT validation, secrets in config or logs, and `Random` used for security values. |
| Code reviewer | .claude/agents/code-reviewer.md | Reports critical and high security findings in a SECURITY ALERT line. |
| Ignore rules | .gitignore:9, :21, :45, :48, :57, :292-293 | Ignores `*.user`, `[Dd]ebug/`, `[Oo]bj/`, `[Ll]ogs/`, `.vs/`, `*.mdf`, `*.ldf`. There is no rule for `appsettings*.json`. |
| Generated files | Svitlo_Desktop/obj/Debug/net10.0-windows/App.g.cs, MainWindow.g.cs | Generated from the XAML. Git-ignored. |
| Previous requirements | docs/requirements.md (v2) | v2 had the desktop app connect directly to SQL Server, with a GUID derived from the Windows SID. v3 replaces it. |

## 3. Interactions with existing code

| # | Existing element | Interaction | Impact |
|---|---|---|---|
| 1 | Svitlo_Desktop.csproj:1 (`Microsoft.NET.Sdk`) | The desktop code builds here. `Svitlo_Api` uses `Microsoft.NET.Sdk.Web`. | Preserve |
| 2 | Svitlo_Desktop.csproj:5 (`net10.0-windows`) | `Svitlo_Contracts` and `Svitlo_Core` must target `net10.0` so that both the desktop app and the API can reference them. The desktop test project targets `net10.0-windows`. | Preserve; verify package compatibility |
| 3 | Svitlo_Desktop.csproj:6-7 (`Nullable`, `ImplicitUsings`) | The new projects enable both settings, for consistency. Nullable DTO fields (`SiteUpdatedAt`) must compile without warnings. | Preserve; mirror |
| 4 | Svitlo_Desktop.csproj:4, :8 (`WinExe`, `UseWPF`) | The desktop app has no console, so it logs to a file or the Event Log (NFR-4). | Preserve |
| 5 | Svitlo_Desktop.csproj:3-9 (no references) | Add CommunityToolkit.Mvvm, Microsoft.Extensions.Hosting, Microsoft.Extensions.Http, Microsoft.Web.WebView2, Serilog.Extensions.Hosting with Serilog.Sinks.File, Microsoft.Extensions.Logging.EventLog and System.Security.Cryptography.ProtectedData. Add project references to `Svitlo_Contracts` and `Svitlo_Core`. Never add `Microsoft.EntityFrameworkCore*`, `Microsoft.Data.SqlClient` or `System.Data.SqlClient`. | Change |
| 6 | Svitlo_Desktop.csproj (no content items) | Add `appsettings.json` and `appsettings.Development.json`, copied to the output folder. Their keys are `Api:*`, `Fetch:*` and `Log:Sink`. There is no connection string. | Change |
| 7 | App.xaml:1, App.xaml.cs:5, :10 | Linked to the generated `App.g.cs`. Startup code goes here. | Preserve name and namespace; change body |
| 8 | App.xaml:5 (`StartupUri`) | Bypasses DI. | Change (remove) |
| 9 | App.xaml:6-8 | Holds the diff brushes, the On/Definite/Possible looks, the banner styles and the converters. | Change |
| 10 | App.xaml.cs:10-12 | Must build the host, show the window, run the health check, sign in silently, load the queue and dispose the host. Migration and pruning move to the API. | Change |
| 11 | App.xaml.cs:1-2 (`System.Configuration`, `System.Data`) | Unused. `System.Data` also hints at ADO.NET, which the desktop app must not use. | Change (remove) |
| 12 | MainWindow.xaml:8 | The window must fit the selectors, banner (with Retry and Sign in), account area, legend, timeline, lists, status bar and WebView panel. | Change |
| 13 | MainWindow.xaml:9-11 | Layout. The sign-in and Register screens go in `Views/`. | Change |
| 14 | MainWindow.xaml:6 (`xmlns:local`) | Add namespace mappings for `ViewModels`, `Views`, `Converters` and WebView2. | Preserve; extend |
| 15 | MainWindow.xaml.cs:19-22 | Takes the view model from DI. Hosts WebView2 with the user data folder `%LocalAppData%\Svitlo_Desktop\WebView2`. | Change |
| 16 | MainWindow.xaml.cs:1-10 | Unused usings. | Change (remove) |
| 17 | AssemblyInfo.cs:3-10 | Generic theme lookup for the timeline control. | Preserve |
| 18 | Svitlo_Desktop.slnx:2 | Add `Svitlo_Api`, `Svitlo_Contracts`, `Svitlo_Core`, `Svitlo_Desktop.Tests` and `Svitlo_Api.Tests`, so that `dotnet test Svitlo_Desktop.slnx` runs every test. | Change |
| 19 | Svitlo_Desktop.csproj.user:3; .gitignore:9 | Must hold no required setting or secret. | Preserve |
| 20 | .gitignore:292-293 | The LocalDB files that the API creates in Development are never committed. | Preserve |
| 21 | .gitignore (no `appsettings*.json` rule) | Both apps' appsettings files are committed. They must contain no credentials, JWT signing key or SQL password (Q24, Q26). | Verify |
| 22 | docs/requirements.md | This document. | Change |
| 23 | CLAUDE.md (Purpose) | Must say that data is saved through the API, and mention accounts. | Change |
| 24 | CLAUDE.md (appsettings; EF on LocalDB) | EF Core and SQL Server only in `Svitlo_Api`. LocalDB is Development only. The desktop config has no connection string. | Change |
| 25 | CLAUDE.md (one test project) | Add `Svitlo_Api.Tests`. | Change |
| 26 | CLAUDE.md (commands) | `dotnet ef … --project Svitlo_Desktop` would fail once EF leaves the desktop project. Change it to `--project Svitlo_Api`, and add `dotnet run --project Svitlo_Api`. | Change |
| 27 | CLAUDE.md (folder layout) | `Data/` and `Migrations/` move to `Svitlo_Api`. The parser, merge, hash and diff move to `Svitlo_Core`. The DTOs go to `Svitlo_Contracts`. Desktop `Services/` holds the fetcher, API client and token store. | Change |
| 28 | CLAUDE.md and SKILL.md (conventions) | All new C#, including the API, follows the conventions. | Preserve (follow) |
| 29 | CLAUDE.md (independent review) | The authentication and token code must be reviewed before commit. | Preserve (follow) |
| 30 | CLAUDE.md (code-behind; `IScheduleSource`) | WebView2 hosting stays in code-behind. The API client, token store and health check go in services. | Preserve (follow) |
| 31 | CLAUDE.md (Kyiv dates, UTC) | Constrains the parser, the API storage, the pruning cutoff and the display. | Preserve (follow) |
| 32 | CLAUDE.md (no bypass) | Constrains the fetcher and the challenge panel. | Preserve (follow) |
| 33 | CLAUDE.md (no secrets; LocalDB integrated security) | Now applies to the API: its connection string and JWT signing key (Q24, Q26). The desktop app has no connection string. | Change |
| 34 | CLAUDE.md (requirements before code) | The results of PT-1 and PT-2 are written back here before the parser and fetcher are built. | Preserve (follow) |
| 35 | CLAUDE.md (Incapsula) | PT-2 checks this premise. It is also the reason the API cannot fetch the page itself (Q25). | Verify |
| 36 | review-checklist.md | Weak password hashing, disabled certificate validation, hardcoded keys, a missing `[Authorize]`, disabled JWT validation, secrets in logs and a non-cryptographic random generator for tokens are all reportable findings. | Verify (NFR-8) |
| 37 | obj/.../App.g.cs, MainWindow.g.cs | Regenerated after #8 and #15. | Verify (the build succeeds) |

## 4. Functional requirements

### PT-1 Real data sample fixture (prerequisite)
Requirement: Before the parser (FR-7) is implemented, a real schedule JSON sample shall be committed as a test fixture in `Svitlo_Desktop.Tests`. The user copies it from the browser DevTools after opening the page in a normal browser. Assumptions A1–A3, the FR-7 slot table and whether `update` is a comparable timestamp (FR-9) shall then be confirmed or corrected in this document.
Acceptance criteria:
- Given the fixture is committed, When the test projects build, Then the fixture is copied to the test output of `Svitlo_Desktop.Tests`. `Svitlo_Api.Tests` uses it as a linked file.
- Given the fixture, When it is reviewed, Then this document records:
  - the JavaScript path to the data
  - the field names
  - the format of `update`, and whether it is comparable
  - the meaning of every slot value
  - the size of the serialized data
  - A1–A3 marked as verified, or rewritten
- Given the structure differs from A1, When the difference is found, Then FR-5, FR-7 and FR-9 are updated before any parser code is written.
- Given the fixture, When it is inspected before committing, Then it contains only the schedule JSON: no cookies, no HTML and no personal data.
Related interactions: #18, #34

**PT-1 result (2026-12-03).** The fixture is `Svitlo_Desktop.Tests/Fixtures/schedule-fact.json`. It was copied from DevTools as `DisconSchedule.fact`. It is 6,274 bytes pretty-printed, holds one day and all 12 queues, and contains no personal data.
- **Shape:** `{ "data": { "<dayTs>": { "GPV<q>": { "1".."24": "<value>" } } }, "update": "dd.MM.yyyy HH:mm", "today": <dayTs> }`. Every queue has all 24 hour keys.
- **Day key:** `1796248800` = 2026-12-02T22:00Z = **2026-12-03 00:00 Europe/Kyiv**, so day keys are Kyiv midnights. `today` repeats today's day key. The sample has only today; tomorrow appears as a second key when published (Q12).
- **`update`:** a Kyiv wall-clock timestamp with minute resolution (`"03.12.2026 11:05"`). It can be compared once parsed with the `dd.MM.yyyy HH:mm` format in Europe/Kyiv, so the FR-9 stale check applies.
- **Values present:** `yes` (131), `no` (133), `first` (17), `second` (7). `maybe`, `mfirst` and `msecond` do not occur in this sample.
- **Meaning check:**
  - Every `first` directly follows a `no` hour (for example GPV1.1 hours 2–4 `no`, hour 5 `first`), so the outage continues into the first half of the hour.
  - Every `second` directly precedes a `no` hour (for example GPV1.1 hour 22 `second`, hours 23–24 `no`), so the outage starts at :30.
  - There were 0 exceptions across 288 hours. This confirms `no` = Definite outage, `yes` = power on, `first` = outage in the first half and `second` = outage in the second half.
- **Still open:** the meaning of `maybe`, `mfirst` and `msecond` comes from the legend (A2). It is checked again the first time one appears in real data, and the parser rejects unknown values (FR-7).
- **Not yet done:** the user has not yet compared one hour against the page's visual legend.
- **Fixture copy criterion:** met. `Svitlo_Desktop.Tests` copies `Fixtures/**/*.json` to its output, and `ScheduleParserFixtureTests` reads the fixture from there.

### PT-2 WebView2 spike (prerequisite)
Requirement: Before FR-5 and FR-6 are fully built, a small spike shall load the page in WebView2 inside MainWindow and log:
- the navigation result
- the HTTP status, where available
- whether the schedule object exists
- whether a challenge page appeared

The spike follows the no-bypass rule.
Acceptance criteria:
- Given the spike runs, When the page loads, Then the outcome is recorded here as one of:
  - (a) real page delivered
  - (b) challenge shown and completable by the user
  - (c) hard block
- Given outcome (c), When it is recorded, Then work on FR-5 and FR-6 stops and the approach is re-planned with the user.
- Given the panel is collapsed, When the spike loads the page, Then it records whether navigation and `ExecuteScriptAsync` work while the control is not visible.
- Given the full feature is built, When the spike code is no longer needed, Then it may be discarded. It does not need to meet the test requirements.
Related interactions: #12, #13, #15, #32, #34, #35

**PT-2 result (2026-12-03): outcome (a), real page delivered.**
- **How it ran:** the spike is `Svitlo_Desktop/MainWindow.xaml(.cs)`, started with `--auto --exit`. Its log is `%LocalAppData%\Svitlo_Desktop\spike\pt2-spike.log`. The WebView2 Runtime is 158.0.4370.45, and the user data folder was `%LocalAppData%\Svitlo_Desktop\WebView2`, freshly created on the first run.
- **Hidden panel:** the control initialised while it was collapsed. Navigation and `ExecuteScriptAsync` worked with the panel hidden. `DisconSchedule.fact` (1 day, 12 queues, `update` "03.12.2026 11:05") was readable 2 s after `Navigate`, while the document was still `readyState=interactive`. No challenge page was shown.
- **Visible panel:** `NavigationCompleted` reported `success=True, http=200`, and the schedule was read after 2 s. No challenge page was shown.
- **ConnectionAborted:** before the visible run's success there was one `success=False, webError=ConnectionAborted` event. It came from the hidden run's navigation being replaced by the next `Navigate` call, not from the site. FR-5 shall ignore `ConnectionAborted` for a navigation that the app itself replaced.
- **Consequences:**
  - The WebView2 approach is confirmed.
  - FR-5 can read the data as soon as the schedule object exists, without waiting for `readyState=complete`. It polls the read script every 2 s until the timeout.
  - FR-6 (challenge panel) stays, because Incapsula may still challenge later or from other networks. It was not triggered in this run.
- **Spike code:** replaced by the FR-1 main window and `ScheduleFetcher` (FR-30).

### FR-1 Desktop startup and composition
Requirement: At startup the desktop app shall:
- build a Microsoft.Extensions.Hosting host from `appsettings.json` and `appsettings.{Environment}.json`
- register its services, view models and windows in DI
- show the main window resolved from DI, before the health check (FR-17) finishes

`StartupUri` shall not be used.
Acceptance criteria:
- Given `App.xaml` has no `StartupUri`, When the app starts, Then exactly one main window is shown, and its `DataContext` is the main view model from DI.
- Given the health check or silent sign-in is running, When the window is shown, Then the status bar shows "Connecting to server…", and the queue selector and Refresh are disabled until it finishes.
- Given the main window closes, When the app exits, Then the host is stopped and disposed.
- Given `appsettings.json` is missing, When the app starts, Then a message names the missing file, and the app exits without an unhandled exception.
- Given `Api:BaseUrl` is missing, empty or not an absolute `https` URL, When the app starts, Then it enters limited mode with the banner "Server not configured" and logs an error.
Related interactions: #5, #6, #7, #8, #10, #15

### FR-2 API configuration, database and schema migration
Requirement: `Svitlo_Api` shall read the connection string `ConnectionStrings:Svitlo`. EF Core and SQL Server are used only in this project.
- **Development:**
  - `appsettings.Development.json` sets `Server=(localdb)\MSSQLLocalDB;Database=SvitloDesktop;Trusted_Connection=True`.
  - The API applies all pending migrations at startup.
- **Production:**
  - The connection string form and the API's SQL authentication follow Q24.
  - A deployment step applies migrations: either `dotnet ef migrations script --idempotent` or a migration bundle, run by an administrator. The API never applies migrations itself outside Development.
- **Schema check:** At startup, outside Development, the API compares the applied migrations with the migrations it was built with.
  - If any are pending or unknown, the API logs a critical entry.
  - It then answers `/health` and every data endpoint with 503 and the reason "Database schema mismatch".
Acceptance criteria:
- Given Development and no `SvitloDesktop` database, When the API starts, Then the database is created with every table from FR-9, FR-10, FR-22 and Q26.
- Given Development and an up-to-date database, When the API starts, Then no schema change is made.
- Given Production and one pending migration, When the API starts, Then no DDL is executed, and `GET /health` returns 503 with "Database schema mismatch".
- Given Production and a database migrated by the idempotent script, When the API starts, Then `GET /health` returns 200.
- Given the API connects, When the target is logged, Then the server and database names appear, and a password never appears.
- Given a developer runs `dotnet ef database update --project Svitlo_Api` without setting an environment, When it runs, Then it targets the Development LocalDB.
Related interactions: #20, #21, #24, #26, #33

### FR-3 Queue selection
Requirement: The desktop app shall offer exactly these 12 queues, in this order: 1.1, 1.2, 2.1, 2.2, 3.1, 3.2, 4.1, 4.2, 5.1, 5.2, 6.1, 6.2.
- When signed in, the selection is saved to the server per account (FR-10) and restored at sign-in.
- The local cache (FR-26) is used only when the user is not signed in or the API is unreachable.
Acceptance criteria:
- Given no queue is saved on the server and no queue is in the cache, When the app starts, Then no queue is selected, Refresh is disabled, and the timeline shows "Select a queue".
- Given account A saved 3.2, When A signs in on another PC, Then 3.2 is selected.
- Given accounts A (3.2) and B (1.1), When each signs in, Then each sees their own queue.
- Given the user changes the queue, When it changes, Then the dates, timeline, intervals and history show only the new queue.
- Given a saved or cached value that is not one of the 12 queues, When it is loaded, Then it is treated as "no queue saved".
Related interactions: #12, #13

### FR-4 Manual refresh
Requirement: The desktop app shall fetch the schedule only when the user clicks Refresh. Refresh is disabled while a refresh runs and while no queue is selected. Refresh is available in limited mode.
Acceptance criteria:
- Given a selected queue and no running refresh, When the user clicks Refresh, Then one fetch starts and the status bar shows "Refreshing…".
- Given a refresh is running, When the user tries to click Refresh, Then nothing happens because the button is disabled.
- Given the app has started, When no button is clicked, Then no request is made to dtek-krem.com.ua.
- Given limited mode because the API was unreachable, When the user clicks Refresh, Then the app first retries the connection (FR-17), and then fetches.
Related interactions: #13, #15

### FR-5 Fetching through WebView2
Requirement: The desktop app shall load the page in WebView2 with the user data folder `%LocalAppData%\Svitlo_Desktop\WebView2`, created if missing. It shall read the schedule with `ExecuteScriptAsync` and return it as JSON text through `IScheduleSource`, which exposes no WebView2 types.

Timeouts:
- `Fetch:PageLoadTimeoutSeconds`, default 30, applies to a normal load.
- `Fetch:ChallengeTimeoutSeconds`, default 180, counts from the moment the challenge panel is shown (A8).
Acceptance criteria:
- Given the page exposes the schedule object (A1, confirmed by PT-1), When the read script runs, Then the fetcher returns the serialized data, including `update`.
- Given no challenge and no data within 30 s, When the timeout passes, Then the refresh stops, the status bar shows "Timed out after 30 s", and nothing is sent to the API.
- Given a challenge is detected 10 s after Refresh and the user does not complete it, When 180 s pass after the panel is shown, Then the status bar shows "Timed out after 180 s".
- Given `Fetch:PageLoadTimeoutSeconds` is 45, When a refresh runs, Then 45 s is used.
- Given a timeout key is missing, non-numeric, zero or negative, When a refresh runs, Then the default is used and a warning is logged.
- Given navigation fails (network, DNS or HTTP error), When the error is reported, Then the status bar shows it and nothing is sent to the API.
- Given the WebView2 Runtime is missing, When a refresh starts, Then the user is told that the Microsoft Edge WebView2 Runtime is required, and the app does not crash.
- Given the user data folder cannot be created, When a refresh starts, Then the status bar names the folder and the refresh stops.
- Given unit tests run, When the parser, diff or API client is tested, Then no WebView2 instance is created.
Related interactions: #5, #15, #30, #32, #35

### FR-6 Bot-protection challenge handling
Requirement: The WebView2 control shall stay hidden, and the window has no control to show it (changed 2026-12-11: users do not need the page itself). It appears only when the page loads without the schedule object, under a note asking the user to complete the check, and hides again when the check is cleared. After the user completes the check, the data is read again within the same refresh.

The system shall not:
- change the user agent
- inject or modify cookies
- run scripts that solve or skip the challenge
- use any other means to avoid the protection

Cookies that the site sets during normal browsing persist in the user data folder. This is accepted browser behaviour.
Acceptance criteria:
- Given the schedule is delivered directly, When a refresh runs, Then the panel never becomes visible.
- Given a check page, When the read script finds no schedule object, Then the panel expands and the status bar shows "Challenge – complete the check on the page".
- Given the check is cleared, When the schedule object is found, Then the panel hides again.
- Given the user completes the check, When the data becomes readable, Then the data is read, the panel collapses, and the refresh continues.
- Given the challenge timeout passes, When the refresh stops, Then the panel stays expanded, so the user can still complete the check and press Refresh, until a later refresh succeeds.
- Given the panel is expanded, When a later refresh gets the schedule, with or without a check, Then the panel hides.
- Given a code review, When the fetcher and code-behind are inspected, Then they contain no user-agent override, no cookie writes and no scripted interaction with challenge elements.
Related interactions: #12, #13, #15, #32

### FR-7 Parsing slot values into half-hour cells
Requirement: The parser in `Svitlo_Core` is used by the desktop app for display in limited mode and by the API for storage. For every queue and every day entry in the fetched data, including tomorrow's, it shall produce 48 half-hour cells:
- Cell `i` covers wall-clock `[i×30 min, (i+1)×30 min)` of that date in Europe/Kyiv.
- Each cell is On, Definite or Possible.
- Hour key `"h"` (1–24) covers cells `2(h−1)` and `2(h−1)+1`.
- There are always 48 cells, including on DST days.

PT-1 confirmed the rows for `yes`, `no`, `first` and `second`. The rows for `maybe`, `mfirst` and `msecond` are still Assumption A2, because none of these values occurred in the sample.

| Value | First half (`:00–:30`) | Second half (`:30–:00`) |
|---|---|---|
| `yes` | On | On |
| `no` | Definite | Definite |
| `maybe` | Possible | Possible |
| `first` | Definite | On |
| `second` | On | Definite |
| `mfirst` | Possible | On |
| `msecond` | On | Possible |

Acceptance criteria:
- Given each of the 7 values in hour 1, When parsed, Then cells 0 and 1 match the table. There is one test per value.
- Given the PT-1 fixture, When it is parsed, Then the cells for at least one queue and day equal the expected cells written down in the test.
- Given hour `"24"` = `second`, When parsed, Then cell 46 is On and cell 47 is Definite.
- Given entries for 2026-12-03 and 2026-12-04, When parsed, Then each date is produced for every queue present.
- Given 2026-10-25 (a 25-hour day) with 24 hour keys, When parsed, Then 48 cells are produced, mapped by wall-clock hour.
- Given an unknown slot value, When parsed, Then that queue's day fails with an error naming the value and hour. Other days and queues are unaffected.
- Given missing hour keys, When parsed, Then that day fails. Missing hours are never treated as On.
- Given a Unix-timestamp day key, When parsed, Then the ScheduleDate is its calendar date in Europe/Kyiv.
- Given a day key that is not 00:00 Europe/Kyiv, has leading zeros or is outside the supported date range, When parsed, Then that day fails with an error. Other days are unaffected.
- Given the same (queue, date) more than once in the data (a repeated day key or a repeated queue key within a day), When parsed, Then every copy is dropped, valid or not, and one duplicate error is reported, so one submission never yields two results, or a silently chosen one, for a (Queue, ScheduleDate).
- Given an hour key outside 1–24, with leading zeros, or repeated, When parsed, Then that queue's day fails.
- Given `today` missing, not a number or out of range, When parsed, Then `today` is empty and the days are still parsed.
- Given any malformed input, When parsed, Then the parser throws nothing other than `ScheduleFormatException` (for text that is not JSON or has no `data` object).
- Error messages may contain raw key text from the input. The API encodes or truncates them before writing them to logs or responses.
- Given no entry for the selected queue, When the desktop app shows the data, Then the status bar says that no data was found for that queue.
Related interactions: #3, #31

### FR-8 Merging cells into intervals
Requirement: `Svitlo_Core` shall merge each run of adjacent cells with the same outage kind into one interval `[Start, End)`, as wall-clock times on the ScheduleDate with 30-minute resolution. End may be 24:00. On cells produce no interval.
Acceptance criteria:
- Given cells 4–7 Definite, When merged, Then one interval 02:00–04:00 Definite is produced.
- Given cells 4–5 Definite and 6–7 Possible, When merged, Then two intervals are produced: 02:00–03:00 Definite and 03:00–04:00 Possible.
- Given cells 46–47 Definite, When merged, Then the interval is 23:00–24:00, shown as "24:00".
- Given all 48 cells On, When merged, Then zero intervals are produced.
- Given all 48 cells Definite, When merged, Then one interval 00:00–24:00 is produced.
- Given Definite cells 2–3 and 6–7, When merged, Then two intervals are produced.
Related interactions: #31

### FR-9 Schedule submission and shared snapshot storage
Requirement: After a successful fetch, a signed-in desktop app shall send the raw schedule JSON and its client `FetchedAtUtc` to the API in one request. The API shall parse every queue and day (FR-7, FR-8) and compute a content hash over each day's intervals. It shall insert a `ScheduleSnapshot` with its `ShutdownInterval` rows (Id, SnapshotId, Start, End, Kind) only when either:
- no snapshot exists for that (Queue, ScheduleDate), or
- the hash differs from the hash of the snapshot with the highest `Version` for that (Queue, ScheduleDate).

`ScheduleSnapshot` fields:

| Field | Source |
|---|---|
| Id | Generated |
| Queue | Parsed data |
| ScheduleDate | Parsed data |
| Version | Latest + 1, starting at 1 |
| RecordedAtUtc | Server `SYSUTCDATETIME()` at insert |
| FetchedAtUtc | Client |
| SiteUpdatedAt | Parsed `update` |
| ContentHash | Computed by the API (format below) |
| CreatedByUserId | From the access token, never from the request body |

ContentHash format (stored, so it must never change): each interval is written as `{StartCell}-{EndCell}-{Code};`. Cells are 0–48 in invariant digits. Code is `D` for Definite and `P` for Possible. Entries are sorted by StartCell, then EndCell, then Code. The hash is the lowercase hex SHA-256 of the UTF-8 text. A day with no intervals hashes the empty string. A unit test pins known values.

Stale check (PT-1 confirmed that `update` is comparable):
- `update` is parsed as `dd.MM.yyyy HH:mm` in Europe/Kyiv and stored in SiteUpdatedAt.
- A day whose SiteUpdatedAt is strictly older than the latest version's SiteUpdatedAt is skipped as stale.
- An equal SiteUpdatedAt is not stale, because `update` has only minute resolution. The content hash decides.
- If `update` is missing or cannot be parsed, SiteUpdatedAt is null and no stale check is made.

The response lists one result per (Queue, ScheduleDate): Saved, Unchanged, Stale or ParseError.
Acceptance criteria:
- Given no snapshot for 1.1 on 2026-12-03, When a submission contains that day, Then Version 1 is saved, with RecordedAtUtc set by the server.
- Given the latest version has identical intervals, When the same day is submitted, Then nothing is saved, and the result is Unchanged.
- Given account A saved a version and account B submits identical content, When B's request runs, Then nothing is saved.
- Given the same intervals in a different order, When the hash is computed, Then it is equal.
- Given a difference only in Kind, When the hash is computed, Then it differs and a new version is saved.
- Given a submission containing 12 queues × 2 dates where only 3 days changed, When it is processed, Then 3 versions are saved and the desktop status shows "Saved 3 new version(s)".
- Given the latest version has 2 intervals and the new day has 0, When it is processed, Then a version with zero intervals is saved.
- Given a queue or date is absent from the data, When processed, Then nothing is saved for it. An absent day is not the same as a day that is all On.
- Given `update` is comparable (PT-1) and older than the latest version's, When processed, Then the result is Stale and nothing is saved.
- Given one day fails to parse, When processed, Then the other days are still processed, and that day's result is ParseError with the message.
- Given a request without a valid access token, When it arrives, Then the API returns 401 and saves nothing.
- Given a database write fails, When saving, Then no snapshot without its intervals remains, and the desktop app shows "Error: …".
- Given the desktop app is in limited mode, When a refresh succeeds, Then no submission is sent.
Related interactions: #3, #31, #36

### FR-10 Per-account queue setting on the server
Requirement: The API shall store settings in `UserSetting` (UserId → Users.Id, Key, Value) with a unique constraint on (UserId, Key). The selected queue is stored under one fixed key. The API reads and writes only the rows of the account in the access token. A value that is not one of the 12 queues is rejected with 400.
Acceptance criteria:
- Given no row for the account, When it saves 2.1, Then one row is created.
- Given a row exists, When the account saves 5.2, Then the row is updated, and no second row is created.
- Given accounts A and B, When A saves, Then B's row is unchanged.
- Given the same account saves different queues from two PCs at the same moment, When both finish, Then exactly one row exists, holding one of the two values, and no error is shown.
- Given the value "7.1", When it is saved, Then the API returns 400 and the row is unchanged.
Related interactions: #36

### FR-11 Date selection
Requirement: The desktop app shall list, newest first:
- when signed in and connected: every ScheduleDate that has at least one version for the selected queue, as returned by the API
- in limited mode: the dates in the last fetched data

The default is today in Europe/Kyiv if it is listed, otherwise the newest listed date.
Acceptance criteria:
- Given versions for 2026-12-02 and 2026-12-03, When queue 1.1 is selected, Then the list shows 2026-12-03 and then 2026-12-02.
- Given today is 2026-12-03 and it has data, When dates load, Then 2026-12-03 is selected.
- Given today has no data and 2026-12-04 and 2026-12-02 do, When dates load, Then 2026-12-04 is selected.
- Given no data for the queue, When it is selected, Then the list is empty and the timeline shows "No data – press Refresh".
- Given a refresh saved a new date, When the refresh ends, Then the date appears without a restart.
- Given another account saved a new date, When this user refreshes or changes the queue, Then the date appears.
Related interactions: #12, #13

### FR-12 Schedule display
Requirement: For the selected queue and date, the desktop app shall show:
- a 48-cell timeline with hour labels 00–23
- the interval list ("HH:mm–HH:mm, Definite/Possible")
- FetchedAtUtc in Europe/Kyiv as `dd.MM.yyyy HH:mm`
- SiteUpdatedAt

By default the latest version is shown.

Layout (2026-12-11): the window uses its space for the schedule rather than empty lists.
- The timeline is the main element: cells at least 48 px high, with hour labels above them.
- The intervals, and in diff mode the changed ranges, are shown as compact tags under the timeline that wrap to new lines. No list stretches to the window height.
- Fetched and site-updated times are one small line under the tags.
- The queue and date selectors, Refresh and the account buttons sit in one header bar. History is a side panel, and Ask fills the space under the schedule.

Acceptance criteria:
- Given the latest version has 08:00–11:30 Definite, When the date is selected, Then cells 16–22 have the Definite look and the list shows "08:00–11:30 Definite".
- Given a Possible interval, When it is displayed, Then its look differs from both Definite and On.
- Given SiteUpdatedAt is null, When displayed, Then "—" is shown.
- Given FetchedAtUtc 2026-12-03T10:15Z, When displayed, Then "03.12.2026 12:15" is shown.
- Given 2027-03-28 (a 23-hour day), When displayed, Then 48 cells and labels 00–23 are shown.
Related interactions: #9, #12, #13, #31

### FR-13 Snapshot history list
Requirement: When signed in and connected, the desktop app shall list every version of the selected queue and date, from any account, in `Version` order. Each entry shows its FetchedAtUtc in Europe/Kyiv. The list also has a "Whole day" entry (FR-15). In limited mode the list is empty and shows "History unavailable – sign in and connect to the server".
Acceptance criteria:
- Given three versions saved by two accounts, When the date is selected, Then three entries are shown in Version order, plus "Whole day".
- Given one version, When the date is selected, Then one entry is shown, plus "Whole day".
- Given the user selects an entry, When it is selected, Then that version is shown with the FR-14 diff.
- Given limited mode, When the history area is shown, Then it shows the unavailable text, and no cell is red, green or orange.
Related interactions: #13

### FR-14 Diff against the previous version
Requirement: The diff in `Svitlo_Core` shall compare the selected version's 48 cells with those of the version with the next-lower `Version`. Both versions come from the API, so only database data is used. Each cell gets one state:

| State | Condition | Look |
|---|---|---|
| Added | Outage in the selected version, On in the previous one | Red |
| Removed | On in the selected version, outage in the previous one | Green |
| Kind changed | Outage in both, with a different kind | The selected kind's look plus an orange border |
| Unchanged | Same state in both | Neutral On, Definite or Possible look |

While a diff is shown, a legend lists Added, Removed, Kind changed, Definite, Possible and On. For Version 1, no cell is red, green or orange, and the note "First recorded version" is shown.
Acceptance criteria:
- Given previous 10:00–12:00 Definite and selected 10:00–14:00 Definite, When the diff is shown, Then cells 24–27 are red and cells 20–23 are neutral Definite.
- Given previous 10:00–12:00 Definite and selected with no outage, When the diff is shown, Then cells 20–23 are green.
- Given previous On and selected Possible at 12:00–13:00, When the diff is shown, Then cells 24–25 are red.
- Given previous Possible and selected On at 12:00–13:00, When the diff is shown, Then cells 24–25 are green.
- Given previous Definite and selected Possible at 12:00–13:00, When the diff is shown, Then cells 24–25 have the Possible look with an orange border, are neither red nor green, and the list shows "Kind changed 12:00–13:00 Definite→Possible".
- Given Version 1 is selected, When it is shown, Then no cell is marked and "First recorded version" is shown.
- Given a diff is shown, When the interval area is read, Then it lists the "Added …", "Removed …" and "Kind changed …" ranges as text.
- Given unit tests, When the diff is called with two cell arrays, Then it returns the correct result without the API or UI. There are separate tests for each state.
Related interactions: #9, #13, #31

### FR-15 Whole-day diff
Requirement: When "Whole day" is selected, the desktop app shall compare Version 1 of the date with the latest version, using the FR-14 rules and legend.
Acceptance criteria:
- Given S1 10:00–12:00, S2 10:00–14:00 and S3 12:00–14:00, all Definite, When "Whole day" is selected, Then cells 20–23 are green (removed since S1) and cells 24–27 are red (added since S1), whatever S2 held. (Corrected on 2026-12-09: the earlier text said "no cell is red", which contradicted the rule.)
- Given an outage added in S2 and removed in S3, When "Whole day" is selected, Then those cells are unmarked.
- Given S1 12:00–13:00 Definite and S3 12:00–13:00 Possible, When "Whole day" is selected, Then cells 24–25 show the kind-changed marker.
- Given only one version, When "Whole day" is selected, Then no cell is marked and the note "Only one version recorded for this day" is shown.
Related interactions: #13

### FR-16 Status bar
Requirement: The desktop app shall show the state of the last operation and the time of the last successful refresh in Europe/Kyiv.

States:
- Connecting to server…
- Signing in…
- Refreshing…
- Saved N new version(s)
- No changes
- Live data shown – not saved (server unavailable)
- Live data shown – not saved (not signed in)
- Challenge – complete the check on the page
- Timed out after N s
- Error: &lt;message&gt;

N counts the versions saved across all queues.
Acceptance criteria:
- Given a submission saves 2 versions, When it finishes, Then "Saved 2 new version(s)" is shown.
- Given every result is Unchanged or Stale, When the submission finishes, Then "No changes" is shown.
- Given the user is not signed in, When a refresh succeeds, Then "Live data shown – not saved (not signed in)" is shown.
- Given any exception during fetch, parse or API call, When it is caught, Then a message that is not empty is shown, the UI stays usable, and the exception is logged.
Related interactions: #13

### FR-17 Server availability check and limited mode
Requirement: After the main window is shown, the desktop app shall call `GET /health` with a 5 s timeout. If the check succeeds, it signs in silently (FR-23). Limited mode applies in these cases:

| Case | Banner text | Banner button |
|---|---|---|
| (a) The API is unreachable, times out or returns 503 | "Server unavailable – the schedule is shown live, nothing is saved and history is not available." | Retry |
| (b) `Api:BaseUrl` is not configured (FR-1) | "Server not configured – …" | None |
| (c) The user is not signed in | "Not signed in – …" | Sign in |

The banner shows the reason (exception or 503 reason) as detail text.

In limited mode, Refresh fetches, parses and shows the live schedule. No API call is made except health checks, sign-in and registration. History and diffs are unavailable.

Reconnection:
- Retry runs the health check and silent sign-in again. On success the app leaves limited mode and loads the queue, dates and history.
- In case (a), each Refresh first runs the same retry automatically.
- If an API call fails during a session because of a connection error, a timeout or 503, the app switches to case (a). The fetched data stays on screen and is not buffered.
- Any other API error only shows "Error: …".
Acceptance criteria:
- Given the API is healthy and a valid token is cached, When the app starts, Then no banner is shown.
- Given the API is unreachable, When the app starts, Then the case (a) banner appears within 5 s of the start of the health check, and the window stays responsive.
- Given case (a), When the API comes back and the user clicks Retry, Then the banner disappears and history loads.
- Given case (a), When the API is back and the user clicks Refresh, Then the retry succeeds first and the fetched data is submitted (FR-9).
- Given a signed-in session, When a submission fails with a connection error, Then the case (a) banner appears, the fetched schedule stays displayed, and nothing is queued for later.
- Given a submission returns 400, When it fails, Then the status shows "Error: …" and the app does not enter limited mode.
- Given `/health` returns 503 "Database schema mismatch", When the app starts, Then the case (a) banner shows that reason.
- Given limited mode, When a refresh succeeds, Then the timeline shows the fetched data for the default date (FR-11).
Related interactions: #10, #12, #13

### FR-18 (removed in v3)
The Windows SID-based GUID is replaced by account GUIDs (FR-22, FR-23). The ID is not reused.

### FR-19 Retention pruning by the API
Requirement: A background hosted service in `Svitlo_Api` shall delete versions and their intervals where ScheduleDate < today in Europe/Kyiv − N.
- N comes from `Retention:Days` in the API's appsettings, default 7.
- The service runs once at API startup and then every 24 h.
- It shall not touch `Users`, `UserSetting` or token rows, except that expired refresh tokens may be removed (Q26).
- A missing key means N=7. A value that is not an integer ≥ 1 means no pruning and a logged warning.
- A pruning failure is logged and does not stop the API.
- Desktop apps never prune.
Acceptance criteria:
- Given N=7 and today 2026-12-03, When pruning runs, Then dates up to 2026-11-25 are deleted and 2026-11-26 and later are kept.
- Given a version is deleted, When pruning ends, Then none of its intervals remain.
- Given `Retention:Days` is missing, When pruning runs, Then N=7 is used.
- Given `Retention:Days` = 0, -3 or "abc", When the service runs, Then nothing is deleted and one warning is logged.
- Given the delete fails, When pruning runs, Then an error is logged and the API keeps serving requests.
- Given two API instances prune at the same moment, When both finish, Then neither logs an error, and the data is the same as after one prune.
Related interactions: #31

### FR-20 Safe concurrent saving
Requirement: When several submissions for the same (Queue, ScheduleDate) are processed at the same time, the API shall keep the FR-9 rule: two consecutive versions never have the same ContentHash.
- A unique constraint on (Queue, ScheduleDate, Version) detects conflicts.
- On a conflict, the API re-reads the latest version and repeats the FR-9 decision, at most 3 times. If the conflict persists, it returns an error for that day.
Acceptance criteria:
- Given two parallel submissions with identical new content, When both finish, Then exactly one new version exists, and the other result is Unchanged.
- Given two parallel submissions with different content, When both finish, Then they have Versions n+1 and n+2, and no two consecutive versions share a hash.
- Given an integration test in `Svitlo_Api.Tests` against LocalDB, When parallel submissions run, Then the two criteria above hold.
Related interactions: #18

### FR-21 API project, shared libraries and contract
Requirement: The solution shall contain:
- `Svitlo_Api` (ASP.NET Core Web API, .NET 10)
- `Svitlo_Contracts` (`net10.0`): request and response DTOs only, with no EF Core or WPF references
- `Svitlo_Core` (`net10.0`): parser, merge, hash and diff, with no EF Core, HTTP or WPF references

The API shall offer these capabilities:
- health (anonymous)
- register (anonymous)
- sign in (anonymous)
- refresh token (anonymous)
- sign out (Q26)
- submit schedule (FR-9)
- list dates for a queue
- list versions for a queue and date
- get one version with its intervals
- get and put the account's queue setting

Every non-anonymous endpoint requires a valid access token and returns 401 without one. The API accepts requests only over HTTPS. Routes are prefixed `/api/v1`, except `/health`.
Acceptance criteria:
- Given the solution, When `dotnet build Svitlo_Desktop.slnx` runs, Then all five new projects build.
- Given `Svitlo_Desktop`, When its transitive package list is inspected, Then it contains no `Microsoft.EntityFrameworkCore*`, `Microsoft.Data.SqlClient` or `System.Data.SqlClient`.
- Given a request with an expired or tampered access token to a data endpoint, When it arrives, Then 401 is returned.
- Given a plain-HTTP request, When it arrives, Then no data or token is returned over HTTP.
Related interactions: #1, #2, #5, #18, #27, #36

### FR-22 Self-registration
Requirement: The desktop app shall offer a Register screen with Login, Password and Confirm password fields. The API shall:
- reject a login that already exists (uniqueness rules: Q27)
- reject a password shorter than the minimum length (Q27)
- hash the password with `PasswordHasher` and store Id, Login, PasswordHash and CreatedAtUtc in `Users`, where Id is a random GUID
- return tokens on success, so the user is signed in

A later password change (Q28) shall keep Id.
Acceptance criteria:
- Given a new login and a valid password, When the user registers, Then one `Users` row exists with a random GUID and a PBKDF2 hash, the plain password is stored nowhere, and the app is signed in.
- Given an existing login, When someone registers with it, Then the API returns 409 and the app shows "Login is already taken".
- Given a password shorter than the minimum, When the user registers, Then the API returns 400, and the app shows the minimum length.
- Given Password and Confirm password differ, When the user submits, Then no request is sent and a validation message is shown.
- Given two registrations with the same new login at the same moment, When both finish, Then exactly one account exists.
Related interactions: #36

### FR-23 Sign-in, silent sign-in and token cache
Requirement:
- **Sign-in screen.** The desktop app shall offer Login and Password fields, a Sign in button, a Register button and "Continue without signing in". The sign-in screen is shown at startup when the API is healthy and no valid refresh token is cached.
- **Sign-in.** The password is sent once to the sign-in endpoint. The API verifies it with `PasswordHasher` and returns an access token and a refresh token.
- **Token cache.** The app keeps the access token in memory only. It stores only the refresh token, encrypted with DPAPI (`DataProtectionScope.CurrentUser`), in a file under `%LocalAppData%\Svitlo_Desktop`.
- **Silent sign-in.** At startup the app uses the cached refresh token to get new tokens.
- **Expired access token.** When an access token expires, the app refreshes it once and retries the request.
- **Rejected refresh token.** If the refresh token is rejected (401), the app deletes the file and switches to limited mode case (c) with the detail "Session expired – sign in again".
Acceptance criteria:
- Given correct credentials, When the user signs in, Then the queue and history load, and the only new file is the encrypted refresh-token file.
- Given wrong credentials, When the user signs in, Then the app shows "Login or password is incorrect" whether or not the login exists.
- Given a valid cached refresh token, When the app starts with the API healthy, Then no sign-in screen is shown.
- Given the token file is copied to another Windows account, When that account starts the app, Then decryption fails, the file is deleted, and the sign-in screen is shown.
- Given the API is unreachable at startup and a token is cached, When the app starts, Then the token file is kept, and the case (a) banner is shown.
- Given "Continue without signing in", When the user chooses it, Then case (c) limited mode starts, and no token file is written.
- Given a sign-in attempt ends, When it ends (success or failure), Then the password field is cleared and the password is not in any log or file.
Related interactions: #5, #30, #36

### FR-24 Sign-out
Requirement: The desktop app should offer Sign out. It shall delete the token file, clear the in-memory tokens and switch to limited mode case (c). Revoking the token on the server follows Q26.
Acceptance criteria:
- Given a signed-in user, When the user clicks Sign out, Then the token file no longer exists and the "Not signed in" banner is shown.
- Given the user signed out, When the app is restarted, Then the sign-in screen is shown.
Related interactions: #12

### FR-25 Desktop API client
Requirement: All desktop-to-API calls shall go through one interface, implemented with a typed `HttpClient` registered through `IHttpClientFactory`.
- The base address is `Api:BaseUrl`, which must be an `https` URL.
- Data calls time out after `Api:RequestTimeoutSeconds`, default 15. An invalid value means the default plus a logged warning.
- The health check uses 5 s (FR-17).
- TLS certificate validation shall never be disabled or overridden.
Acceptance criteria:
- Given a fake message handler in unit tests, When the client is exercised, Then no network or WebView2 is used.
- Given the API presents an untrusted certificate, When the health check runs, Then it fails and case (a) applies.
- Given Development and the API uses the ASP.NET Core development certificate trusted on the PC, When the app connects, Then calls succeed.
Related interactions: #5, #6, #30, #36

### FR-26 Local queue cache
Requirement: Whenever the user selects a queue, the desktop app shall write it to `%LocalAppData%\Svitlo_Desktop\settings.json`. The cache is read only in limited mode. After a successful sign-in:
- If the server has a value, the server value replaces the selection and the cache.
- If the server has no value, the current selection, if any, is saved to the server.
Acceptance criteria:
- Given the cache holds 4.1 and the API is unreachable, When the app starts, Then 4.1 is selected and Refresh is enabled.
- Given the cache holds 4.1 and the server holds 2.2, When the user signs in, Then 2.2 is selected and the cache becomes 2.2.
- Given the server has no value and the user picked 4.1 in limited mode, When the app reconnects, Then 4.1 is saved to the server.
- Given `settings.json` is unreadable or corrupt, When it is read, Then it is treated as empty and a warning is logged.
Related interactions: #12

### FR-27 Change password
Requirement: A signed-in user shall be able to change their password from a Change password screen. The screen asks for the current password, the new password and a confirmation. The API verifies the current password and applies the Q27 password rules. On success it stores the new hash, keeps the account GUID, and revokes every refresh token except the one used by the current session.
Acceptance criteria:
- Given a correct current password and a valid new password, When the user submits, Then the password changes and the account Id is unchanged.
- Given another PC is signed in to the same account, When the password is changed, Then that PC's next token refresh fails, and it shows "Session expired – sign in again".
- Given a wrong current password, When the user submits, Then the API returns 400 and nothing changes.
Related interactions: #36

### FR-28 Administrator password reset
Requirement: The repository shall contain a documented administrator procedure that sets a new password for a given login. It is either a small command in `Svitlo_Api` (for example `Svitlo_Api reset-password <login>`, which prompts for the new password) or a documented script that uses the same `PasswordHasher`. The reset revokes all of that account's refresh tokens and keeps the GUID.
Acceptance criteria:
- Given an administrator runs the procedure for an existing login, When it finishes, Then the user can sign in with the new password, and all old sessions are signed out.
- Given the procedure runs, When it finishes, Then the new password does not appear in the console history, any log or any file.
Related interactions: #36

### FR-29 API design decisions (implementation of FR-2, FR-9, FR-10, FR-19–FR-24, FR-27, FR-28)
These choices fill gaps the requirements above leave open. Reviewers may object.

**Routes** (minimal APIs in `Svitlo_Api/Endpoints`; JSON; errors as RFC 7807 problem details):

| Method and route | Auth | Result |
|---|---|---|
| `GET /health` | anonymous | 200 `{status:"Healthy"}`, or 503 with the reason ("Database schema mismatch", "Database unavailable") |
| `POST /api/v1/auth/register` | anonymous, 5/hour per IP | 200 tokens; 400 rule broken; 409 login taken |
| `POST /api/v1/auth/sign-in` | anonymous, 10/min per IP | 200 tokens; 401 "Login or password is incorrect" (also for unknown or locked logins) |
| `POST /api/v1/auth/refresh` | anonymous (the refresh token is the credential) | 200 new tokens; 401 |
| `POST /api/v1/auth/sign-out` | anonymous (the refresh token is the credential) | 204, also when the token is unknown |
| `POST /api/v1/auth/change-password` | token, 10/min per account | 204; 400 wrong current password or rule broken |
| `POST /api/v1/schedules` | token, 6/min per account | 200 one result per (Queue, ScheduleDate); 413 over 1 MB |
| `GET /api/v1/queues/{queue}/dates` | token | dates newest first |
| `GET /api/v1/queues/{queue}/dates/{date}/versions` | token | version summaries in `Version` order |
| `GET /api/v1/queues/{queue}/dates/{date}/versions/{version}` | token | one version with its intervals; 404 |
| `GET` / `PUT /api/v1/settings/queue` | token | the account's queue (null when none); 400 for an unknown queue |

An unknown queue in a route gives 400. Rate limits are configurable under `RateLimits:*`.

**Submission results** are Saved, Unchanged, Stale, ParseError, or Failed (the FR-20 conflict persisted after 3 attempts).

**Stored intervals** use cells: `StartCell` (0–47), `EndCell` (1–48) and `Kind` (1 Definite, 2 Possible), as in the hash format (FR-9). This keeps 24:00 representable.

**Sessions.** Each sign-in or registration starts a session with a random `SessionId`. Every refresh token rotated from it keeps that id, and the access token carries it in the `sid` claim (`sub` is the account GUID). Change password (FR-27) revokes the refresh tokens of every other session. Sign-out revokes the presented token's session.

**Reuse detection (refines Q26).** Only a token that was already exchanged for a new one (`UsedAtUtc` set) counts as reused, and revokes every session of the account. A token revoked by sign-out or a password change is just refused with 401. Otherwise the other PC's next refresh after a password change would also sign out the session that changed it. A used token presented again within 60 s is also only refused: it is most likely the client retrying after a lost response (Q18), and punishing it would sign the user out everywhere. Marking the old token used and saving the new one happen in one transaction.

**Lockout counting (Q27).** Each password check first reserves an attempt with an atomic database update, and the password is checked only if the reservation succeeds. Parallel requests therefore get at most 5 password checks per lockout. The reservation that uses up the 5 attempts locks the account for 15 minutes; a correct password clears the count and the lock. Change password reserves an attempt in the same way, after checking the new password's rules, so a wrong current password counts towards the lockout. Change password has its own rate-limit bucket, 10 per minute per account, which uses the `RateLimits:SignInPerMinute` value.

**Access tokens after revocation.** Sign-out, a password change, an administrator reset and reuse detection revoke refresh tokens only. An access token already issued keeps working until it expires, at most 15 minutes (Q26).

**Site update time from clients (refines FR-9).** The stale check trusts the `update` time in the submitted data. A time more than 5 minutes ahead of the server's Kyiv time is ignored (stored as null, no stale check), so a forged future time cannot make every later real submission of the day stale. An account can still delay updates with a forged time up to the present until the site publishes a newer `update`. CreatedByUserId and the delete script in `docs/operations.md` are the remedy (Q25).

**Authorization fallback.** Every endpoint requires a valid access token unless it is explicitly marked anonymous (health, register, sign-in, refresh, sign-out).

**JWT signing key.** `Jwt:SigningKey`, base64, at least 32 bytes, from an environment variable or user secrets, never from a committed file. Without one, Development generates a random key per process and logs a warning (access tokens then stop working after a restart, and the client refreshes). Any other environment refuses to start. HS256 only; issuer, audience, lifetime and signature validated, 30 s clock skew.

**HTTPS.** Plain-HTTP requests are rejected with 400 instead of redirected, so a client that sends a password over HTTP is not silently redirected. Kestrel's request body limit is 1 MB.

**Schema check (FR-2).** Done on the first request to `/health` or `/api/*` and retried until it succeeds once, so an unreachable database at startup does not leave a wrong state.

**Administrator tasks (FR-28, Q25)** are documented in `docs/operations.md`: `Svitlo_Api reset-password <login>` (reads the new password twice without echo) and the SQL script that deletes one account's versions.

**Tests.** `Svitlo_Api.Tests` runs the API in `WebApplicationFactory` on an in-memory SQLite database created from the model, so it runs without SQL Server. The FR-20 concurrency tests and the migration test run on LocalDB and carry the trait `Category=LocalDb`.

### FR-30 Desktop design decisions (implementation of FR-1, FR-3–FR-6, FR-11–FR-17, FR-22–FR-27)
These record how the desktop requirements are built. They change no requirement.

**Configuration.**
- `appsettings.json` holds `Api:BaseUrl` (empty, so a fresh install shows "Server not configured"), `Api:RequestTimeoutSeconds`, `Fetch:*` and `Log:Sink`.
- `appsettings.Development.json` sets `Api:BaseUrl` to `https://localhost:7113/`, the API's Development address. Run with `DOTNET_ENVIRONMENT=Development`.
- An administrator sets the production URL in `appsettings.json` next to the executable, or with the `Api__BaseUrl` environment variable.

**Files under `%LocalAppData%\Svitlo_Desktop`:** `settings.json` (FR-26), `session.dat` (the DPAPI-encrypted refresh token, FR-23), `WebView2\` (FR-5) and `logs\` (NFR-4).

**Services** (all behind interfaces, NFR-5):
- `ISvitloApiClient` is the one interface for every API call (FR-25). Its implementation, `SvitloApiClient`, also holds the session:
  - the access token in memory, and the refresh token in `ITokenStore` (`DpapiTokenStore`)
  - on a 401 it renews the access token once and repeats the request (FR-23)
  - requests rejected at the same time share one renewal, because the API refuses a refresh token that was already used
- `SvitloApiClient` is a singleton, because it holds the session. It takes a new `HttpClient` from `IHttpClientFactory` (the named client `SvitloApi`) for each call. Each call has its own timeout: 5 s for `/health`, `Api:RequestTimeoutSeconds` for the rest.
- API failures are reported as `ApiUnavailableException` (no connection, timeout, 503, untrusted certificate), `SessionExpiredException` (not signed in, or the refresh token was rejected) and `ApiRequestException` (any other error status, with the problem-details text). Only the first switches to limited mode case (a) (FR-17).
- `IScheduleSource` is implemented by `ScheduleFetcher`, which drives an `IBrowserPage`. `WebView2BrowserPage` wraps the control that `MainWindow` hosts. The fetcher's polling, timeouts and challenge detection are therefore tested without WebView2.

**Fetching (FR-5, FR-6).**
- The fetcher navigates, then reads `DisconSchedule.fact` every 2 s until the page-load timeout.
- A challenge is assumed when navigation has completed successfully and the next read still finds no schedule object. The fetcher then asks to show the panel and switches to the challenge timeout, counted from that moment.
- A failed navigation before a challenge is shown ends the refresh with the error, except `OperationCanceled` and `ConnectionAborted`, which come from the app's own replaced navigation (PT-2).

**Screens.** Sign in, Register and Change password are overlays inside the main window, not separate windows. The password boxes are read and cleared by code-behind, because `PasswordBox.Password` cannot be bound. This is a view concern.

**What a refresh does when signed in.** Fetch, parse, submit all parsed days (Q22), then reload the dates and the history of the selected queue, and show its latest version. The status bar counts saved versions across all queues (FR-16).

**Whole day (FR-15).** Version 1 is compared with the latest version using the FR-14 rules, so time that is an outage in the latest version and On in Version 1 is marked Added. The first FR-15 example contradicted this rule; the user chose to keep the rule and the example was corrected (2026-12-09).

**Logging (NFR-4).** Serilog with a rolling file (`logs\svitlo-.log`, 10 MB, 5 files). With `Log:Sink` = `EventLog`, the `Microsoft.Extensions.Logging.EventLog` provider writes to the source "Svitlo_Desktop" when it exists. Otherwise the app logs to the file and writes a warning there.

### FR-31 Ask about the schedule (Claude)
Requirement: A signed-in user can type a question about the stored schedule in plain language, for example "коли завтра ввечері не буде світла?" or "did tonight's outages change since this morning?". The answer streams into the window as Claude writes it.
- **Where it runs.** Only the API talks to Claude. The desktop calls the API endpoint `POST /api/v1/ask` with its access token. The Anthropic API key exists only on the API server (FR-32), never in the desktop app, its configuration or its responses.
- **Two steps on the API.**
  1. **Understand (structured output).** The API sends the question to Claude with a JSON schema and gets back a query: queue, dates, a time window, the outage kind, the topic (outages, power, changes) and the answer language. The API checks every field before it uses any of them.
  2. **Answer (streaming).** The API reads the matching versions from the database (FR-13, FR-14) and sends them, with the question, to Claude in a streaming request. Claude's text is passed to the desktop as it arrives.
- **Answer language.** The answer is in the language of the question: Ukrainian or English (Q30). A question in another language is answered in Ukrainian.
- **Facts only from the data.** Claude is told to answer only from the schedule data the API sends, to give times as Kyiv wall-clock times, and to say so when the data has nothing for the asked dates. A question that is not about the schedule gets a short reply saying what Ask can answer.
- **Desktop panel.** An "Ask" panel below the schedule, shown only when signed in and the API is reachable:
  - a question box (up to 500 characters), an Ask button (also Enter) and a Stop button
  - a line that shows how the question was understood, for example "Queue 3.1 · 12.12, 13.12 · 18:00–24:00 · outages", shown as soon as the API sends it
  - the answer text, which grows as it streams
  - A new question or Stop cancels the running answer. The API then cancels its request to Claude.
- **Limited mode.** The panel is hidden in limited mode (FR-17), because the answer is built from the shared history on the server. When the user is not signed in, a small card takes its place, explains that signing in keeps the history and enables Ask, and has a Sign in button. In the other limited modes (server not configured or unavailable) neither is shown.
Acceptance criteria:
- Given a signed-in user and stored versions for queue 3.1, When the user asks "when is there no power tomorrow evening?", Then the understood-as line shows queue 3.1, tomorrow's date in Kyiv and an evening window, and the answer lists tomorrow's evening outages of the latest version.
- Given a question in Ukrainian, When the answer streams, Then it is in Ukrainian. Given a question in English, Then it is in English.
- Given an answer is streaming, When the user clicks Stop, Then no more text is added, and the API cancels its Claude request.
- Given the question names a queue other than the selected one, When Claude returns a valid queue, Then that queue is used; When it returns an unknown queue, Then the selected queue is used.
- Given the asked dates have no stored versions, When the answer streams, Then it says there is no data for those dates and invents no times.
- Given the API has no Anthropic key, When the user asks, Then the panel shows "Ask is not available on this server" and the rest of the app works as before.
- Given an empty question or one over 500 characters, When the user asks, Then no request is sent and a validation message is shown; the API also rejects it with 400.
- Given more than `RateLimits:AskPerMinute` questions from one account in a minute, When the next one is sent, Then the API returns 429 and the panel shows the server's reason, "Too many requests. Try again later."
- Given an account that has asked `RateLimits:AskPerAccountPerDay` questions today (default 50), When it asks again, Then the API returns 429 "You have asked as many questions as allowed today. Try again tomorrow." without calling Claude. Other accounts are not affected.
- Given `RateLimits:AskServerPerMinute` questions (default 20) from all accounts together in one minute, When any account asks again, Then the API returns 429 "Ask is busy right now. Try again in a minute." without calling Claude.
- Given `RateLimits:AskServerPerDay` questions (default 500) from all accounts together on one Kyiv day, When any account asks again, Then the API returns 429 "Ask has answered as many questions as allowed today. Try again tomorrow." without calling Claude. This is the hard daily cap on Anthropic spending, which more accounts cannot get around.
- These caps limit Anthropic spending. The daily count starts again at midnight Kyiv time; a refused question counts against neither cap. A question that is accepted counts even if Claude then fails, declines or does not understand it, because the Claude call may already have been paid for. The counts are in memory and start again when the API restarts.
- Given Claude fails or declines mid-answer, When that happens, Then the text so far stays, and an error line is added below it.
- Given limited mode, When the main window shows, Then the Ask panel is hidden.
Related interactions: FR-13, FR-14, FR-17, FR-23, FR-25, NFR-4, NFR-8

### FR-32 Ask design decisions (implementation of FR-31)
These choices fill gaps FR-31 leaves open. Reviewers may object.

**Route.** `POST /api/v1/ask`, token required, `RateLimits:AskPerMinute` per account (default 5), plus the daily and server-wide caps above (`AskQuota`). Body `AskRequest { Question, Queue }`, where Queue is the desktop's selected queue.
- Before streaming: 400 for an empty or too long question or an unknown queue; 503 "Ask is not available on this server" without a key; 502 when step 1 fails: "Claude did not understand the question." when its query is not usable, "Claude declined to answer." on a refusal, and "Claude is not available right now. Try again later." for any other failure; 429 with the title of the limit that was hit.
- Then `200 text/event-stream` (ASP.NET Core server-sent events). Event types, each with a JSON payload from `Svitlo_Contracts.Ask`:
  - `query`: the checked query (`AskQueryDto`), sent once, first
  - `delta`: `{ text }`, a piece of the answer
  - `error`: `{ message }`, a short text for the user, after which the stream ends
  - `done`: `{}`, the normal end
- Step 1 runs before the response starts, so its failures are ordinary problem details.

**Claude requests** (official `Anthropic` NuGet package, `Svitlo_Api` only):
- Model from `Anthropic:Model`, default `claude-opus-5-5`, adaptive thinking.
- Step 1: a non-streaming request with structured output (`output_config.format` with a JSON schema), effort `low`, `max_tokens` 2000. The system prompt gives today's date and weekday in Kyiv, the selected queue, the valid queues and the dates that have data.
- Step 2: a streaming request, effort `medium`, `max_tokens` 4000. The data is sent as plain text lines such as `2026-12-12 v3 (recorded 14:05): 08:00–11:30 Definite; 18:00–19:00 Possible`. Only `text` deltas are forwarded.
- Both requests turn on the server-side refusal fallback (beta `server-side-fallback-2026-07-01`, `fallbacks: "default"`). A refusal that still stands ends the stream with an `error` event, "Claude declined to answer".
- The SDK's own retries (2) are used. No extra retry loop.

**Query checks (step 1 output).**
- `queue`: kept when `QueuesHelper.IsValid`, otherwise the request's queue.
- `dates`: at most 7, each a valid `yyyy-MM-dd`; duplicates dropped. No dates means today in Kyiv.
- `fromTime` / `toTime`: `HH:mm` from 00:00 to 24:00. The start is rounded down and the end up to the half hour, so the asked time stays inside the window. A missing, malformed or reversed window means the whole day.
- `kind`: `any`, `definite` or `possible`; `topic`: `outages`, `power` or `changes`; `language`: `uk` or `en`. Unknown values become `any`, `outages` and `uk`.

**Data sent to Claude (step 2).** For each date: the latest version's intervals. For the `changes` topic, every version of the date, at most the last 20. Data comes from `ScheduleQueryService`. Nothing about accounts is sent.

**API key.** `Anthropic:ApiKey`, read from user secrets in Development or the `Anthropic__ApiKey` environment variable in production, never from a committed file. Without a key the API starts normally, logs one warning, and answers `/api/v1/ask` with 503.

**Privacy.** The question text and the schedule data for the asked dates are sent to Anthropic. The login, the account GUID and tokens are not. The API logs, per question, the account GUID, the question length, the checked query, token usage and duration, never the question text or the key.

**Desktop.**
- `ISvitloApiClient.AskAsync(question, queue, cancellationToken)` returns `IAsyncEnumerable<AskStreamEvent>` (`AskUnderstood`, `AskText`, `AskFailed`). It uses the same 401 renewal as other calls, and its own timeout `Api:AskTimeoutSeconds` (default 120) for the whole answer.
- A 503 with the "not available" title becomes `AskUnavailableException`, so the panel can show the message and stay out of limited mode. Other failures follow FR-30.
- Once the stream has started, a timeout, a broken connection, a stream that ends without `done` or an unreadable event ends the answer with `AskFailed`; the text so far stays. A cancellation by the user ends it silently.
- `AskViewModel` owns the panel; `MainViewModel` exposes it and shows it in online mode only.

**Tests.** Claude sits behind `IAskModel` (`Services/Interfaces`), implemented by `ClaudeAskModel`. API tests replace it with `FakeAskModel` and check the route, the checks, the event order, cancellation and the 503 without a key. `ClaudeAskModel` is tested against canned Anthropic responses (`CannedAnthropicHandler`, through an internal constructor that takes the `HttpClient`), which checks the request it sends: structured output, effort, adaptive thinking, the fallback and streaming. Desktop tests check the SSE parsing, the client errors and the view model with `FakeHttpHandler` and `FakeApiClient`. Nothing in the tests calls Anthropic.

## 5. Non-functional requirements

- **NFR-1 UI responsiveness.** Fetching, parsing, API calls, sign-in and the health check shall run asynchronously. The UI thread shall not be blocked for more than 100 ms by any of them. Test: during a refresh and during the startup check, the window can be moved and the lists scrolled.
- **NFR-2 Startup time.**
  - The main window shall appear within 2 s of launch.
  - With a healthy API, a cached token and up to 10,000 versions, data should be shown within 5 s.
  - With an unreachable API, the banner shall appear within 5 s of the start of the health check.
- **NFR-3 API performance.** With 10,000 versions, the API should process each of these within 500 ms, measured server-side:
  - list dates
  - list versions
  - get one version
  - one submission of 12 queues × 2 dates

  The schema shall have a unique index on (Queue, ScheduleDate, Version).
- **NFR-4 Logging.**
  - **Desktop** (`ILogger`):
    - start and end of every refresh, with queue and duration
    - counts of saved, unchanged, stale and failed days
    - entering and leaving limited mode, with the case
    - sign-in success or failure, without the login text
    - challenge detection
    - every exception, with its stack trace
  - **Desktop sink** (`Log:Sink`):
    - `File` is the default and is used for any unknown value. It is a rolling file in `%LocalAppData%\Svitlo_Desktop\logs`, 10 MB per file, 5 files kept (for example Serilog.Sinks.File).
    - `EventLog` uses the source "Svitlo_Desktop", which an administrator registers once with a documented PowerShell command. If the source is missing, the app logs to the file and writes a warning there.
  - **API:** standard ASP.NET Core logging. It logs:
    - submissions with account GUID and counts
    - concurrency conflicts
    - pruning results
    - the schema check result
    - failed sign-ins with the account GUID when known, never the attempted password
  - **Both:** logs shall never contain passwords, password hashes, access or refresh tokens, `Authorization` headers, cookies or page HTML.
- **NFR-5 Testability.**
  - The fetcher, API client, token store, health check, clock and local settings store each sit behind an interface. `Svitlo_Core` is pure.
  - `Svitlo_Desktop.Tests` covers `Svitlo_Core` and the desktop services, without WebView2, a network or windows.
  - `Svitlo_Api.Tests` covers storage, duplicate skipping, authentication and authorization through `WebApplicationFactory`.
  - The FR-20 tests use LocalDB and carry a separate xUnit trait so they can be excluded where LocalDB is not available.
- **NFR-6 Test descriptions.** Every test has a `DisplayName` that reads as a sentence and does not repeat the method name.
- **NFR-7 Code conventions.** All C# follows `.claude/skills/dotnet-code-conventions/SKILL.md`. Desktop code-behind holds only view concerns.
- **NFR-8 Security.**
  - **Desktop:**
    - no database access, no database packages and no connection string
    - HTTPS only, and certificate validation is never disabled
  - **Committed configuration:** no SQL credentials and no JWT signing key. Where these secrets live follows Q24 and Q26.
  - **Passwords:**
    - hashed only with `PasswordHasher` (PBKDF2)
    - never logged, never stored on the client and never returned by the API
  - **Tokens:** created with a cryptographic random generator. The refresh token is stored on the client only in DPAPI-encrypted form.
  - **Account identity:** the account is taken from the access token, never from the request body. This applies to settings and to CreatedByUserId.
  - **API database account:**
    - SELECT, INSERT, UPDATE and DELETE on the application tables
    - no DDL outside Development
  - **Brute-force protection and trust in submitted data:** Q27 and Q25.
  - **DTEK site:** the desktop app makes no requests to it except user-triggered page loads, and never bypasses bot protection.
  - **Anthropic API key (FR-31):** kept only on the API server, in user secrets or an environment variable. It is never committed, logged, or sent to the desktop app. The desktop app never calls Anthropic.
- **NFR-9 Time handling.**
  - FetchedAtUtc and RecordedAtUtc are stored in UTC.
  - ScheduleDate and interval times are wall-clock times in Europe/Kyiv.
  - Times are displayed in Europe/Kyiv whatever the PC's time zone. Test: with the PC set to UTC, a 10:15Z fetch in December shows 12:15.
  - Version order never depends on client clocks.
- **NFR-10 Accessibility.** Added, Removed and Kind changed cells also have a tooltip, the FR-14 text list and the legend as cues that do not depend on colour.
- **NFR-11 Compatibility.**
  - Schema changes after the first release ship only as EF Core migrations that keep existing rows.
  - Changes to the `/api/v1` contract should be additive only, so that older desktop versions keep working. A breaking change needs a new route prefix.

## 6. Assumptions

- **A1 Page data shape (verified by PT-1).** `DisconSchedule.fact` holds:
  - `data[<dayTs>][GPVx.y]["1".."24"]`, where the day key is the Unix timestamp of Kyiv midnight
  - `update`, a Kyiv wall-clock timestamp in `dd.MM.yyyy HH:mm`
  - `today`, today's day key

  Evidence: the fixture `Svitlo_Desktop.Tests/Fixtures/schedule-fact.json`.
- **A2 Slot value meaning (partly verified by PT-1).**
  - `yes`, `no`, `first` and `second` are verified. All 288 hour transitions in the fixture are consistent with the FR-7 table.
  - `maybe`, `mfirst` and `msecond` are still assumed (Possible variants), because they did not occur in the sample.
- **A3 Hour key mapping (verified by PT-1, consistent).** `"1"` is wall-clock 00:00–01:00. Evidence: every day has keys "1"–"24", and the day key is midnight. DST days are handled as wall-clock with 48 cells (Q11).
- **A4 Greenfield code.** No domain, API, data or test code exists. Evidence: Section 2, and Svitlo_Desktop.csproj:3-9.
- **A5 Several concurrent writers.** Several desktop apps, under the same or different accounts, may submit at the same time. Evidence: shared versions (Q6), and every refresh submits all queues (Q22).
- **A6 LocalDB files stay out of git.** Evidence: .gitignore:292-293.
- **A7 The content hash covers only the intervals** (Start, End, Kind) of one queue and date. A change only to `update` creates no version. Evidence: the approved plan's rule "save only when content hash differs".
- **A8 Challenge timeout semantics.** The deadline resets to `Fetch:ChallengeTimeoutSeconds` from the moment the panel is shown. Evidence: the Q9 answer.
- **A9 Environment selection.** The desktop app reads `DOTNET_ENVIRONMENT` and the API reads `ASPNETCORE_ENVIRONMENT`. If unset, the environment is Production. Evidence: standard Microsoft.Extensions.Hosting and ASP.NET Core behaviour.
- **A10 Pruning runs in the API, not in a SQL Agent job.** Evidence: the Q17 answer allows either. SQL Server Express LocalDB has no SQL Server Agent, so a hosted service works the same way in Development and Production.
- **A11 Proposed defaults.** These are sizing choices, not user decisions. Reviewers may change them without other effects.
  - `Api:RequestTimeoutSeconds` = 15
  - the 24 h pruning interval
  - the submission body limit of 1 MB: the API rejects a larger body with 413. PT-1 measured about 6 KB for one day pretty-printed, so two days are about 12 KB. 1 MB leaves a large margin. It may be lowered to 64 KB.

## 7. Open questions for review

### 7.0 Decisions log
- **Q1 (data shape)** → Capture a real sample from DevTools as a test fixture before the parser is written. Added as PT-1. A1–A3 stay assumptions until then.
- **Q2 (WebView2 vs Incapsula)** → Prototype first. Added as PT-2.
- **Q3 (Possible in diff)** → On→Possible is red, Possible→On is green, and Definite↔Possible gets an orange "kind changed" border plus a legend entry. See FR-14, FR-15, NFR-10.
- **Q4 (first version)** → No markers, and the note "First recorded version" is shown. See FR-14.
- **Q5 (retention)** → Prune after N days, default 7, configurable. Where and when pruning runs was revised by Q17. See FR-19.
- **Q6 (database unavailable)** → Shared server database, Development LocalDB, limited mode with a warning, shared versions and per-user settings. Partly superseded: the SID-based GUID by Q14, and direct database access by Q15.
- **Q7 (empty day)** → An empty interval set is saved as valid content. See FR-9.
- **Q8 (defaults)** → No queue is pre-selected. The default date is today in Kyiv if it has data, otherwise the newest date. See FR-3, FR-4, FR-11.
- **Q9 (timeout)** → 30 s for a normal load and 180 s while a challenge is shown, both configurable. See FR-5, A8.
- **Q10 (logs)** → The Event Log or `%LocalAppData%\Svitlo_Desktop\logs`, chosen by configuration. Refined by Q20. See NFR-4.
- **Q11 (DST days)** → Wall-clock hour labels, always 48 cells. See FR-7, FR-12.
- **Q12 (tomorrow)** → Every day in the data is stored under its own date. See FR-7, FR-11.
- **Q13 (WebView placement)** → A collapsible panel, shown only for a check page. Changed 2026-12-11: the window has no control to show the page; it appears only while a check is shown (FR-6). User data folder `%LocalAppData%\Svitlo_Desktop\WebView2`. Persisted cookies are accepted. See FR-5, FR-6.
- **Q14 (user GUID)** → Superseded by accounts. The API creates a random GUID at registration and stores it with the login. A password change keeps it. The SID-based GUID (old FR-18) is removed. See FR-18, FR-22, FR-23.
- **Q15 (database authentication)** → Architecture change:
  - A separate ASP.NET Core Web API (`Svitlo_Api`, .NET 10) in the same solution is the only component with database access. EF Core and SQL Server live only there.
  - DTOs are in `Svitlo_Contracts`.
  - The desktop app has no EF Core or SQL. It uses a typed HTTPS `HttpClient` behind an interface.
  - Development uses LocalDB.
  - Login and password authentication. Only the refresh token is cached, encrypted with DPAPI, and the password is never stored on disk. Silent sign-in at startup. Self-registration. `PasswordHasher` (PBKDF2). Skipping sign-in means limited mode.
  - Production hosting and the API's own SQL authentication are open (Q24).
  - See FR-2, FR-9, FR-17, FR-21–FR-26.
- **Q16 (migrations)** → Production migrations are applied by a deployment step (an idempotent script or a migration bundle). The API in Development migrates automatically. The API checks the schema at startup and reports 503 on a mismatch. See FR-2.
- **Q17 (pruning)** → Done by an API hosted service (A10). 7 days by default, set in the API's appsettings. The cutoff is by ScheduleDate. An invalid value means no pruning plus a warning. See FR-19.
- **Q18 (reconnection)** → A Retry button in the banner, plus an automatic retry at the start of each Refresh. Losing the API mid-session switches to limited mode, and the fetched data stays on screen without being buffered. The startup check times out after 5 s. See FR-4, FR-17.
- **Q19 (queue in limited mode)** → Cached in `%LocalAppData%\Svitlo_Desktop\settings.json` and used only when not signed in or unreachable. The server is the source of truth. See FR-26.
- **Q20 (logging)** → A rolling file by default (10 MB × 5 files). The EventLog source "Svitlo_Desktop" is registered once by an administrator, with a fallback to the file. The API uses standard ASP.NET Core logging. See NFR-4.
- **Q21 (ordering)** → A server-assigned `RecordedAtUtc` and a per-(Queue, ScheduleDate) `Version` under a unique constraint. History uses `Version`. Stale `update` values are skipped if PT-1 shows they are comparable. See FR-9, FR-13, FR-14, FR-20.
- **Q22 (queues saved)** → Every refresh submits all queues. Only the selected queue is displayed. See FR-7, FR-9, FR-16.
- **Q23 (invalid configuration)** → Mixed:
  - missing API URL → limited mode, "Server not configured"
  - invalid timeout → default plus a warning
  - unknown log sink → File
  - invalid retention → no pruning plus a warning

  See FR-1, FR-5, FR-19, FR-25, NFR-4.
- **Q24 (hosting)** → A Windows server on the LAN runs the API under IIS or as a Windows Service, with a group managed service account. SQL access uses integrated security with `Encrypt=True`, so there is no SQL secret. The HTTPS certificate comes from the organization's CA. The API is reachable on the LAN/VPN only. The JWT signing key is kept outside git: machine-level environment variable or DPAPI-protected file on the server. See FR-2, FR-25, NFR-8.
- **Q25 (trust in submissions)** → Any signed-in account may submit, with these protections:
  - server-side parse and validation
  - a 1 MB body limit
  - a per-account rate limit of 6 submissions per minute (ASP.NET Core rate limiter, 429 when exceeded)
  - CreatedByUserId as the audit trail
  - a documented SQL script to delete one account's versions

  See FR-9, FR-21.
- **Q26 (tokens)** → Signed JWT access tokens, valid 15 minutes, with issuer, audience, lifetime and signature validated. Opaque 32-byte random refresh tokens, valid 30 days and rotated on every use. The server stores only their SHA-256 hash in `RefreshTokens` (UserId, TokenHash, ExpiresAtUtc, RevokedAtUtc). Reusing a revoked token revokes all of that account's tokens. Sign-out revokes the token on the server. A password change revokes the other sessions. Expired tokens are removed by the pruning service. See FR-19, FR-23, FR-24, FR-27.
- **Q27 (login and password policy)** → These rules apply:
  - Logins are 3–32 characters from `[A-Za-z0-9._-]` and unique regardless of letter case.
  - Passwords are 8–128 characters, with no composition rules.
  - After 5 failed sign-ins the account is locked for 15 minutes. A locked account gets the same generic error message as wrong credentials.
  - Sign-in is rate-limited to 10 requests per minute per IP address and registration to 5 per hour per IP address (429 when exceeded).

  See FR-22, FR-23.
- **Q28 (password change and recovery)** → There is an in-app Change password screen. It asks for the current and new password, keeps the GUID and revokes other sessions. An administrator resets a forgotten password with a documented command. Accounts are not deleted. If one ever is, its versions are kept with CreatedByUserId set to null. See FR-27, FR-28.

- **Q29 (Claude feature, 2026-12-11)** → "Ask" only: natural-language questions over the stored schedule, with structured output for the query and a streamed answer. A per-day "Explain this day" summary was offered and not chosen. See FR-31, FR-32.
- **Q30 (answer language, 2026-12-11)** → The user answered "Both". Read as: Ask answers in the language of the question, Ukrainian or English. See FR-31.

No open questions remain. Implementation may start with PT-1 and PT-2. FR-5 to FR-9 wait for their results.

