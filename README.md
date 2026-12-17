# SCADALattice

A modular SCADA platform for monitoring and controlling simulated physical processes.

Course: Information Security of Infrastructure Systems, Faculty of Technical Sciences, University of Novi Sad.

## ER Diagram
[Link to ER Diagram](https://excalidraw.com/#room=4ec1cef5097a63f34463,4MOcx-Uqw4HcIHEm3dWiVA)

## Design
[Link to Figma design](https://www.figma.com/make/iQLFAmSLAgQ3RLFxawVvm7/Modern-React-Frontend?t=YYAqHIKh07wwEunB-1)

## Scope

- Create SCADA projects with tags, HMI screens, alarms, and access permissions.
- Build HMI screens and bind visual elements to process signals.
- Connect independent process models through a Simulator SDK.
- Record telemetry, trends, commands, alarms, and security events.

## Architecture

The specification requires Clean Architecture and SOLID principles. Process models integrate through a stable SDK; adding a simulator must not require changes to the SCADA core, tag service, or HMI logic.

## Specification

[Technical specification (PDF, Serbian)](docs/SCADALattice_Tehnicka_specifikacija.pdf)

The PDF defines the requirements, acceptance tests, and reference scenario.

## Repository layout

```
backend/        ASP.NET Core Web API (.NET 8), Clean Architecture
  ScadaLattice.sln
  ScadaLattice.Domain/          entities, value objects, invariants, ports (no references)
  ScadaLattice.Application/     use cases and ports
  ScadaLattice.Infrastructure/  database access, local services
  ScadaLattice.Adapters/        REST API, DTOs
frontend/       Vite + React + TypeScript (src/editor, runtime, trends, alarms)
simulators/     process models that use the SDK (tank_example)
contracts/      manifest, telemetry and API schemas
tests/          domain, contract, integration and scenario tests
docs/           technical specification
```

## Development setup

Prerequisites: Git, .NET SDK 8 or newer, Node 20.19+ or 22.12+, Docker Desktop, Visual Studio 2022 17.8+ (backend), VS Code (everything else).

### 1. Local configuration

From the repository root:

```bash
cp .env.example .env
```

Set `POSTGRES_PASSWORD` in `.env` to a local password. `.env` is git-ignored.

### 2. Database

Start Docker Desktop, then from the repository root:

```bash
docker compose up -d
docker compose ps
```
Docker starts an empty database. It does not create the project tables. After `postgres` is healthy, from `backend/`:

```bash
dotnet tool restore
dotnet dotnet-ef database update --project ScadaLattice.Infrastructure
```

The `postgres` service should become `healthy`. PostgreSQL listens on `localhost:5432`. The values in `.env` are applied only on the first start. To reset the database (deletes all data):

```bash
docker compose down -v
```

### 3. Backend

Open `backend/ScadaLattice.sln` in Visual Studio, set `ScadaLattice.Adapters` as the startup project and run it with the `https` profile. Swagger opens at `https://localhost:<port>/swagger`.

### 4. Frontend

To set up and run the frontend for the first time, use the following commands:

```bash
cd frontend
npm ci
npm run dev
```

Open `http://localhost:5173/`.

### SC-01 Projects

From the repository root, run `npm --prefix frontend ci` and `npm --prefix frontend run dev`. Open `http://localhost:5173/projects`. The default development server uses in-memory demo projects. Set `SC01_API_TARGET` to the backend origin before starting Vite to use the real API. The normal API expects an authenticated identity from SC-12.

Use **New project** to create a project. Select its name for its ID and version history. **Copy** creates a separate project. **Export** offers an HTML report for reading and a JSON file for importing. To try **Import**, select [Postrojenje A](examples/sc01/postrojenje-a.json). A successful import creates a new ID at version 1 with an `IMPORTED` history entry. Enter a different name when importing a project whose name you already own.

#### Browser acceptance tests

Run from the repository root:

```sh
npm --prefix frontend ci
cd tests/e2e/sc01
npm ci
npx playwright install chromium
npm test
```

Playwright starts Vite on loopback port 5179 and a dedicated ASP.NET Core host on 5271. The host loads the project's controllers, application handlers and repositories and supplies a test identity for the run. The four tests cover creation, copying, JSON export and reimport, and rejection of an unsupported version. Development authorization and audit adapters are used while SC-12 and SC-09 are pending.

The default test storage is in memory. To exercise persistence, set `SC01_E2E_DATABASE` to an Npgsql connection string for a dedicated local test database before running the suite. The test host applies the project migrations and leaves the resulting test data there. On machines with Microsoft Edge installed, setting `SC01_BROWSER_CHANNEL=msedge` uses Edge in place of bundled Chromium. Run frontend component tests separately with `npm --prefix frontend test` from the repository root.

### SC-06 command API

The [OpenAPI contract](contracts/openapi/sc06.openapi.json) describes command submission, execution history, and current command targets. The local demonstration runs two real tank models in memory. Tank A starts at 40% and accepts the pump command. Tank B starts full and its interlock blocks pump startup.

Run the development host on loopback with two distinct demo tokens. From the repository root in PowerShell:

```powershell
$env:ASPNETCORE_ENVIRONMENT = 'Development'
$env:Commands__DevelopmentDemo = 'true'
$env:Commands__OperatorToken = [guid]::NewGuid().ToString('N')
$env:Commands__ViewerToken = [guid]::NewGuid().ToString('N')
dotnet run --project backend/ScadaLattice.Adapters --no-launch-profile -- --urls http://127.0.0.1:5080
```

Copy the two demo token values before starting the host and set them in the client terminal. In a restricted Windows shell without access to Event Log, set `Logging__EventLog__LogLevel__Default` to `None` for the demo process. Start by reading the targets for demo project `00000000-0006-4000-8000-000000000001`:

```powershell
$project = '00000000-0006-4000-8000-000000000001'
$base = "http://127.0.0.1:5080/api/v1/projects/$project"
$headers = @{ Authorization = "Bearer $env:Commands__OperatorToken" }
$targets = Invoke-RestMethod "$base/command-targets" -Headers $headers
$tank = $targets | Where-Object name -eq 'Tank A'
$request = @{
    commandId = 'set_pump'
    args = @{ enabled = $true }
    expectedStateVersion = $tank.stateVersion
    idempotencyKey = [guid]::NewGuid().ToString('N')
} | ConvertTo-Json
$commands = "$base/instances/$($tank.instanceId)/commands"
Invoke-RestMethod $commands -Method Post -Headers $headers -ContentType 'application/json' -Body $request
Invoke-RestMethod $commands -Method Post -Headers $headers -ContentType 'application/json' -Body $request
Invoke-RestMethod $commands -Headers $headers
```

The repeated request returns the same execution ID. A viewer token can read targets and history and receives `403` for a command. The demo accepts tokens only on loopback command routes. Its runtime, histories, idempotency records, and audit live for one process.

For integration, `AddCommandApi()` registers the existing handlers. Bind `IInstanceCommandGateway` and `ICommandTargetReader` to the same SC-03 runtime, use SC-04 for current tag readings when it is available, bind `ICommandAuditPort` to SC-09, and bind `ICommandAuthorizationPort` to SC-12's project permissions. SC-12 supplies the authenticated identity before the command routes run. Supply the interlock, execution history, and idempotency stores alongside those adapters.

Run the HTTP acceptance tests with `dotnet test backend/ScadaLattice.sln --filter FullyQualifiedName~CommandsHttpTests`.

#### SC-06 command panel

Run `npm --prefix frontend ci` and `npm --prefix frontend run dev`. In the dashboard select **Open command demo** to use the browser's practice mode. Select a tank, then confirm a pump command. Use Tank B to see the full-tank interlock, or select **Viewer** to see the permission refusal. The panel shows the returned reason, correlation ID, and execution history.

To connect the same panel to the local API, start the development host as described above. Then configure the frontend terminal with the same two demo tokens:

```powershell
$env:VITE_SC06_API_MODE = 'backend-demo'
$env:SC06_API_TARGET = 'http://127.0.0.1:5080'
$env:SC06_DEMO_OPERATOR_TOKEN = $env:Commands__OperatorToken
$env:SC06_DEMO_VIEWER_TOKEN = $env:Commands__ViewerToken
npm --prefix frontend run dev -- --host 127.0.0.1
```

The dashboard's demo link opens the seeded backend project. The Vite proxy adds the demo credentials to loopback command API requests. When using an integrated authenticated backend in development, select `VITE_SC06_API_MODE=http`, point `SC01_API_TARGET` and `SC06_API_TARGET` at the backend, and open **Simulator commands** from the project list. Production builds use the same-origin HTTP API and can use the SC-12 authentication client when it is present.

Run the panel and client tests with `npm --prefix frontend test`. Run the production build with `npm --prefix frontend run build`. See the [command panel data flow](docs/architecture/command-panel.md) for integration details.
