# Registracija simulatora i instanci

SC-02. Pokriva ugovor simulatora (SDK), dva simulatora (rezervoar i transportna traka), registraciju i uklanjanje instance simulatora u projektu, prenos instanci pri izvozu, uvozu i kopiranju projekta, HTTP API, audit i formu na frontendu.

Ovaj deo ne pokreće simulaciju i ne šalje telemetriju. Stanja posle `READY`, korake simulacije i komande preuzima SC-03, a prijem očitavanja SC-04.

## Gde je kod

| Šta | Mesto |
| --- | --- |
| ugovor simulatora (manifest, model, fabrika) | `backend/ScadaLattice.Simulators.Sdk/` |
| simulator rezervoara sa pumpom | `simulators/tank_example/` |
| simulator transportne trake | `simulators/conveyor_example/` |
| instanca, stanja, port skladišta, izuzeci | `backend/ScadaLattice.Domain/Simulators/` |
| katalog simulatora, registracija, uklanjanje, lista, provera pristupa, audit, sekcija instanci | `backend/ScadaLattice.Application/Simulators/` |
| memorijsko skladište instanci, privremeni audit port i registracija servisa | `backend/ScadaLattice.Infrastructure/SimulatorRegistry/` |
| HTTP API (kontroler, DTO, mapiranje) | `backend/ScadaLattice.Adapters/Rest/Simulators/` |
| forma i lista instanci | `frontend/src/simulators/` |
| testovi | `tests/ScadaLattice.SimulatorTests/`, `frontend/src/simulators/*.test.tsx` |

Domen ne referencira bazu, HTTP ni konkretan simulator. Aplikacioni sloj poznaje samo SDK. Konkretne simulatore (`TankModelFactory`, `ConveyorModelFactory`) referencira jedino `ScadaLattice.Adapters`, gde se servisi sklapaju.

Pretpostavke i pravila proračuna oba modela su u `docs/simulation/`, a ugovor API-ja u `docs/contracts/simulators.md`.

## Dijagram komponenti

Strelica znači „zavisi od”. Zavisnosti idu samo ka unutra: adapteri i infrastruktura zavise od aplikacije i domena, nikad obrnuto.

```mermaid
flowchart TB
    subgraph UI["Frontend"]
        Form["RegisterInstanceForm<br/>ProjectSimulators"]
    end

    subgraph Adapters["ScadaLattice.Adapters"]
        Controller["SimulatorsController"]
        Wiring["AddSimulatorApi<br/>(sklapanje servisa)"]
    end

    subgraph Application["ScadaLattice.Application"]
        Access["SimulatorAccess"]
        Audited["AuditedRegisterInstanceHandler<br/>AuditedRemoveInstanceHandler"]
        Audit["SimulatorAudit"]
        Handlers["RegisterInstanceHandler<br/>RemoveInstanceHandler<br/>ListInstancesHandler"]
        Catalog["SimulatorCatalog"]
        Section["InstancesConfigSection"]
        Ports["portovi:<br/>IProjectLookup, IUnitOfWork,<br/>ITagRegistry, ISimulatorAuditPort,<br/>IProjectAuthorizationPort"]
    end

    subgraph Domain["ScadaLattice.Domain"]
        Instance["SimulatorInstance"]
        RepoPort["ISimulatorInstanceRepository"]
    end

    subgraph Sdk["ScadaLattice.Simulators.Sdk"]
        Contract["ISimulatorModelFactory<br/>ISimulatorModel<br/>SimulatorManifest"]
    end

    subgraph Simulators["simulators/"]
        Tank["tank_example"]
        Conveyor["conveyor_example"]
    end

    subgraph Infrastructure["ScadaLattice.Infrastructure"]
        Store["InMemorySimulatorInstanceRepository"]
        Tags["registar tagova (SC-04)"]
        AuditStore["DevelopmentSimulatorAudit<br/>(do adaptera SC-09)"]
    end

    Form -->|HTTP /api/v1/simulators| Controller
    Controller --> Access
    Controller --> Audited
    Audited --> Access
    Audited --> Audit
    Audited --> Handlers
    Controller --> Handlers
    Wiring --> Tank
    Wiring --> Conveyor
    Handlers --> Catalog
    Handlers --> Ports
    Handlers --> Instance
    Handlers --> RepoPort
    Section --> RepoPort
    Section --> Catalog
    Audit --> Ports
    Access --> Ports
    Catalog --> Contract
    Tank --> Contract
    Conveyor --> Contract
    Store -.->|implementira| RepoPort
    Tags -.->|implementira| Ports
    AuditStore -.->|implementira| Ports
```

