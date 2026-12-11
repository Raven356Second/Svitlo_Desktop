# Svitlo_Desktop

## Purpose
A WPF desktop app plus an ASP.NET Core Web API.
- The desktop app reads the electricity shutdown schedule that DTEK Kyiv Region publishes at https://www.dtek-krem.com.ua/ua/shutdowns.
- It shows the schedule for the power queue the user selected.
- Signed-in users send each fetched schedule to the API.
- The API stores every changed version in SQL Server. Versions are shared by all users.
- The desktop app shows how a day's shutdown intervals changed: added time in **red**, removed time in **green**, and a change between Definite and Possible outages in orange.
- Users who don't sign in, or can't reach the API, get limited mode: a live view with no saving or history.
- Signed-in users can ask questions about the stored schedule in plain language ("Ask"). The API asks Claude through the official Anthropic SDK and streams the answer to the desktop as server-sent events.

Full requirements, including the decisions log: [docs/requirements.md](docs/requirements.md).

## Solution layout
- `Svitlo_Desktop`: WPF, `net10.0-windows`. MVVM with CommunityToolkit.Mvvm, DI through Microsoft.Extensions.Hosting.
  - Fetches the page with WebView2.
  - Talks to the API only, through a typed `HttpClient` behind an interface.
  - Has **no EF Core, no SQL packages and no connection string**.
- `Svitlo_Api`: ASP.NET Core Web API, .NET 10.
  - The only project that uses EF Core and SQL Server: LocalDB in Development, a LAN SQL Server with integrated security in Production.
  - Handles accounts: `PasswordHasher` hashing, JWT access tokens, rotating refresh tokens.
  - The only project that calls Claude, with the `Anthropic` package. The Anthropic API key lives only here.
  - Prunes old data with a hosted service.
- `Svitlo_Core`, `net10.0`, pure logic: parser, interval merge, content hash, diff. Used by both apps. Exception types are in `Exceptions/`, helpers (`KyivTimeHelper`, `DayGridHelper`, `QueuesHelper`) in `Helpers/`.
- `Svitlo_Contracts`, `net10.0`: request and response DTOs only.
- `Svitlo_Desktop.Tests` and `Svitlo_Api.Tests`: xUnit test projects.

Folders inside `Svitlo_Desktop`:
- `Models/`
- `Services/`: fetcher, API client, token store, local settings store, settings and paths (`ApiSettings`, `FetchSettings`, `AppPaths` build their values from configuration)
  - `Services/Interfaces/`: `ISvitloApiClient`, `IScheduleSource`, `IBrowserPage`, `ITokenStore`, `ILocalSettingsStore`
- `Dto/`: records, data classes, options classes and result enums used by the services
- `Exceptions/`: exception types
- `Helpers/`: static helpers (`DisplayFormatHelper`, `SettingsReaderHelper`)
- `ViewModels/`
- `Views/`
- `Converters/`

Folders inside `Svitlo_Api`:
- `Data/`: `DbContext`, entities, `Migrations/`
- `Endpoints/`: minimal API route groups
- `Infrastructure/`: middleware, exception handling, rate-limit policies
- `Services/`
  - `Services/Interfaces/`: `ISchemaVerifier`, `IAskModel`
- `Exceptions/`: exception types (`AskModelException`)
- `Dto/`: records, data classes, options classes and result enums used by the services (EF entities stay in `Data/`)
- `Helpers/`: static helpers (`SafeTextHelper`, `AccountClaimsHelper`, `CredentialRulesHelper`, `RefreshTokenHelper`, `DatabaseSetupHelper`, `AskQueryHelper`, `AskDataHelper`)

