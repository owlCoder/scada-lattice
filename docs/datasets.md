# Uvoz i reprodukcija CSV skupa podataka

Deo SC-11. Pokriva uvoz CSV fajla kao skupa podataka (dataset) projekta: čitanje i proveru redova, mapiranje kolona na tagove, registraciju tagova, čuvanje fajla i podataka o skupu, i izveštaj o uvozu. Pokriva i reprodukciju sačuvanog skupa kao očitavanja tagova (stanja, brzina, segment, STALE) i testove prihvatanja koji povezuju oba dela.

## Gde je kod

| Šta | Mesto |
| --- | --- |
| model (`Dataset`, `DatasetRow`, `ColumnMapping`, `RowIssue`), pravila vremena, mapiranje, pretvaranje vrednosti, izuzeci, port repozitorijuma | `backend/ScadaLattice.Domain/Datasets/` |
| reprodukcija: stanja i prelazi (`ReplayState`, `ReplayCommand`, `ReplayTransitions`), vreme (`ReplayClock`), `ReplaySegment`, `ReplaySpeed` | `backend/ScadaLattice.Domain/Datasets/` |
| uvoz (`ImportDatasetHandler`), portovi za čitanje i čuvanje fajla, registracija tagova (`DatasetTagRegistrar`) | `backend/ScadaLattice.Application/Datasets/` |
| reprodukcija (`DatasetReplay`) i port prijemnika očitavanja (`IDatasetReadingSink`) | `backend/ScadaLattice.Application/Datasets/` |
| čitač CSV-a, čuvanje fajla na disku, memorijski repozitorijum, registracija servisa | `backend/ScadaLattice.Infrastructure/Datasets/` |
| JSON šema mapiranja i primer | `contracts/dataset-mapping/` |
| testovi i test fajlovi | `tests/ScadaLattice.DatasetTests/` |

## Tok uvoza

`ImportDatasetHandler` prati isti obrazac kao registracija simulatora (SC-02): sve proveri pre prvog trajnog upisa, a onda sve upiše u jednoj jedinici rada (`IUnitOfWork`), sve ili ništa.

1. Iz mapiranja uzima kolonu za vreme; mora postojati tačno jedna (`TIMESTAMP_COLUMN_REQUIRED`).
2. Projekat mora postojati (`PROJECT_NOT_FOUND`).
3. Fajl se privremeno upisuje i pri tome se računa SHA-256.
4. Privremeni fajl se čita (`IDatasetRowReader`). Fajl koji uopšte nije skup podataka odbija se (`DATASET_FORMAT_INVALID`).
5. Mapiranje se proverava nad zaglavljem fajla (`DatasetMapping.Create`). Greške odbijaju uvoz (`DATASET_MAPPING_INVALID`), a upozorenja idu u izveštaj.
6. Fajl bez ijednog ispravnog reda odbija se (`DATASET_EMPTY`).
7. U jedinici rada: beleži se promena konfiguracije projekta, registruju se tagovi, čuva se `Dataset` i, poslednje, fajl prelazi na stalno mesto.
8. Vraća se ID skupa, nova verzija konfiguracije projekta i izveštaj.

Ako bilo koji korak padne, jedinica rada vraća tagove i skupove na staro, a privremeni fajl se briše. Posle neuspelog uvoza ne ostaje ni skup, ni tagovi, ni fajl, a verzija konfiguracije projekta je ista.

## Format CSV-a

- Prvi red je zaglavlje. Nazivi kolona su jedinstveni; poređenje je ordinalno (`level` i `Level` su različite kolone).
- Broj reda je broj linije u fajlu: zaglavlje je red 1, prvi red podataka je red 2.
- Vreme je ISO 8601, sa `T` ili razmakom između datuma i vremena, sa `Z`, sa pomerajem (`+01:00`) ili bez zone. Vreme bez zone smatra se UTC-om. Sve se čuva u UTC-u.
- Vreme reda ne sme biti manje od vremena prethodnog prihvaćenog reda. Isto vreme je dozvoljeno.

Čitač prijavljuje samo probleme celog reda. Takav red se preskače i ulazi u izveštaj sa brojem reda (AT-SC-09):