Odluke o zavisnostima:

- Simulator zavisi samo od SDK-a. Zato se nov simulator dodaje bez izmene domena, aplikacije i infrastrukture (AT-SC-08, NF-SC-06).
- Aplikacioni sloj radi kroz portove, pa se memorijsko skladište može zameniti bazom bez izmene pravila registracije.
- Kontroler nema domensku logiku ni audit: proverava oblik zahteva i poziva handler. Za registraciju i uklanjanje to su `AuditedRegisterInstanceHandler` i `AuditedRemoveInstanceHandler`, koji provere pristup, pokrenu slučaj korišćenja i pošalju audit događaj.

## Pojmovi

| Pojam | Značenje |
| --- | --- |
| definicija simulatora | tip simulatora koji platforma nudi, opisan manifestom (`definitionId`, npr. `tank-model`) |
| manifest | `SimulatorManifest`: naziv, verzija šeme, parametri sa podrazumevanim vrednostima, tagovi i komande |
| instanca | jedna registrovana upotreba definicije u projektu, sa svojim imenom i parametrima (`SimulatorInstance`) |
| katalog | `ISimulatorCatalog`: spisak dostupnih definicija, sklopljen od svih registrovanih `ISimulatorModelFactory` |

Instanca posle registracije ima stanje `READY`, `stateVersion` 1 i simulaciono vreme nula. Nepromenljiva je: svaku kasniju promenu stanja radi SC-03.

## Pravila registracije

`RegisterInstanceHandler` sve provere radi pre prvog upisa, ovim redom:

1. `schemaVersion` mora biti `1.0` (ARH-06).
2. Projekat mora da postoji.
3. `definitionId` mora da postoji u katalogu, a tagovi iz manifesta moraju da prođu pravila modela tagova (SC-04).
4. Ime: posle skraćivanja 1 do 64 znaka, bez kontrolnih znakova. Parametri: svi iz manifesta su obavezni, nijedan van manifesta nije dozvoljen, svaki je konačan broj i model mora da ih prihvati (probni model se pravi i odbacuje).
5. Upis u jednom unit of work-u: provera da ime nije zauzeto u projektu, podizanje `configVersion` projekta, upis tagova, upis instance.

Ako bilo koji korak padne, ne ostaje ni instanca, ni tagovi, ni nova verzija projekta.

## Uklanjanje instance

`RemoveInstanceHandler` proverava da projekat i instanca postoje, pa u jednom unit of work-u podiže `configVersion`, briše tagove instance (`ITagRegistry.RemoveSourceAsync`) i briše instancu. Instanca drugog projekta se prijavljuje kao nepostojeća. `InMemorySimulatorInstanceRepository` je učesnik transakcije (`IInMemoryTransactionParticipant`), pa se neuspelo uklanjanje vraća u celini.

## HTTP API

Osnovna putanja je `/api/v1/simulators`. Tela su JSON, imena polja u camelCase.

| Metoda i putanja | Namena | Uspeh |
| --- | --- | --- |
| `GET /definitions` | dostupne definicije sa manifestom | 200 |
| `POST /instances` | registracija instance | 201 |
| `GET /instances?projectId={id}` | instance jednog projekta | 200 |
| `DELETE /instances/{instanceId}?projectId={id}` | uklanjanje instance i njenih tagova | 200 |

Zahtev za registraciju:

```json
{
  "projectId": "5b0a3c1e-6f0e-4a59-9f43-0d7f5f3f6f10",
  "definitionId": "tank-model",
  "name": "tank-01",
  "parameters": { "capacityM3": 10, "initialM3": 4, "inflowM3PerS": 0.1, "outflowM3PerS": 0.05 },
  "schemaVersion": "1.0"
}
```

Odgovor (201):

```json
{
  "instanceId": "0c7d1a52-0f1b-4a0e-8f55-2f6c1d2b7a11",
  "state": "READY",
  "stateVersion": 1,
  "projectConfigVersion": 2,
  "tags": [
    { "id": "level", "type": "float", "access": "read", "unit": "%", "min": 0, "max": 100 },
    { "id": "pump_enabled", "type": "boolean", "access": "readwrite", "unit": null, "min": null, "max": null }
  ]
}
```

Polje `name` je dodatak u odnosu na referentni zahtev iz poglavlja 7 specifikacije. Potrebno je jer instanca po modelu podataka (4.1) ima čitljivo ime, jedinstveno u projektu.

