# Čuvanje očitavanja i trenutne vrednosti

Deo SC-04, član 4. Pokriva put prihvaćenog očitavanja do istorije (SC-07) i do trenutne vrednosti taga.

Ovaj deo ne proverava telemetriju (član 2), ne određuje redosled i `STALE` (član 3) i ne čuva istoriju (SC-07).

## Gde je kod

| Šta | Mesto |
| --- | --- |
| port za istoriju i upis očitavanja | `backend/ScadaLattice.Application/Tags/Storage/` |
| registracija i razvojna zamena za istoriju | `backend/ScadaLattice.Infrastructure/CurrentTagValues/` |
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

## Registracija

U `Program.cs`, samo InMemory grana:

```csharp
builder.Services.AddTelemetryIntake();
builder.Services.AddInMemoryCurrentTagValues();
```

`AddInMemoryCurrentTagValues` registruje trenutne vrednosti, `TagReadingRecorder` i `StaleTagMonitor`.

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

1. Postgres verzija registra tagova i trenutne vrednosti još ne postoji.
2. U memoriji trenutna vrednost ostaje i posle brisanja instance, ali njen tag više ne može da se pronađe.

## Testovi

```bash
dotnet test tests/ScadaLattice.TagTests --filter "FullyQualifiedName~Storage"
```