| `RowIssueKind` | Kada |
| --- | --- |
| `InvalidTimestamp` | vreme ne može da se pročita |
| `OutOfOrder` | vreme je manje od vremena prethodnog prihvaćenog reda |
| `ColumnCountMismatch` | broj vrednosti u redu nije isti kao broj kolona u zaglavlju |

Prazna ćelija, tekst koji nije broj i vrednost van opsega nisu problem reda. Vrednosti ostaju tekst, a kvalitet im se određuje pri pretvaranju (vidi ispod).

## Mapiranje kolona

Svaka kolona dobija ulogu: `timestamp` (vreme reda), `value` (postaje tag) ili `label` (oznaka napada, nikad ne postaje tag). Format je opisan JSON šemom `contracts/dataset-mapping/mapping.schema.json`, sa primerom u `examples/mapping.valid.json`.

| Kod | Vrsta | Kada |
| --- | --- | --- |
| `UNMAPPED_COLUMN` | upozorenje | kolona iz fajla nije mapirana i biće zanemarena |
| `MAPPED_COLUMN_MISSING` | greška | mapirana kolona ne postoji u fajlu |
| `AMBIGUOUS_COLUMN` | greška | fajl ima više kolona sa tim imenom |
| `DUPLICATE_COLUMN_MAPPING` | greška | ista kolona je mapirana dva puta |
| `DUPLICATE_TAG_KEY` | greška | dve kolone imaju isti ključ taga |
| `TIMESTAMP_COLUMN_REQUIRED` | greška | nema kolone za vreme, ili ih ima više |
| `VALUE_COLUMN_REQUIRED` | greška | nema nijedne kolone sa vrednošću |
| `COLUMN_CANNOT_BE_TAG` | greška | kolona za vreme ili oznaku ima polja taga |
| `INVALID_COLUMN_MAPPING` | greška | tip, ključ, jedinica ili opseg ne prolaze pravila taga |

Svaka kolona sa vrednošću postaje tag sa `SourceKind = Csv` i `SourceId` = ID skupa, samo za čitanje. Ključ, tip, jedinica i opseg prate pravila iz `docs/architecture/tag-registry.md`.

Pretvaranje teksta iz ćelije u vrednost taga (`ValueConversion`):

| Ćelija | Rezultat |
| --- | --- |
| prazna | `BAD`, bez vrednosti |
| tekst koji nije broj (ili nije `1`/`0`/`true`/`false` za `boolean`) | `BAD`, bez vrednosti |
| broj van opsega taga | `BAD`, sa vrednošću |
| ostalo | `GOOD` |

## Čuvanje fajla

`LocalDatasetFileStore` drži dva foldera: `staging/` za fajlove uvoza koji je u toku i `datasets/` za sačuvane fajlove, svaki kao `<datasetId>.csv`.

- Heš se računa dok se fajl upisuje, pa se fajl ne čita dva puta.
- Na stalno mesto fajl prelazi tek na kraju uspešnog uvoza. Tada dobija atribut samo za čitanje i nikad se ne prepisuje (`DATASET_ALREADY_EXISTS`).
- Sačuvan fajl se otvara samo sa `FileAccess.Read`, pa reprodukcija ne može da ga promeni. `ComputeSha256` ponovo računa heš; isti je pre i posle reprodukcije (test prihvatanja `TheStoredFile_HasTheSameHashBeforeAndAfterAReplay`).
- `Dataset` ne čuva putanju; fajl se otvara po ID-ju skupa. Redovi se ne čuvaju u repozitorijumu, nego se za reprodukciju ponovo čitaju iz fajla.

**Poznato ograničenje:** premeštanje fajla je jedini upis koji jedinica rada ne može da vrati, pa je poslednje. U memoriji to je dovoljno. Kada dođe jedinica rada nad PostgreSQL-om, ostaje mali rizik da je fajl premešten, a da baza ne potvrdi transakciju; tada bi na disku ostao fajl bez skupa.

## Izveštaj i greške

Uspešan uvoz vraća `ImportDatasetResult`: ID skupa, novu verziju konfiguracije projekta i `ImportDatasetReport`.