### Greške

Greške koriste isti omotač kao SC-01: `{ "error": { "code", "message", "correlationId", "details" } }`. `details.domainCode` nosi tačan uzrok.

| Slučaj | Status | `code` | `details.domainCode` |
| --- | --- | --- | --- |
| nema identiteta | 401 | `UNAUTHENTICATED` | — |
| projekat ne postoji ili mu korisnik nema pristup | 404 | `NOT_FOUND` | `PROJECT_NOT_FOUND` |
| instanca ne postoji u projektu | 404 | `NOT_FOUND` | `INSTANCE_NOT_FOUND` |
| ime ili parametar nisu prihvatljivi | 400 | `VALIDATION_ERROR` | `INSTANCE_INVALID`, uz `field` (npr. `parameters.capacityM3`) |
| telo nije ispravan JSON ili je pogrešan tip polja | 400 | `VALIDATION_ERROR` | — |
| ime je zauzeto u projektu | 409 | `CONFLICT` | `DUPLICATE_INSTANCE_NAME` |
| nepoznata definicija | 422 | `DOMAIN_RULE` | `UNKNOWN_SIMULATOR_DEFINITION` |
| nepodržana verzija šeme | 422 | `DOMAIN_RULE` | `UNSUPPORTED_SCHEMA_VERSION`, uz `supportedVersions` |

Poruka greške nikad ne ponavlja poslatu vrednost. Projekat kom korisnik nema pristup prijavljuje se isto kao nepostojeći, da se njegovo postojanje ne otkriva.

## Identitet i ovlašćenja

Kontroler ne poziva handlere direktno, već prvo `SimulatorAccess`:

- `RequireUser()` traži prijavljenog korisnika (`ICurrentUser.UserId`), inače 401.
- `RequireProjectAsync(projectId)` dodatno pita `IProjectAuthorizationPort` za `ProjectAction.Read` nad projektom, inače 404.

Identitet korisnika uvek dolazi iz `ICurrentUser`, nikad iz tela zahteva.

## Povezivanje servisa

`Program.cs` u grani memorijskog skladišta poziva:

```csharp
builder.Services.AddInMemoryTagRegistry();       // SC-04: ITagRegistry i SimulatorTagRegistrar
builder.Services.AddInMemorySimulatorRegistry(); // skladište instanci i katalog
builder.Services.AddSimulatorApi();              // simulator rezervoara, SimulatorAccess i handleri
builder.Services.AddInstancesConfigSection();    // sekcija "instances" za izvoz, uvoz i kopiranje projekta
builder.Services.AddTagsConfigSection();         // SC-04: sekcija "tags", posle sekcije instanci
```

Redosled poslednje dve linije je bitan: sekcije se izvršavaju redom kojim su registrovane, pa instance moraju biti uvezene pre tagova koji na njih pokazuju.

Novi simulator se dodaje jednom linijom u `AddSimulatorApi`: `services.AddSingleton<ISimulatorModelFactory, NoviModelFactory>();`.

## Audit

Svaki pokušaj registracije i uklanjanja instance upisuje jedan audit događaj (SC-09). Modul ne zove audit direktno: u sloju Application definiše port `ISimulatorAuditPort` i tip `SimulatorAuditEvent`, a adapter koji događaj upisuje u audit skladište piše tim SC-09. Port zovu handleri `AuditedRegisterInstanceHandler` i `AuditedRemoveInstanceHandler`, preko zajedničke klase `SimulatorAudit`. Handler obuhvata proveru pristupa i slučaj korišćenja, pa se beleže i odbijeni pokušaji.

| Polje | Vrednost |
| --- | --- |
| `EventId` | novi Guid za svaki događaj |
| `OccurredAt` | stvarno UTC vreme iz `TimeProvider` |
| `ActorId` | korisnik iz `ICurrentUser`; `null` kad niko nije prijavljen |
| `Action` | `simulator.instance.register` ili `simulator.instance.remove` |
| `ProjectId` | projekat iz zahteva; `null` kad zahtev ne navodi projekat |
| `InstanceId` | registrovana instanca, odnosno instanca iz zahteva za uklanjanje; `null` kad registracija nije uspela |
| `ResourceId` | Id instance kao tekst; `null` kad instanca nije poznata |
| `Outcome` | `SUCCEEDED`, `DENIED` (401, 403) ili `FAILED` (400, 404, 409, 422, 503) |
| `Reason` | kod greške velikim slovima, na primer `DUPLICATE_INSTANCE_NAME`; `null` kad je ishod `SUCCEEDED` |
| `CorrelationId` | iz `ICorrelationContext`, isti kao u odgovoru |

