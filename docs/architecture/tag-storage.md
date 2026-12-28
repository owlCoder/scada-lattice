# Čuvanje očitavanja i trenutne vrednosti

Deo SC-04, član 4. Pokriva put prihvaćenog očitavanja do istorije (SC-07) i do trenutne vrednosti taga, i Postgres registar tagova.

Ovaj deo ne proverava telemetriju (član 2), ne određuje redosled i `STALE` (član 3) i ne čuva istoriju (SC-07).

## Gde je kod

| Šta | Mesto |
| --- | --- |
| port za istoriju i upis očitavanja | `backend/ScadaLattice.Application/Tags/Storage/` |
| registracija i razvojna zamena za istoriju | `backend/ScadaLattice.Infrastructure/CurrentTagValues/` |
| Postgres registar tagova | `backend/ScadaLattice.Infrastructure/TagRegistry/Postgres/` |
| migracije | `backend/ScadaLattice.Infrastructure/TagRegistry/Postgres/Migrations/` |
| testovi | `tests/ScadaLattice.TagTests/Storage/` |

## Put očitavanja

```text
izvor → TelemetryIntake (član 2) → TagReadingRecorder → 1. ITagReadingHistory (SC-07)
                                                      → 2. ICurrentTagValueStore (član 3)
```

`TagReadingRecorder.RecordAsync(reading)` je jedini put za prihvaćeno očitavanje:

- **Istorija ide prva.** Ako ona ne uspe, trenutna vrednost ostaje ista, pa platforma nikad ne prikazuje vrednost koju istorija nije preuzela.
- **Sva prihvaćena očitavanja idu u istoriju**, i zakasnela i `BAD`. Prosleđuje se i ponovljeno očitavanje, a SC-07 ga prepoznaje po paru (tag, `sequence`).
- Posle greške isto očitavanje sme ponovo da se upiše.
- Rezultat je `ReadingOrderOutcome` iz pravila redosleda.

## Postgres registar tagova

`PostgresTagRegistry` prolazi iste testove kao memorijski registar (`TagRegistryContractTests`, ARH-05).

- **Ista transakcija kao projekat.** Svaka operacija koristi konekciju i transakciju iz `ProjectDbTransactionAccessor` (SC-01). Commit i rollback radi samo `PostgresUnitOfWork`, pa neuspela registracija, uvoz ili kopiranje ne ostavlja tagove.
- **Svoj `TagDbContext` i svoje migracije** (`__EFMigrationsHistory_Tags`), pa se modeli drugih timova ne menjaju. Zato `project_id` nema strani ključ ka `projects`: tabele pripadaju različitim modulima. Tag se uvek upisuje u transakciji koja menja postojeći projekat.
- **Ključ se poredi binarno** (`COLLATE "C"`), pa su `level` i `Level` različiti tagovi, a redosled je isti kao u memoriji.
- **Celobrojne granice su `bigint`**, a realne `double precision`, u odvojenim kolonama, pa nema gubitka tačnosti.
- **Istovremeni upis:** jedinstveni indeks propušta samo jedan od dva ista ključa. Drugi upis dobija `DuplicateTagException`, kao i u memoriji.

## Registracija

U `Program.cs`, u InMemory grani:

```csharp
builder.Services.AddTelemetryIntake();
builder.Services.AddInMemoryCurrentTagValues();
```

`AddInMemoryCurrentTagValues` registruje trenutne vrednosti, `TagReadingRecorder` i `StaleTagMonitor`.

U Postgres grani, posle `AddPostgresProjectRepository`:

```csharp
builder.Services.AddPostgresTagRegistry();
```

Sekcija `"tags"` se u Postgres grani još ne registruje, jer mora da ide posle sekcije instanci, a SC-02 za sada čuva instance samo u memoriji.

Registracija ne pokreće migraciju. Za to postoji `MigrateTagDatabaseAsync`, ili iz `backend/`:

```bash
dotnet tool restore
dotnet dotnet-ef database update --project ScadaLattice.Infrastructure --context TagDbContext
```

## Dogovori za druge

**SC-03 (simulacija):** adapter za `ITelemetryPublisher` je singleton, pa za svaki korak otvara scope:

```csharp
await using var scope = scopes.CreateAsyncScope();
var intake = scope.ServiceProvider.GetRequiredService<TelemetryIntake>();
var recorder = scope.ServiceProvider.GetRequiredService<TagReadingRecorder>();
var results = await intake.AcceptStepAsync(
    output.ProjectId, output.InstanceId, output.Sequence, output.SimulatedAt, output.Samples, cancellationToken);
foreach (var result in results)
{
    if (result.IsAccepted)
    {
        await recorder.RecordAsync(result.Reading, cancellationToken);
    }
}
```

**SC-07 (istorija):** adapter za `ITagReadingHistory` prosleđuje očitavanje u `ITelemetryIngestQueue.EnqueueAsync`. Dok se ne registruje, `DevelopmentTagReadingHistory` ne čuva ništa i to jednom upiše u log.

**SC-11 (CSV reprodukcija):** `TagReading` iz reprodukcije ide pravo u `TagReadingRecorder.RecordAsync`.

## Poznata ograničenja

1. Postgres verzija trenutne vrednosti još ne postoji.
2. U memoriji trenutna vrednost ostaje i posle brisanja instance, ali njen tag više ne može da se pronađe.

## Testovi

```bash
dotnet test tests/ScadaLattice.TagTests --filter "FullyQualifiedName~Storage"
```

Postgres testovi koriste Testcontainers i traže pokrenut Docker. Bez Dockera: `--filter "FullyQualifiedName!~PostgresTagRegistryTests&FullyQualifiedName!~PostgresTagTransactionTests"`.