| Polje izveštaja | Sadržaj |
| --- | --- |
| `ValidRowCount` | broj uvezenih redova |
| `SkippedRowCount` | broj preskočenih redova; red sa više problema broji se jednom |
| `RowIssues` | zašto je svaki red preskočen, sa brojem reda |
| `MappingWarnings` | upozorenja mapiranja, npr. nemapirane kolone |
| `Sha256` | heš sačuvanog fajla |

Neuspešan uvoz baca izuzetak sa kodom:

| Kod | Izuzetak | Kada |
| --- | --- | --- |
| `PROJECT_NOT_FOUND` | `ProjectNotFoundException` | projekat ne postoji |
| `DATASET_FORMAT_INVALID` | `DatasetFormatException` | nema zaglavlja, dve kolone sa istim imenom, nema kolone za vreme |
| `DATASET_MAPPING_INVALID` | `DatasetMappingException` | mapiranje ima greške; `Errors` ih nosi sve |
| `DATASET_EMPTY` | `DatasetEmptyException` | nijedan red nije ispravan; `RowIssues` kaže zašto |
| `DATASET_ALREADY_EXISTS` | `DuplicateDatasetException` | skup sa istim ID-jem već postoji |

`ApiExceptionMapper` ove greške vraća kao 422 sa kodom i listom problema (vidi [REST API](#rest-api)).

## Registracija servisa

```csharp
services
    .AddInMemoryProjectRepository()
    .AddInMemoryTagRegistry()
    .AddInMemoryDatasetRepository()
    .AddDatasetImport(storageRoot);
```

`AddInMemoryDatasetRepository` registruje memorijski repozitorijum; njegov store učestvuje u jedinici rada kao i store tagova. `AddDatasetImport` registruje čitač, čuvanje fajla u folderu `storageRoot`, `DatasetTagRegistrar` i `ImportDatasetHandler`. Host registruje i `TimeProvider`.

## Reprodukcija

`DatasetReplay` pušta redove jednog segmenta uvezenog skupa kao očitavanja tagova (`TagReading`) i šalje ih u `IDatasetReadingSink`. Izvorni fajl se samo čita.

### Otvaranje

`DatasetReplay.OpenAsync(dataset, segment, speed, files, reader, tags, sink, timeProvider, staleAfter)` jednom pročita mapiranje i tagove skupa, pa tick posle toga samo objavljuje očitavanja.

- Ako sačuvano mapiranje više ne odgovara kolonama skupa, baca se `DatasetMappingException` (`DATASET_MAPPING_INVALID`).
- Ako mapirana kolona nema svoj tag, baca se `InvalidOperationException`.
- `staleAfter` je rok svežine. Nije obavezan, ali ako je zadat mora biti veći od nule.

### Stanja

| Komanda | Iz stanja | U stanje |
| --- | --- | --- |
| `Start` | `Ready` | `Running` |
| `Pause` | `Running` | `Paused` |
| `Resume` | `Paused` | `Running` |
| `Stop` | `Ready`, `Running`, `Paused` | `Stopped` |
| `Reset` | `Running`, `Paused`, `Stopped`, `Finished` | `Ready` |
| `Finish` (zadaje je sama reprodukcija kad nestane redova) | `Running` | `Finished` |

Svaki drugi prelaz baca `ReplayStateTransitionException` (`REPLAY_STATE_INVALID`), a stanje ostaje isto. `ReplayTransitions.Allows` unapred kaže da li je komanda dozvoljena, pa ekran može da onemogući dugme. `Stopped` (zaustavio korisnik) i `Finished` (redovi su se potrošili) se namerno razlikuju. Završena reprodukcija se ne pokreće sama ponovo, nego tek posle `Reset`.

- **Start** čita fajl i tek onda menja stanje. Ako fajl ne može da se pročita, reprodukcija ostaje u `Ready`, a greška ide pozivaocu.
- **Pause** čuva poziciju. **Resume** pomera početak tako da dostignuto vreme skupa ostane dostignuto, pa pauza ne gubi i ne preskače redove.
- **Reset** vraća na početak segmenta. Sledeći `Start` ponovo čita fajl.
- **Stop** završava reprodukciju. Ono što je objavljeno ostaje objavljeno.

### Vreme, brzina i segment

Reprodukcija nema svoju nit i nikad ne čeka. Pozivalac zove `Tick()`, a sat (`TimeProvider`) određuje koji su redovi došli na red. Tick objavi sve takve redove i vrati njihov broj. Ako reprodukcija nije u `Running`, tick ne radi ništa i vraća 0.

Vreme skupa se računa po formuli `t = t0 + s · (τ − τ0)` (`ReplayClock`):

- `t0` je početak segmenta;
- `τ0` je trenutak pokretanja;
- `s` je faktor brzine.

Računa se u celim tick-ovima, bez `double`, da bi dve reprodukcije dale ista očitavanja do tick-a. `DueAt` zaokružuje naviše, pa nijedan red ne izlazi ranije.

- `ReplaySpeed` dozvoljava samo faktore 1, 10 i 60 (`Real`, `TenTimes`, `SixtyTimes`).
- `ReplaySegment` ima obe granice uključene, obe u UTC-u (`+00:00`). `ReplaySegment.WholeOf(dataset)` je ceo skup, od prvog do poslednjeg reda.

### Očitavanja

Za svaki red koji je došao na red, svaka kolona sa vrednošću daje jedno očitavanje:

| Polje | Vrednost |
| --- | --- |
| `Sequence` | broj reda u fajlu |
| `SimulatedAt` | vreme reda minus početak segmenta |
| `ReceivedAt` | stvarno UTC vreme slanja |
| `Value`, `Quality` | rezultat `ValueConversion`. Ćelija koja ne može da se upotrebi objavljuje se kao `BAD`, ne odbacuje se. |

Kolona sa oznakom napada se nikad ne objavljuje. Red koji čitač odbacuje (loše vreme, van redosleda, pogrešan broj vrednosti) preskače se već pri čitanju, pa ga reprodukcija nikad ne vidi.

### STALE

Kad je zadat `staleAfter`, a nijedan red ne donese novu vrednost taga duže od tog roka, poslednja vrednost se šalje **jednom** sa kvalitetom `Stale`.

- To očitavanje nosi vrednost i `Sequence` tog poslednjeg reda.
- Njegov `SimulatedAt` je trenutak kad je vrednost zastarela, meren od početka segmenta: vreme poslednjeg reda plus rok, minus početak segmenta.
- Poređenje je strogo: vrednost stara tačno koliko je rok još je sveža.
- STALE očitavanja izlaze pre reda koji prekida prazninu, pa redosled ne zavisi od toga koliko su tick-ovi retki (`TheGap_IsReportedWhateverThePaceOfTheTicks`).
- Tag čija je poslednja vrednost bila `BAD` nema šta da ponovi, pa ne šalje STALE.
- Praznina na kraju segmenta se ne prijavljuje: reprodukcija se završava na poslednjem redu.

### Čitanje fajla i niti

- `IDatasetRowReader.ReadRows` čita redove jedan po jedan. Reprodukcija čuva samo redove svog segmenta i prestaje da čita na prvom redu posle kraja segmenta. Uvoz i dalje koristi `Read`, jer mu trebaju svi redovi i problemi. Oba načina prolaze kroz isti `CsvCursor`, pa se red ocenjuje po istim pravilima.
- `Tick` i komande mogu da stižu iz različitih niti, na primer pozadinski servis i API zahtevi, pa svi uzimaju isti `lock`. `State` i `CursorRow` se čitaju bez njega, kao trenutni snimak.

**Još nije urađeno:** aplikacija čuva samo poslednje očitavanje svakog taga (`InMemoryDatasetReadingSink`). Prijemnik koji prosleđuje očitavanja telemetriji i istoriji dolazi sa SC-04 i SC-07.

## REST API

Uvoz i reprodukcija su dostupni preko HTTP-a, pa ih frontend može koristiti. Kontroler je `backend/ScadaLattice.Adapters/Rest/Datasets/DatasetsController.cs`. Pristup se proverava kao za simulatore: korisnik mora biti prijavljen (401) i mora videti projekat; tuđi projekat se prijavljuje kao nepostojeći (404).

| Metoda i putanja | Ulaz | Odgovor |
| --- | --- | --- |
| `POST /api/v1/datasets/import` | `multipart/form-data`: `projectId`, `file` (CSV, najviše 50 MiB), `mapping` (JSON po `contracts/dataset-mapping/mapping.schema.json`) | 201: `datasetId`, `projectConfigVersion`, `report` |
| `GET /api/v1/datasets?projectId=` | | 200: skupovi projekta, najstariji prvi |
| `GET /api/v1/datasets/{datasetId}?projectId=` | | 200: skup sa mapiranjem kolona |
| `POST /api/v1/datasets/{datasetId}/replay/start` | JSON: `projectId`, `speed` (1, 10 ili 60; podrazumevano 1), `from`, `to` (UTC, opciono), `staleAfterSeconds` (opciono) | 200: stanje reprodukcije |
| `POST /api/v1/datasets/{datasetId}/replay/pause?projectId=` | | 200: stanje |
| `POST /api/v1/datasets/{datasetId}/replay/resume?projectId=` | | 200: stanje |
| `POST /api/v1/datasets/{datasetId}/replay/stop?projectId=` | | 200: stanje |
| `POST /api/v1/datasets/{datasetId}/replay/reset?projectId=` | | 200: stanje |
| `GET /api/v1/datasets/{datasetId}/replay?projectId=` | | 200: stanje i poslednje očitavanje svakog taga |

Stanje reprodukcije: `state` (`READY`, `RUNNING`, `PAUSED`, `STOPPED`, `FINISHED`), `speed`, `from`, `to`, `cursorRow` i `latestReadings` (`tagKey`, `value`, `quality`, `sequence`, `simulatedAtSeconds`, `receivedAt`).

- `start` uvek otvara novu reprodukciju sa zadatom brzinom i segmentom. Zaustavljena, završena ili resetovana reprodukcija može ponovo da se pokrene; reprodukcija koja radi ili je pauzirana mora prvo da se zaustavi (409).
- Bez `from` i `to` pušta se ceo skup. Granica koja nedostaje je prvi, odnosno poslednji red skupa.
- Reprodukcije drži `DatasetReplayService` (jedna po skupu), a `DatasetReplayTicker` (pozadinski servis) ih „otkucava“ svakih 100 ms. Interval utiče samo na to koliko brzo red izađe, ne i na to koji redovi izlaze.
- Sve je u memoriji, kao repozitorijum skupova i registar tagova, pa je registrovano samo u InMemory grani `Program.cs` (`AddDatasetApi`). Fajlovi se čuvaju u `Datasets:StorageRoot`, podrazumevano `data/datasets` pored API projekta.

Greške:

| Status | `code` | Kod u `details` | Kada |
| --- | --- | --- | --- |
| 400 | `VALIDATION_ERROR` | `reasonCode: DATASET_REQUEST_INVALID`, `field` | nema fajla, mapiranje nije ispravan JSON ili nije verzija 1.0, nepoznata brzina, segment se završava pre početka |
| 404 | `NOT_FOUND` | `domainCode: DATASET_NOT_FOUND` | skup ne postoji ili pripada drugom projektu |
| 404 | `NOT_FOUND` | `domainCode: REPLAY_NOT_STARTED` | komanda ili stanje za skup koji nikad nije pokrenut |
| 409 | `CONFLICT` | `domainCode: REPLAY_STATE_INVALID`, `state`, `command` | komanda koju trenutno stanje ne dozvoljava |
| 413 | `VALIDATION_ERROR` | | zahtev je veći od dozvoljenog |
| 422 | `DOMAIN_RULE` | `domainCode: DATASET_MAPPING_INVALID`, `errors` | mapiranje ne odgovara zaglavlju fajla |
| 422 | `DOMAIN_RULE` | `domainCode: DATASET_EMPTY`, `rowIssues` (prvih 100), `rowIssueCount` | nijedan red nije ispravan |
| 422 | `DOMAIN_RULE` | `domainCode: DATASET_FORMAT_INVALID` | nema zaglavlja, dve kolone sa istim imenom |

Primer uvoza iz komandne linije. Kao i za simulatore, korisnika daje autentifikacija iz SC-12; dok ona nije povezana, zahtev bez identiteta dobija 401.

```bash
curl -X POST http://localhost:5000/api/v1/datasets/import \
  -F projectId=<projectId> \
  -F file=@tests/ScadaLattice.DatasetTests/TestData/valid.csv \
  -F mapping=@contracts/dataset-mapping/examples/mapping.valid.json
```

## HAI segment za testove

`tests/ScadaLattice.DatasetTests/TestData/hai-segment.csv` je isečak javnog skupa HAI (HIL-based Augmented ICS Security Dataset), [github.com/icsdataset/hai](https://github.com/icsdataset/hai), licenca [CC BY-SA 4.0](https://creativecommons.org/licenses/by-sa/4.0/).

| Šta | Vrednost |
| --- | --- |
| verzija i fajl | HAI 21.03, `hai-21.03/test1.csv.gz` (commit `2a814ce`) |
| redovi | linije 2063–2362 raspakovanog fajla: 300 redova, 2020-07-07 od 15:34:21 do 15:39:20 |
| kolone | `time`, `P1_FT01` (protok), `P1_LIT01` (nivo), `P1_PIT01` (pritisak), `P1_TIT01` (temperatura), `attack` |
| napad | prvi napad u fajlu, na procesu P1: `attack = 1` od 15:35:11 do 15:38:22 (192 reda), sa 50 redova normalnog rada pre i 58 posle |

Vrednosti nisu menjane, izabrane su samo kolone i redovi. Verzija 21.03 je izabrana jer su fajlovi novijih verzija u Git LFS-u. Ponovno izdvajanje:

```bash
git clone --depth 1 https://github.com/icsdataset/hai.git
zcat hai/hai-21.03/test1.csv.gz | python3 -c "
import csv, sys
rows = list(csv.reader(sys.stdin))
cols = ['time', 'P1_FT01', 'P1_LIT01', 'P1_PIT01', 'P1_TIT01', 'attack']
idx = [rows[0].index(c) for c in cols]
out = csv.writer(sys.stdout, lineterminator='\n')
out.writerow(cols)
for row in rows[2062:2362]:
    out.writerow([row[i] for i in idx])
" > hai-segment.csv
```

## Testovi

```bash
dotnet test tests/ScadaLattice.DatasetTests
```

Ceo `.sln` traži PostgreSQL zbog `ScadaLattice.ProjectTests`; testovi skupova podataka ga ne traže.

### Testovi prihvatanja

`tests/ScadaLattice.DatasetTests/Acceptance/DatasetAcceptanceTests.cs` prolazi kroz pravi uvoz i pravu reprodukciju sačuvanog fajla. Sat pomera test (`MovableTimeProvider`), a očitavanja hvata `RecordingReadingSink`.

| Kriterijum | Test |
| --- | --- |
| AT-SC-09: greška reda je navedena | `ImportDatasetHandlerTests.InvalidTimestamp_IsReported_AndTheRowIsNotImported`: izveštaj navodi red 3 kao `InvalidTimestamp` |
| AT-SC-09: nevažeći podatak ne prepisuje tag | `AT_SC_09_ARowWithABadTimestamp_NeverOverwritesTheTagValue`: tag ide pravo sa vrednosti reda 2 na vrednost reda 4 |
| fajl je isti pre i posle reprodukcije | `TheStoredFile_HasTheSameHashBeforeAndAfterAReplay` |
| ceo tok, od CSV fajla do očitavanja u prijemniku, na HAI segmentu | `HaiSegment_GoesFromTheCsvFileToTagReadingsInTheSink`: 300 redova × 4 taga, sve `GOOD`, kolona `attack` ne postaje tag |
| dve reprodukcije istog segmenta daju ista očitavanja (NF-SC-04) | `DatasetReplayTests.TwoReplaysOfOneSegment_PublishTheSameReadings` |

### HTTP testovi

`tests/ScadaLattice.DatasetTests/Http/DatasetsHttpTests.cs` pokreće pravi HTTP host sa istom registracijom kao `Program.cs` i proverava uvoz (forma, mapiranje, izveštaj, greške, pristup) i reprodukciju preko API-ja: ceo skup do `FINISHED` sa istim hešom fajla, prelaze stanja (pauza, nastavak, zaustavljanje, ponovno pokretanje, 409) i greške 400 i 404.