Događaj ne nosi poslate vrednosti, tekst greške ni stanja pre i posle. Upisuje se posle operacije, van njenog unit of work-a. Kategorija u audit skladištu je `Configuration`, jer se menja konfiguracija projekta.

Dok adapter SC-09 nije registrovan, port ispunjava `DevelopmentSimulatorAudit`, koji događaje drži u memoriji. Registrovan je sa `TryAddSingleton`, pa ga pravi adapter uvek zamenjuje. Test `EveryKindOfEvent_IsAcceptedByTheAuditModel` svaki tip događaja provlači kroz `AuditEvent.Create`, istu proveru koju koristi adapter.

Zahtev koji padne već na proveri oblika tela (neispravan JSON) ne stiže do kontrolera, pa se ne beleži.

## Frontend

Na stranici projekata dugme „Simulators” otvara panel izabranog projekta (`ProjectSimulators`): lista instanci sa uklanjanjem i forma za registraciju (`RegisterInstanceForm`). Forma polja za parametre pravi iz manifesta izabrane definicije, a greške servera prikazuje uz polje na koje se odnose (`details.field`).

U razvojnom režimu (`npm run dev`) Vite dodatak `sc02-demo-simulators` odgovara na `/api/v1/simulators` iz memorije, pa forma radi bez backenda i nudi oba simulatora. Kada je zadat `SC01_API_TARGET`, pozivi idu na pravi backend.

## Poznata ograničenja

1. **Prava aplikacija bez SC-12 odgovara 401 na svaki poziv**, isto kao API projekata, jer autentifikacija još nije podešena. Ponašanje se zato pokazuje HTTP testovima (sopstveni host sa test identitetom) i demo režimom frontenda.
2. Skladište instanci i registar tagova postoje samo u memoriji. Uz `Projects:Storage=Postgres` operacije simulatora nisu povezane.
3. Proverava se samo `ProjectAction.Read`. Posebna dozvola za izmenu konfiguracije projekta očekuje se od SC-12.
4. Registracija i uklanjanje ne podržavaju `Idempotency-Key`. Audit događaji ostaju u memoriji dok tim SC-09 ne registruje adapter za `ISimulatorAuditPort`; do tada se ne vide na `GET /api/v1/events`.
5. Izvoz, uvoz i kopiranje projekta prenose definiciju, naziv i parametre instance (sekcija `instances`, verzija 1.0), a njene tagove prenosi sekcija `tags` (SC-04). Stanje izvršavanja se ne prenosi: instanca u novom projektu dobija novi Id i počinje u stanju `READY`.
6. Postoje dva simulatora (`tank-model` i `conveyor-model`). Manifest se čita iz koda, ne iz `manifest.json`; ugovorni test čuva da se fajl i kod ne raziđu.

## Testovi

| Skup | Šta proverava |
| --- | --- |
| `TankModelTests`, `ConveyorModelTests` | ponašanje modela rezervoara i trake |
| `SimulatorContractTests` | iste provere za svaki simulator: manifest, tipovi, ponovljivost, izolacija, odbijene komande |
| `Registration/NewSimulatorRegistrationTests` | traka kroz neizmenjenu registraciju, sa svojim tagovima (AT-SC-08) |
| `Audit/SimulatorAuditTests` | audit događaj za svaki ishod, usklađenost sa pravilima SC-09 i registracija privremenog porta |
| `Audit/AuditedInstanceHandlersTests` | handleri koje zove API: provera pristupa, slučaj korišćenja i audit događaj za svaki ishod |
| `Registration/RegisterInstanceHandlerTests` | pravila registracije i „sve ili ništa” |
| `Removal/RemoveInstanceHandlerTests` | uklanjanje sa tagovima, verzija projekta, vraćanje posle greške |
| `Transfer/Instances*Tests` | sekcija instanci: oblik podataka, izvoz, uvoz i kopiranje zajedno sa tagovima |
| `Http/SimulatorsHttpTests` | rute, statusi, omotač greške i audit kroz ceo HTTP sloj |
| `frontend/src/simulators/*.test.tsx` | forma, prikaz grešaka uz polja, lista i uklanjanje |

Pokretanje:

```
dotnet test tests/ScadaLattice.SimulatorTests
cd frontend && npm test
```