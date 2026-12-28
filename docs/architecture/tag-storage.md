# Čuvanje očitavanja i trenutne vrednosti

Deo SC-04, član 4. Pokriva put prihvaćenog očitavanja do istorije (SC-07) i do trenutne vrednosti taga, i Postgres skladište za tagove i trenutne vrednosti.

Ovaj deo ne proverava telemetriju (član 2), ne određuje redosled i `STALE` (član 3) i ne čuva istoriju (SC-07).

## Gde je kod

| Šta | Mesto |
| --- | --- |
| port za istoriju i upis očitavanja | `backend/ScadaLattice.Application/Tags/Storage/` |
| registracija i razvojna zamena za istoriju | `backend/ScadaLattice.Infrastructure/CurrentTagValues/` |
| Postgres trenutna vrednost | `backend/ScadaLattice.Infrastructure/CurrentTagValues/Postgres/` |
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

`RecordStepAsync(readings)` upisuje sva očitavanja jednog koraka simulacije, najviše 8 istovremeno. Različiti tagovi ne zavise jedan od drugog, a najveći deo vremena odlazi na čekanje mreže. Zbog toga adapter za istoriju mora da podnese istovremene pozive.

**Odbijena, zakasnela i izgubljena očitavanja ostavljaju trag u logu.** `RecordStepAsync` prima rezultate prijema iz `AcceptStepAsync` (kodovi odbijanja su u `docs/contracts/telemetry.md`). Prihvaćena očitavanja upisuje, a odbijena beleži sa ključem taga i kodom greške, bez poslate vrednosti. Zakasnela očitavanja broji i takođe beleži. Skok u `sequence` znači da su koraci između izgubljeni, pa beleži koliko ih nedostaje (`StepSequenceTracker`, u memoriji, po izvoru). Za svaku vrstu ide najviše jedan zapis po koraku, jer neispravan izvor istu grešku ponavlja svake sekunde. Kod `RecordAsync` ishod dobija pozivalac i on odlučuje šta sa njim.

## Postgres registar tagova

`PostgresTagRegistry` prolazi iste testove kao memorijski registar (`TagRegistryContractTests`, ARH-05).

- **Ista transakcija kao projekat.** Svaka operacija koristi konekciju i transakciju iz `ProjectDbTransactionAccessor` (SC-01). Commit i rollback radi samo `PostgresUnitOfWork`, pa neuspela registracija, uvoz ili kopiranje ne ostavlja tagove.
- **Svoj `TagDbContext` i svoje migracije** (`__EFMigrationsHistory_Tags`), pa se modeli drugih timova ne menjaju. Zato `project_id` nema strani ključ ka `projects`: tabele pripadaju različitim modulima. Tag se uvek upisuje u transakciji koja menja postojeći projekat.
- **Ključ se poredi binarno** (`COLLATE "C"`), pa su `level` i `Level` različiti tagovi, a redosled je isti kao u memoriji.
- **Celobrojne granice su `bigint`**, a realne `double precision`, u odvojenim kolonama, pa nema gubitka tačnosti.
- **Istovremeni upis:** jedinstveni indeks propušta samo jedan od dva ista ključa. Drugi upis dobija `DuplicateTagException`, kao i u memoriji.

## Postgres trenutna vrednost

`PostgresCurrentTagValueStore` prolazi iste testove kao memorijsko skladište (`CurrentTagValueStoreContractTests`, ARH-05). Tabela `tag_current_values` ima najviše jedan red po tagu.

- **Pravila su u domenu**, a ne u SQL-u: `ReadingOrderRule`, `StaleRule` i `CurrentTagValue` (član 3).
- **`ApplyAsync` prvo zaključa red taga**, pa red trenutne vrednosti. Red taga postoji i pre prvog očitavanja, zato ni dva istovremena prva očitavanja ne mogu da se preskoče.
- **`MarkStaleAsync` je jedan uslovni `UPDATE`** po `measured_at`, pa novo merenje nikad ne ostane `STALE`.
- **Poslednja pouzdana vrednost je u istom redu**, u kolonama `reliable_*`, pa je upisuje ista transakcija kao i trenutnu vrednost.
- **Uklanjanje taga briše i njegovu trenutnu vrednost** (`ON DELETE CASCADE`). Očitavanje uklonjenog taga daje `TagNotFoundException`. U memoriji isto obezbeđuje `RegisteredTagValueStore`, pa uklonjen simulator ne ostavlja ni vrednosti ni `STALE` događaje.
- **Vreme simulacije se čuva u tikovima od 100 ns** (`bigint`). Zaokruživanje bi moglo novo merenje da prikaže kao ponovljeno. Vremena prijema su `timestamptz`, sa tačnošću od 1 mikrosekunde.
- **Telemetrija nije izmena konfiguracije**, pa upis ne ide u transakciju projekta i svaki poziv ima svoj kontekst.
- **Opterećenje (NF-SC-02):** test šalje 10 sekundi telemetrije za 100 tagova, od prijema do trenutne vrednosti, i mora da završi za manje od 10 sekundi. Proverava i da je svako očitavanje stiglo do istorije tačno jednom. Jedno po jedno očitavanje, uz mrežu od 2 ms po upitu (Docker na Windowsu), to ne postiže.

## Beleženje kvaliteta `STALE`

Kad trenutna vrednost postane `STALE`, u audit (SC-09) se upisuje jedan događaj `tag.quality_change`. To traži završni scenario, korak 06.