## Commands
```powershell
dotnet tool restore
dotnet build Svitlo_Desktop.slnx
dotnet test Svitlo_Desktop.slnx
dotnet test Svitlo_Desktop.slnx --filter "Category!=LocalDb"
dotnet run --project Svitlo_Api
dotnet run --project Svitlo_Desktop
dotnet ef migrations add <Name> --project Svitlo_Api --output-dir Data/Migrations
dotnet ef database update --project Svitlo_Api
dotnet ef migrations script --idempotent --project Svitlo_Api
```
- `dotnet tool restore` installs the repository's `dotnet-ef` 10 from `dotnet-tools.json`. A global `dotnet-ef` of an older version does not work with EF Core 10.
- `dotnet ef` always targets the Development LocalDB. `dotnet ef database update` is for Development only.
- Production migrations are applied by the deployment step, using the idempotent script. See [docs/operations.md](docs/operations.md).
- The `Category=LocalDb` tests need SQL Server LocalDB. The filter above skips them.
- The API reads `Jwt:SigningKey` from user secrets or an environment variable. Without one, Development uses a random key per run.
- Ask needs `Anthropic:ApiKey` in the API, from user secrets (`dotnet user-secrets set "Anthropic:ApiKey" "<key>" --project Svitlo_Api`) or the `Anthropic__ApiKey` environment variable. Without it, Ask answers 503 and the rest works.
- The desktop app connects to the local API (`https://localhost:7113/`) only with `DOTNET_ENVIRONMENT=Development`. Without it, `Api:BaseUrl` is empty and the app runs in limited mode ("Server not configured").

## Rules
- Follow the `dotnet-code-conventions` skill for all C#: explicit types instead of `var` (except `new` expressions), braces on every `if`/`else`, one type per file, `DisplayName` on every test, and reuse of existing methods. Put shared logic in `Svitlo_Core`; never copy it between projects.
- File placement:
  - Exception types go in an `Exceptions/` folder of their project.
  - Interfaces go in an `Interfaces/` subfolder of the folder that holds their implementations, for example `Services/Interfaces/ISchemaVerifier.cs` (namespace `Svitlo_Api.Services.Interfaces`).
  - Records, data classes, options classes and result enums that services take or return go in a `Dto/` folder, never in `Services/`. `Services/` holds only classes with behaviour, and their interfaces in `Services/Interfaces/`.
  - These keep their own folders: EF entities in `Svitlo_Api/Data/`, display records for the view models in `Svitlo_Desktop/Models/`, domain types in `Svitlo_Core/Schedule/`, and the API DTOs in `Svitlo_Contracts`.
  - Static utility classes go in a `Helpers/` folder of their project, and their names end in `Helper` (`SafeTextHelper`, `KyivTimeHelper`). This does not cover endpoint maps, `RateLimitPolicies`, `AppHost`, `PasswordResetCommand`, `DayViewFactory`, the `Svitlo_Core/Schedule` algorithms (`ScheduleParser`, `ScheduleDiffer`, `IntervalMerger`, `ContentHasher`), or test fixtures and builders in the test projects (`CellsBuilder`, `ScheduleJson`, `ApiTestClient`, `FixtureJson`).
- Before any commit, push or merge, run the `independent-code-review` skill. It uses the project `code-reviewer` agent in `.claude/agents/`.
- Desktop code-behind holds only view concerns, such as hosting WebView2. Keep WebView2 behind `IScheduleSource`, so the parser, diff and API client can be tested without a browser.
- Schedule dates and interval times are wall-clock times in the Europe/Kyiv time zone. All timestamps are stored in UTC. Version order comes from the server's `Version` column, never from client clocks.
- Never try to bypass or spoof the site's bot protection. If a check page appears, show the page to the user and let them complete it.
- Never commit secrets: no SQL credentials, no JWT signing key and no Anthropic API key in any `appsettings*.json`.
- Only `Svitlo_Api` calls Anthropic. The desktop app never holds or receives the Anthropic API key. Tests never call Anthropic: use `FakeAskModel` or `CannedAnthropicHandler`.
- Never disable TLS certificate validation.
- Never log passwords, tokens or `Authorization` headers.
- The desktop app stores only the refresh token, encrypted with DPAPI.
- Take the account identity from the access token, never from the request body.
- Update `docs/requirements.md` before writing code for non-trivial features.
