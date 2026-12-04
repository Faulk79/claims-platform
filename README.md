# Harbor Claims

A local-only prototype for motor and property claims across six fictionalized APAC market configurations. It uses synthetic demo records and does not use any insurer's branding or proprietary material.

## Run locally

Prerequisites:

- .NET 10 SDK
- Node.js 20.19+, 22.12+, or 24+
- npm

Start the API in one PowerShell window:

```powershell
cd ClaimsPlatform.Api
dotnet run --urls http://127.0.0.1:5055
```

Start the Angular portal in a second window:

```powershell
cd frontend
npm ci
npm start
```

Open `http://127.0.0.1:4200`. The API listens on loopback at `http://127.0.0.1:5055`; it is not configured for public hosting. Check `http://127.0.0.1:5055/api/health` to verify the API.

The API creates `ClaimsPlatform.Api/data/claims.json` on first run. It contains synthetic examples and is ignored by Git. Delete that specific file to reset the demo data; the seed claims will be recreated next time the API starts.

## Prototype capabilities

- Claimant: report a motor or property incident, look up a claim by reference, and reply to a request for information.
- Claims team: filter the claim queue, assign/reassign claims, request more information, approve or reject with a reason, and record settlement.
- Dashboard: open-claim counts, workload counts, and outstanding exposure grouped by market and local currency. Currency values are deliberately not summed across markets.
- API: REST endpoints plus a persisted, PII-minimized claim event history.

The claimant and staff views are role simulations in one shared Angular app, not authenticated roles. Supporting documents are recorded as filenames only; files are not uploaded or stored.

## Verification

```powershell
dotnet build ClaimsPlatform.Api\ClaimsPlatform.Api.csproj
cd frontend
npm ci
npm run build
```

With the API running, `node scripts/smoke-test.mjs` exercises the HTTP lifecycle and validation. It creates two synthetic test claims in the local JSON data file.

See [docs/architecture.md](docs/architecture.md) for boundaries, trade-offs, lifecycle, and a production path. See [AI-WORKING-JOURNAL.md](AI-WORKING-JOURNAL.md) for the decisions made while building this prototype.
