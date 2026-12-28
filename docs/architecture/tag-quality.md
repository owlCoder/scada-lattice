# Kvalitet i redosled očitavanja

Deo SC-04, član 3. Pokriva pravilo redosleda (4.3), trenutnu vrednost taga, kvalitet `STALE` (6.1, 6.2, SC-S2, AT-SC-07) i zamrznut senzor (6.3, SC-10).

Ovaj deo ne prima telemetriju (član 2) i ne čuva istoriju niti trenutne vrednosti u bazi (član 4). Radi nad `TagReading` i `TagQuality` iz `tag-registry.md`.

## Gde je kod

| Šta | Mesto |
| --- | --- |
| pravila, trenutna vrednost, port | `backend/ScadaLattice.Domain/Tags/Quality/` |
| pozadinska provera i njena podešavanja | `backend/ScadaLattice.Application/Tags/Quality/` |
| memorijska trenutna vrednost | `backend/ScadaLattice.Infrastructure/CurrentTagValues/` |
| testovi | `tests/ScadaLattice.TagTests/Quality/` |

## Pravilo redosleda

`ReadingOrderRule.Decide(current, incoming)` poredi `Sequence` novog očitavanja sa trenutnim očitavanjem istog taga:

| Ishod | Kada | Šta se dešava |
| --- | --- | --- |
| `Current` | taga još nema ili je `Sequence` veći | očitavanje postaje trenutna vrednost |
| `HistoryOnly` | `Sequence` je manji | zakasnelo; ide samo u istoriju i ne menja trenutnu vrednost |
| `Duplicate` | `Sequence` je isti | ponovljena poruka; ništa se ne menja |

Očitavanja različitih tagova se ne porede (`ArgumentException`).

## Trenutna vrednost

`CurrentTagValue` ima četiri dela:

| Svojstvo | Sadržaj |
| --- | --- |
| `Reading` | očitavanje koje je pobedilo po pravilu redosleda, sa svojim kvalitetom |
| `Quality` | kvalitet za prikaz: kvalitet očitavanja ili `STALE` |
| `MeasuredAt` | stvarno UTC vreme kada je platforma **prvi put** primila ovo merenje |
| `LastReliable` | poslednja `GOOD` vrednost i vreme njenog merenja, ili `null` ako je još nije bilo |

Pravi se samo preko tri metode, pa kvalitet ne može biti ništa osim kvaliteta očitavanja ili `STALE`:

- `CurrentTagValue.Of(reading, previous)`: novo merenje; `MeasuredAt = reading.ReceivedAt`. Od prethodne vrednosti preuzima samo `LastReliable`.
- `current.Repeat(reading)`: nova poruka koja ponavlja staro merenje; `MeasuredAt` ostaje isti, a vrednost koja je već `STALE` ostaje `STALE`.
- `current.AsStale()`: ista vrednost, prikazana kao `STALE`; `Reading` i njegov kvalitet ostaju sačuvani.

### Poslednja pouzdana vrednost (SC-S5)

`BAD` ili `UNCERTAIN` očitavanje odmah postaje trenutna vrednost, da bi se problem video, ali ne prepisuje `LastReliable`. Primer: posle `52.5 GOOD` stiže `250` za opseg 0–100.

| | pre | posle |
| --- | --- | --- |
| `Reading.Value` | 52.5 | 250 |
| `Quality` | `GOOD` | `BAD` |
| `LastReliable` | 52.5 | 52.5, sa starim vremenom merenja |

- Dok je kvalitet `GOOD`, `LastReliable` je sama trenutna vrednost.
- `UNCERTAIN` nije pouzdana vrednost, pa je ne menja.
- Zakasnelo `GOOD` očitavanje je ne menja, kao ni trenutnu vrednost. Vidi se u istoriji.
- `STALE` je ne menja. Vrednost koja je bila `GOOD` ostaje zapamćena sa svojim vremenom, pa prikaz može da pokaže koliko je stara.
- Prikaz ne sme da pokaže `LastReliable` kao trenutnu vrednost, nego samo uz kvalitet i vreme.

## Ponovljeno merenje (zamrznut senzor)

`StaleRule.IsFrozen(current, incoming)`: poruka sa većim `Sequence` čije vreme očitavanja (`SimulatedAt`) nije veće od prethodnog očitavanja **istog taga** ponavlja staro merenje.

