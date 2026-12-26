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
simulators/     process models that use the SDK (tank_example, conveyor_example)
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

### SC-02 Simulators

With the development server running (`npm --prefix frontend run dev`), open `http://localhost:5173/projects` and select **Simulators** on a project card. The panel lists the simulator instances of that project and offers a registration form built from the manifest of the selected simulator: the tank (`tank-model`) or the conveyor belt (`conveyor-model`). A new instance is in state `READY`; **Remove** deletes it together with its tags. Without `SC01_API_TARGET` the form talks to an in-memory demo backend.

A new simulator needs only a project under `simulators/` that references the SDK, a `manifest.json`, and one registration line in `AddSimulatorApi`. Model assumptions are in [docs/simulation](docs/simulation), the API contract in [docs/contracts/simulators.md](docs/contracts/simulators.md), and the design in [docs/architecture/simulator-registry.md](docs/architecture/simulator-registry.md). Run the tests with `dotnet test tests/ScadaLattice.SimulatorTests`.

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
