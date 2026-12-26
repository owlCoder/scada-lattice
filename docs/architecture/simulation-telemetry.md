# Stanje instance i telemetrija simulacije

Deo SC-03. Pokriva kako se stanje registrovane instance menja i čuva tokom životnog ciklusa i simulacije, i šta runtime posle svakog koraka predaje prijemu telemetrije.

Ovaj deo ne računa fiziku (to radi model iz SC-02), ne određuje kvalitet očitavanja i ne čuva istoriju (to rade SC-04 i SC-07).

## Gde je kod

| Šta | Mesto |
| --- | --- |
| uslovni upis stanja (port) | `backend/ScadaLattice.Domain/Simulators/ISimulatorInstanceStateWriter.cs` |
| memorijska implementacija uslovnog upisa | `backend/ScadaLattice.Infrastructure/SimulatorRegistry/InMemorySimulatorInstanceRepository.cs` |
| skladište za lifecycle handler | `backend/ScadaLattice.Infrastructure/SimulatorRegistry/LifecycleInstanceStore.cs` |
| rezultat koraka i port za predaju | `backend/ScadaLattice.Application/Simulators/Lifecycle/SimulationStepOutput.cs`, `ITelemetryPublisher.cs` |
| memorijski publisher (razvoj i testovi) | `backend/ScadaLattice.Infrastructure/SimulationTelemetry/InMemoryTelemetryPublisher.cs` |
| registracija lifecycle servisa | `backend/ScadaLattice.Infrastructure/SimulationRuntime/SimulationLifecycleServiceCollectionExtensions.cs` |
| uključivanje u aplikaciju i pokretanje workera | `backend/ScadaLattice.Adapters/Simulation/` |
| šema i primer poruke koraka | `contracts/telemetry/` |
| testovi | `tests/ScadaLattice.LifecycleTests/Repository/`, `tests/ScadaLattice.LifecycleTests/Telemetry/`, `tests/ScadaLattice.LifecycleTests/Composition/`, `tests/ScadaLattice.LifecycleTests/EndToEnd/` |

## Jedno skladište instanci

Instance postoje na jednom mestu: u skladištu koje puni registracija (SC-02). SC-03 nema svoje tabele i ne pravi paralelno skladište. Menja samo tri polja registrovane instance:

| Polje | Ko ga menja | Kada |
| --- | --- | --- |
| `State` | lifecycle handler; runtime | start, pause, resume, stop, reset; ERROR kad model baci izuzetak |
| `StateVersion` | lifecycle handler; runtime; izvršenje komande (SC-06) | svaka promena stanja i svaka primenjena komanda, za tačno 1 |
| `SimulatedAt` | runtime | posle svakog uspešnog koraka (`AdvanceTime`); reset ga vraća na 0 |

Identitet, projekat, tip simulatora, ime i parametri ostaju kakvi su registrovani. Upis koji bi ih promenio odbija se izuzetkom.

Skladište učestvuje u transakciji registracije, uvoza i brisanja. Kad takva operacija ne uspe, vraća se skup instanci od pre operacije, ali instanca koja je i dalje ista registracija zadržava stanje, verziju i simulirano vreme koje su u međuvremenu upisali lifecycle i runtime. Tako vraćanje nikad ne pomera verziju pokrenute instance unazad.

Istoriju prelaza ne čuvamo posebno. Svaki prelaz beleži audit (SC-09) sa prethodnim i novim stanjem, verzijom, korisnikom i `correlationId`.

## Uslovni upis

`ISimulatorInstanceStateWriter.TryUpdateAsync(instance, expectedStateVersion)` zamenjuje sačuvanu instancu samo kad su ispunjena sva tri uslova:

- instanca sa tim ID-jem postoji;
- pripada istom projektu;
- njena sačuvana verzija je jednaka očekivanoj.

Inače vraća `false` i ništa ne menja. Provera i upis su jedan nedeljiv korak, pa od dva pisca koji su pročitali istu verziju uspeva tačno jedan.

Nova verzija se ne proverava, iz dva razloga:

| Upis | Nova verzija |
| --- | --- |
| lifecycle operacija, primenjena komanda, ERROR | očekivana + 1 |
| korak simulacije (`AdvanceTime`) | ista kao očekivana; vreme nije promena stanja, pa klijentu ne zastareva verzija svake sekunde |
| vraćanje prethodnog stanja kad runtime ne uspe | niža od sačuvane |

Uslovni upis je poseban port, a ne nova metoda u `ISimulatorInstanceRepository`. Tako postojeće implementacije tog interfejsa (uključujući test dvojnike drugih modula) ostaju nepromenjene. Memorijsko skladište implementira oba interfejsa nad istim podacima. U DI oba interfejsa moraju da vode do istog objekta.

Postgres verzija ide u tabelu instanci koju pravi SC-02, kao jedan upit:

```sql
UPDATE simulator_instances
SET state = @state, state_version = @newVersion, simulated_at = @simulatedAt
WHERE id = @id AND project_id = @projectId AND state_version = @expectedVersion;
```

Jedan promenjen red znači uspeh, a nula redova `false`.