- Takva poruka postaje trenutna vrednost, ali preko `Repeat`, pa zadržava starost merenja. Zamrznut senzor zato stari kao utihli izvor i posle roka postaje `STALE`, iako poruke stižu. Tako zastarelo očitavanje ne može da se prikaže kao važeći nov podatak (4.3, „Kvalitet telemetrije”).
- Ponavljanje **nije odmah** `STALE`. CSV reprodukcija (SC-11) uzima `SimulatedAt` iz vremena reda, a dva reda mogu imati isto vreme.
- Nepromenjena vrednost sa novijim vremenom nije zamrznuta: rezervoar koji miruje zadržava nivo, a to je važeće novo merenje.
- Porede se samo očitavanja istog taga, pa tag koji se šalje retko nikad ne sudi po bržem tagu.

## STALE

`StaleRule.IsStale(value, now, freshnessLimit)` je pravilo iz 6.2, `reading_age > freshness_limit`:

```text
value.Quality != STALE  &&  now - value.MeasuredAt > freshnessLimit
```

- Granica je stroga: vrednost stara tačno koliko i rok je još sveža.
- `STALE` dobija vrednost bilo kog kvaliteta, pa i `BAD`. AT-SC-07 traži `STALE` kad se simulator odvoji. Kvalitet `BAD` ostaje sačuvan u `Reading.Quality`.
- Novo merenje (`Of`) briše `STALE`. Zakasnelo ili ponovljeno očitavanje ga ne briše.

## Port `ICurrentTagValueStore`

| Operacija | Ponašanje |
| --- | --- |
| `GetAsync(projectId, tagId)` | trenutna vrednost ili `null`; tag drugog projekta ponaša se kao da ne postoji |
| `ListAsync()` | sve trenutne vrednosti svih projekata, za pozadinsku proveru |
| `ApplyAsync(reading)` | primeni pravilo redosleda i upiši, **u jednom atomskom koraku**; ponovljeno merenje upisuje preko `Repeat`; vraća `ReadingOrderOutcome` |
| `MarkStaleAsync(projectId, tagId, expectedMeasuredAt)` | označi `STALE` samo ako vrednost i dalje nosi merenje sa tim `MeasuredAt` |

`MarkStaleAsync` poredi `MeasuredAt`, a ne `Sequence`:

- Novo merenje koje stigne tokom provere ima novi `MeasuredAt`, pa ostaje netaknuto.
- Ponavljanje starog merenja ima isti `MeasuredAt`, pa se ipak označi. Zamrznut senzor koji šalje češće nego što traje jedna provera zato ne može da izbegne `STALE`.
- Dva merenja sa istim vremenom prijema su iste starosti, pa je označavanje oba ispravno.

`InMemoryCurrentTagValueStore` drži jedan `lock` oko svake operacije.

## Pozadinska provera (AT-SC-07)

`StaleTagMonitor` je `BackgroundService`. Na svaki interval pročita sve vrednosti i označi one za koje važi `StaleRule.IsStale`. Tako utihli izvor ili zamrznut senzor postaju `STALE` bez ijedne nove poruke.

| `StaleTagOptions` | Podrazumevano | Značenje |
| --- | --- | --- |
| `FreshnessLimit` | 30 s | `freshness_limit` iz 6.2 |
| `CheckInterval` | 5 s | koliko često se proverava; vrednost postaje `STALE` najkasnije `FreshnessLimit + CheckInterval` posle merenja |

- Oba moraju biti pozitivna, inače aplikacija pada pri pokretanju.
- Svaki prolaz uzima `ICurrentTagValueStore` u **svom scope-u**. Zato radi i sa store-om registrovanim kao scoped (`DbContext`), koji se nikad ne drži dok aplikacija radi.
- Neuspeo prolaz se loguje (`LogError`) i ponavlja na sledećem intervalu. To važi i za `OperationCanceledException` iz isteklog upita.
- Pri gašenju aplikacije monitor se tiho završava, šta god prekinuti prolaz bacio.
- `CheckOnceAsync()` je jedan prolaz, za testove.

## Registracija (član 4)

U InMemory grani `Program.cs` registruje skladište, `StaleTagMonitor` i podešavanja iz sekcije `TagQuality`:

```csharp
builder.Services.AddInMemoryCurrentTagValues();
builder.Services.Configure<StaleTagOptions>(builder.Configuration.GetSection("TagQuality"));
```

Bez sekcije važe podrazumevane vrednosti. Rok se menja bez izmene koda, na primer promenljivom okruženja `TagQuality__FreshnessLimit=00:00:10`. Format je `hh:mm:ss`. Sam broj `30` .NET čita kao 30 dana, pa aplikacija sa rokom od jednog dana ili dužim ne može da se pokrene. Registracija za Postgres je opisana u `tag-storage.md`.

