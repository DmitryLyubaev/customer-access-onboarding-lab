# Customer Access Onboarding Lab

A simulated directory provisions an employee into a small operations portal. The employee signs in and opens the portal. When the directory deactivates the employee, reloading the same browser session redirects to sign-in. A second organisation keeps access throughout.

The lab uses ASP.NET Core 10, Razor Pages, and PostgreSQL. A Node.js fixture sends real HTTP requests to a small SCIM 2.0 Users endpoint. It uses synthetic accounts and records and runs locally without an Entra tenant.

## Run locally

Install the .NET 10 SDK, Node.js 24, and Docker with Compose v2 or later. Run from the checkout root.

```sh
docker compose up -d --wait
dotnet run --project app/AccessLab.csproj -- --urls http://127.0.0.1:5091
```

With Docker in WSL, run `wsl.exe docker compose up -d --wait` in PowerShell instead of the first command. The database listens on loopback port 15452. Open [the local portal](http://127.0.0.1:5091/).

- [Two-minute walkthrough](docs/walkthrough.md)
- [Customer admin guide](docs/customer-guide.md)
- [Test results](docs/test-results.md)

## Run the checks

With PostgreSQL running, use a second terminal. Both suites use fresh database schemas so they can run alongside the manual demo.

```sh
dotnet test --project tests/AccessLab.Tests.csproj --configuration Release
npm ci
npx playwright install chromium
npm run test:e2e
```

Use `npx playwright install --with-deps chromium` on Linux if browser dependencies are missing. Use `npm.cmd` and `npx.cmd` in PowerShell when execution policy restricts script shims. GitHub Actions runs both suites against the Compose database.

## How access changes

Each synthetic bearer token identifies a single organisation. SCIM reads and writes are scoped to that organisation. PostgreSQL enforces one row per organisation and case-normalised user name. A retry looks up the existing row and keeps its ID.

Fixture sign-in verifies a local demo credential and an active portal record before issuing a cookie. On every protected request the cookie handler checks the user ID and organisation against the current PostgreSQL row. It rejects and clears the cookie when that row is inactive. The protected page and sign-in route send `Cache-Control: no-store`.

Stop the app before running `docker compose down` to keep the demo data or `docker compose down --volumes` to discard it. Run the same Compose command through `wsl.exe` when using Docker in WSL.