## Sačuvano i živo stanje

Runtime u memoriji drži živi model instance (npr. trenutnu zapreminu rezervoara). Skladište je izvor istine za stanje, verziju i simulirano vreme:

- takt radi korak samo kad je sačuvano stanje RUNNING;
- posle uspešnog koraka runtime upisuje novo vreme, pa pauza i odgovor API-ja vide tačno simulirano vreme;
- kad model baci izuzetak, runtime upisuje ERROR, pa ga API i audit vide.

Posle restarta backend-a memorijsko skladište je prazno, a sa njim i instance. Kad instance budu u Postgres-u, instanca zapisana kao RUNNING ili PAUSED neće imati živi model. Predlog je da se pri pokretanju prebaci u STOPPED, uz audit, pa da je korisnik resetuje.

## Poruka koraka

Posle svakog uspešnog koraka runtime predaje jedan `SimulationStepOutput` kroz `ITelemetryPublisher`. Šema je `contracts/telemetry/simulation-step.schema.json`, a primer `contracts/telemetry/examples/simulation-step.valid.json` (rezervoar posle 20 koraka od 1 s, AT-SC-03).

| Polje u JSON-u | `SimulationStepOutput` | Pravilo |
| --- | --- | --- |
| `schemaVersion` | — | `"1.0"`, samo u JSON obliku |
| `projectId` | `ProjectId` | projekat instance |
| `instanceId` | `InstanceId` | izvor telemetrije |
| `sequence` | `Sequence` | od 1, raste za 1 po uspešnom koraku jedne instance, ne vraća se na 0 pri reset-u |
| `simulatedAtSeconds` | `SimulatedAt` | simulirano vreme posle koraka |
| `samples[].tagId`, `samples[].value` | `Samples` (`TagSample`) | tačno ono što je vratio `Step`; `tagId` je ključ iz manifesta |

Prijem od jednog koraka pravi po jedno očitavanje za svaki uzorak (poruka iz specifikacije, poglavlje 7.1) i dodaje:

- `quality` (GOOD za uzorak iz koraka);
- `unit` iz definicije taga;
- `receivedAt`, stvarno UTC vreme prijema.

Za SC-07 isti podaci prelaze u `TelemetryBatch.FromStep(projectId, instanceId, sequence, simulatedAt, samples)`.

## Pravila predaje

| Pravilo | Zašto |
| --- | --- |
| Objavljuje se samo uspešan korak instance u stanju RUNNING; PAUSED, STOPPED, READY i ERROR ne objavljuju ništa | pauza zaustavlja rast simulacionog vremena; SC-04 očekuje da pauzirana instanca ćuti |
| `sequence` se ne vraća na 0 pri reset-u | SC-07 odbacuje očitavanje sa istim parom (tag, `sequence`) kao duplikat, a SC-04 odbacuje manji `sequence` kao zastareo |
| Redosled je očuvan po instanci | jedna petlja runtime-a obrađuje korake jedne instance redom |
| Objava ide van gate-a instance | čekanje na red prijema ne blokira pauzu, stop ni komande nad istom instancom |
| Korak izračunat neposredno pre pauze može da stigne posle odgovora na pauzu | pripada periodu RUNNING; prijem ga razlikuje po `sequence` i `simulatedAtSeconds` |
| Greška objave se loguje; simulacija se nastavlja, a stanje instance se ne menja | nedostupan prijem ne sme da zaustavi proces ni da promeni lifecycle |
| Uzorci se ne menjaju, ne dopunjuju i ne filtriraju | kvalitet i mapiranje na tagove pripadaju prijemu |

## Uključivanje u aplikaciju

Lifecycle se uključuje jednom linijom, posle registracije skladišta instanci:

```csharp
builder.Services.AddInMemorySimulatorRegistry();
builder.Services.AddSimulatorLifecycle(builder.Configuration, builder.Environment);
```

| Ključ | Podrazumevano | Značenje |
| --- | --- | --- |
| `Simulation:StepSeconds` | `1` | simulirano vreme jednog koraka, u sekundama |
| `Simulation:TickIntervalMilliseconds` | `1000` | stvarno vreme između dva koraka, u milisekundama |

Vrednost koja nije pozitivan broj zaustavlja pokretanje aplikacije, a poruka greške navodi ključ. Worker se pokreće i zaustavlja zajedno sa aplikacijom.

Privremena autorizacija, koja dozvoljava sve, i memorijski audit lifecycle operacija registruju se samo u okruženju Development. Van njega moraju biti registrovani pravi adapteri; bez adaptera za audit aplikacija ne startuje, a bez adaptera za autorizaciju lifecycle zahtevi ne prolaze.

## Otvoreno

- Brojač `sequence` je u memoriji. Posle restarta backend-a kreće ponovo od 1, a SC-07 bi takva očitavanja odbacio kao duplikate već sačuvanih. Rešenje se dogovara sa SC-07 (npr. nastavak od poslednjeg sačuvanog `sequence` instance).
- Tabela instanci u Postgres-u i njena migracija: dogovor sa SC-02.