Postgres implementacija:

- nasleđuje `CurrentTagValueStoreContractTests`, kao što `InMemoryCurrentTagValueStoreTests` radi nad memorijom;
- čuva `MeasuredAt` kao posebnu kolonu, pored očitavanja i prikazanog kvaliteta;
- `ApplyAsync` radi atomski: provera redosleda i upis u jednoj naredbi ili pod zaključanim redom (`SELECT ... FOR UPDATE`), da starije očitavanje ne prepiše novije kad stignu istovremeno;
- `MarkStaleAsync` je jedan uslovni `UPDATE ... WHERE tag_id = @tagId AND project_id = @projectId AND measured_at = @expectedMeasuredAt`;
- sme biti scoped.

## Dogovori za druge

**Član 2 (prijem telemetrije)**
1. Za svako prihvaćeno očitavanje poziva `ICurrentTagValueStore.ApplyAsync`. Ishod `HistoryOnly` znači samo istorija.
2. `ReceivedAt` postavlja platforma pri prijemu, istim satom (`TimeProvider`) koji koristi monitor.

**SC-03 (životni ciklus instance)**
1. `sequence` mora rasti za svaki tag jedne instance.
2. Pretpostavka je da pauzirana instanca ne šalje poruke (pauza zaustavlja vreme simulacije, SC-03). Ako ih ipak šalje sa istim vremenom simulacije, posle roka postaju `STALE`.

**SC-11 (CSV reprodukcija)**
1. Replay u grani `sc11-marija` šalje poruku `STALE` sa istim `sequence` kao poslednji red, pa je pravilo redosleda tretira kao `Duplicate`. Tag ipak postaje `STALE` preko pozadinske provere.

**SC-06 (interlock)**
1. SC-06 (grana `sc06`) ima svoj port `ICurrentTagValues` i svoj `CurrentTagValue(Value, Quality)`, a veruje samo `GOOD`. Adapter između njihovog porta i `ICurrentTagValueStore` mora da prepiše `CurrentTagValue.Quality`, a **ne** `Reading.Quality`. Inače bi `STALE` vrednost izgledala kao `GOOD`.

## Poznata ograničenja

1. **Reset instance.** Kod SC-03 (grana `sc03`) reset vraća vreme simulacije na nulu, a `sequence` nastavlja. Prva poruka posle reseta zato se računa kao ponovljeno merenje, a od druge vrednosti su opet nove. Restart backend-a je drugačiji: tada i `sequence` kreće od početka (vidi `tag-storage.md`, „Poznata ograničenja”).
2. **Vreme simulacije koje ide unazad.** Ako vreme ide 10, 5, pa 8 uz rastući `sequence`, poruka sa vremenom 8 računa se kao novo merenje. To se dešava samo kod već neispravnog izvora.
3. **Zamrznut senzor** se prepoznaje po tome što se vreme očitavanja ne pomera. Senzor koji šalje istu vrednost uz novo vreme nije zamrznut po ovom pravilu (vidi „Ponovljeno merenje”).

## Testovi

```bash
dotnet test tests/ScadaLattice.TagTests --filter "FullyQualifiedName~Quality"
```

- `ReadingOrderRuleTests`: tri ishoda redosleda, novije `BAD` očitavanje koje postaje trenutno i očitavanja različitih tagova.
- `CurrentTagValueTests`: `Of`, `Repeat` i `AsStale`, uključujući `STALE` → `BAD` → `GOOD` ponavljanje.
- `LastReliableValueTests`: šta menja, a šta ne menja poslednju pouzdanu vrednost.
- `StaleRuleTests`: granica roka (29, 30 i 31 s), `BAD` i `UNCERTAIN` postaju `STALE`, starost ponavljanja i četiri slučaja `IsFrozen`.
- `CurrentTagValueStoreContractTests`: ugovor porta. `InMemoryCurrentTagValueStoreTests` ga pokreće nad memorijom, a Postgres implementacija nasleđuje isti skup. Pokriva:
  - redosled, uključujući 100 istovremenih upisa;
  - označavanje `STALE` i proveru `MeasuredAt`;
  - ponovljeno merenje;
  - granicu projekta.
- `StaleTagMonitorTests`, sa `FakeTimeProvider`:
  - utihli izvor i zamrznut senzor koji i dalje šalje;
  - redovi CSV-a sa istim vremenom;
  - `BAD` koji postaje `STALE`;
  - trke sa novim merenjem i ponavljanjem tokom provere;
  - neuspeo prolaz koji se loguje;
  - gašenje aplikacije;
  - registracija kroz DI sa scoped store-om.