| Polje | Vrednost |
| --- | --- |
| `category` | `PROCESS` |
| `resourceId` | `Id` taga |
| `instanceId` | instanca simulatora; prazno za CSV izvor |
| `actorId` | prazno, jer promenu pravi sistem |
| `correlationId` | `id` događaja, jer pozadinska provera ne pripada nijednom zahtevu |
| `previousState`, `newState` | kvalitet i `measuredAt` pre i posle promene |

- `AuditedCurrentTagValueStore` je omotač oko skladišta, pa važi i za memoriju i za Postgres. Pravila i `StaleTagMonitor` se ne menjaju.
- Beleži se samo stvarna promena: vrednost koja je već `STALE` ne pravi novi događaj, kao ni vrednost za koju je tokom provere stiglo novo merenje.
- Ako audit nije dostupan, vrednost ipak postaje `STALE`, a greška se upisuje u log. Prikaz nepouzdanog podatka je važniji od zapisa o njemu.
- Za sada se beleži samo prelazak u `STALE`. Ostale promene kvaliteta vide se u istoriji (SC-07).

## Registracija

U `Program.cs`, u InMemory grani:

```csharp
builder.Services.AddTelemetryIntake();
builder.Services.AddInMemoryCurrentTagValues();
builder.Services.Configure<StaleTagOptions>(builder.Configuration.GetSection("TagQuality"));
```

`AddInMemoryCurrentTagValues` registruje trenutne vrednosti, `TagReadingRecorder` i `StaleTagMonitor`. Pre toga moraju da budu registrovani registar tagova (`AddInMemoryTagRegistry`) i audit skladište (`AddAuditStorage`).

U Postgres grani, posle `AddPostgresProjectRepository`:

```csharp
builder.Services.AddPostgresTagRegistry();
```

Sekcija `"tags"` se u Postgres grani još ne registruje, jer mora da ide posle sekcije instanci, a SC-02 za sada čuva instance samo u memoriji.

Trenutne vrednosti se uključuju kad SC-07 registruje svoj adapter za `ITagReadingHistory`, a SC-02 Postgres skladište za instance. Do tada u Postgres grani nema ko da šalje očitavanja, pa `Program.cs` ovo još ne poziva:

```csharp
builder.Services.AddPostgresCurrentTagValues(connectionString); // posle istorije (SC-07)
builder.Services.Configure<StaleTagOptions>(builder.Configuration.GetSection("TagQuality"));
```

Bez registrovane istorije poziv baca `InvalidOperationException`. Razvojna zamena se u Postgres grani namerno ne koristi, jer bi se očitavanja tiho gubila.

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
await recorder.RecordStepAsync(results, cancellationToken);
```

**SC-03 i SC-10 (zamrznut senzor):** jedan `AcceptStepAsync` nosi jedno vreme simulacije za sva očitavanja. Ako se zamrznuta vrednost pošalje sa vremenom tekućeg koraka, izgleda kao novo merenje i tag ostaje `GOOD`, pa korak 02 iz 6.3 ne radi. Zato zamrznuta očitavanja idu u posebnom pozivu, sa istim `sequence`, a sa vremenom poslednjeg pravog merenja. Tag tada posle roka postaje `STALE`, a ostali tagovi instance ostaju `GOOD` (`TankScenarioTests`).

**SC-08 (alarmi):** pragove računati samo nad vrednošću čiji je `CurrentTagValue.Quality` `GOOD`. `STALE` je uslov za komunikacioni alarm (6.3, korak 03).

**SC-07 (istorija):** adapter za `ITagReadingHistory` prosleđuje očitavanje u `ITelemetryIngestQueue.EnqueueAsync`. Dok se ne registruje, `DevelopmentTagReadingHistory` ne čuva ništa i to jednom upiše u log. Telemetrija treba da ima samo jedan prijem. `IngestTelemetryHandler` (grana `sc-07`) vrednost pogrešnog tipa čuva kao `BAD`, a `TelemetryIntake` je odbija. Ako bi radila oba, istorija i trenutna vrednost ne bi imale isti kvalitet, a to je provera za SC-04.

**SC-11 (CSV reprodukcija):** `TagReading` iz reprodukcije ide pravo u `TagReadingRecorder.RecordAsync`. `Sequence` je sada broj reda u fajlu (grana `sc11`), pa druga reprodukcija istog skupa ne menja trenutne vrednosti: svi njeni redovi su `HistoryOnly` ili `Duplicate`. Zato `Sequence` treba da nastavi od poslednjeg objavljenog broja, kao kod SC-03 posle reseta.

## Poznata ograničenja

1. **Restart backend-a.** `sequence` kod SC-03 posle restarta kreće od 1, a baza pamti poslednji broj, pa nova očitavanja ostaju `HistoryOnly` dok ga ne pređu. Rešenje se dogovara sa SC-03: nastavak od poslednjeg sačuvanog broja.
2. **Povratak iz `STALE` se ne beleži u audit.** Vidi se iz sledećeg očitavanja u istoriji.
3. **Pogrešno veliki `sequence`.** Posle njega očitavanja sa manjim brojem idu samo u istoriju (4.3), pa tag ostaje na staroj vrednosti i posle roka postaje `STALE`. Takva očitavanja se vide u logu.
4. **API za trenutne vrednosti** (`docs/contracts/current-tags.md`) radi uz `Projects:Storage=InMemory`, kao i API simulatora. Prikaz ga čita periodično; slanje promena klijentu (SignalR) ne postoji.

## Testovi

```bash
dotnet test tests/ScadaLattice.TagTests --filter "FullyQualifiedName~Storage"
```

Postgres testovi koriste Testcontainers i traže pokrenut Docker. Bez Dockera: `--filter "FullyQualifiedName!~Storage.Postgres"`.
