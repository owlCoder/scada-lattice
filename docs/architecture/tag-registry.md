# Model tagova i registar signala

Deo SC-04, član 1. Pokriva tipizirani tag (entitet 4.1 `TagDefinition`), očitavanje (`TagReading`), identitet signala, registar definicija i sekciju `"tags"` za izvoz, uvoz i kopiranje projekta.

Ovaj deo ne prima telemetriju, ne računa kvalitet i ne čuva očitavanja. To rade članovi 2, 3 i 4 nad tipovima opisanim ovde.

## Gde je kod

| Šta | Mesto |
| --- | --- |
| model, pravila, portovi, izuzeci | `backend/ScadaLattice.Domain/Tags/` |
| memorijski registar i registracija servisa | `backend/ScadaLattice.Infrastructure/TagRegistry/` |
| sekcija `"tags"` (`TagsConfigSection`) i njen format | `backend/ScadaLattice.Application/Tags/` |
| testovi i zajednički primeri | `tests/ScadaLattice.TagTests/` |

Domen ne referencira bazu, HTTP ni ORM.

## Identitet taga

Tag ima dva identiteta i oba su trajna:

| Identitet | Oblik | Ko ga koristi |
| --- | --- | --- |
| `Id` | `Guid` | HMI vezivanje, istorija, alarmi, izvoz i uvoz (`IIdMap.Map("tag", id)`) |
| prirodni ključ | (`ProjectId`, `SourceId`, `Key`) | prijem telemetrije, koja šalje tekstualni `tagId` |

`Key` je tekstualni `tagId` iz manifesta i telemetrije (`level`, `pump.enabled`). Jedinstven je unutar jednog izvora. Dve instance istog modela, ili simulator i CSV skup, mogu imati isti `Key` bez mešanja (AT-SC-01).

Izvor (atribut „source” iz 4.1) čine `SourceKind` i `SourceId`:

| `SourceKind` | `SourceId` |
| --- | --- |
| `Simulator` | ID instance simulatora (SC-02) |
| `Csv` | ID uvezenog CSV skupa, nezavisnog izvora bez instance (SC-11) |

Jedan `SourceId` u projektu ima samo jednu vrstu. Prijem telemetrije jednom prevede (`ProjectId`, `SourceId`, `Key`) u `Id` preko `ITagLookup.FindAsync`. Od tada očitavanje, istorija i HMI koriste isti `Id`.

## Tipovi

| Tip | Sadržaj |
| --- | --- |
| `TagDefinition` | `Id`, `ProjectId`, `SourceKind`, `SourceId`, `Key`, `DataType`, `Access`, `Unit`, `Range`. Nepromenljiv. |
| `TagRange` | `DataType`, `Min`, `Max` kao `TagValue` tipa taga (svaka granica opciona, obe uključene), `Contains(TagValue)`. Integer granice se porede tačno, kao `long`. |
| `TagValue` | tipizirana vrednost: `Float(double)`, `Integer(long)`, `Boolean(bool)`; `AsFloat/AsInteger/AsBoolean`. Integer nikad ne prolazi kroz `double`. |
| `TagReading` | `TagId`, `ProjectId`, `SourceKind`, `SourceId` (prepisani iz taga), `Value`, `Quality`, `Sequence`, `SimulatedAt`, `ReceivedAt`. Nepromenljiv. |
| `TagDataType` | `Float`, `Integer`, `Boolean` |
| `TagAccess` | `Read`, `ReadWrite` |
| `TagQuality` | `Good`, `Uncertain`, `Bad`, `Stale` |
| `TagSourceKind` | `Simulator`, `Csv` |
| `TagTokens` | tekstualni tokeni: `float`, `integer`, `boolean`; `read`, `readwrite`; `GOOD`, `UNCERTAIN`, `BAD`, `STALE`; `simulator`, `csv`. Osetljivi na velika i mala slova. |

`SimulatedAt` je `TimeSpan` (simulaciono vreme, `simulatedAtSeconds`), a `ReceivedAt` je `DateTimeOffset` u UTC-u. Različiti tipovi sprečavaju mešanje dva vremena (8.2).

## Pravila

1. `Key`: 1 do 64 znaka, prvi je ASCII slovo, zatim ASCII slova, cifre, `.`, `_`, `-`. Ne skraćuje se. Poređenje je ordinalno, pa su `level` i `Level` različiti tagovi.
2. `Id`, `ProjectId` i `SourceId` nisu prazni `Guid`.
3. `Unit` je opciona, posle skraćivanja do 16 znakova i bez kontrolnih znakova. Prazna jedinica znači da je nema.
4. `Min` i `Max` važe samo za `Float` i `Integer` i imaju tip taga: `TagValue.Float` za `Float`, `TagValue.Integer` za `Integer`. `Min < Max` kada postoje oba.
5. `Boolean` tag nema jedinicu ni opseg. Ako su zadati, definicija se odbija.
6. `TagValue.Float` odbija NaN i beskonačnost. Između tipova nema implicitne konverzije: `Integer(50)` nije vrednost `Float` taga.
7. `TagReading`: tip vrednosti mora biti isti kao tip taga. Vrednost sme da nedostaje samo uz `Bad`. `Sequence >= 0`, `SimulatedAt >= 0`, `ReceivedAt` mora imati pomeraj `+00:00`.
8. Vrednost van opsega taga dozvoljena je samo uz `Bad`. `Good`, `Uncertain` ili `Stale` van opsega `TagReading.Create` odbija sa `InvalidTagReadingException`. Da li se takva poruka odbija ili prima kao `BAD` (SC-S5) odlučuje prijem telemetrije, ali van opsega nikad ne može biti sačuvana kao važeća vrednost.

## Portovi

`ITagLookup` služi za čitanje i koriste ga ostali moduli. `ITagRegistry : ITagLookup` dodaje upis.

| Operacija | Ponašanje |
| --- | --- |
| `GetAsync(projectId, tagId)` | tag ili `null` |
| `FindAsync(projectId, sourceId, key)` | tag ili `null`; neispravan ključ baca `InvalidTagKeyException` |
| `ListAsync(projectId, sourceId?)` | tagovi projekta ili jednog izvora, redom po `SourceId`, pa po `Key` |
| `AddAsync(tags)` | sve ili ništa; ponovljen `Id`, ponovljen ključ u izvoru ili izvor sa dve vrste odbijaju ceo paket, bilo da je sukob unutar paketa ili sa sačuvanim tagovima |
| `RemoveSourceAsync(projectId, sourceId)` | uklanja sve tagove izvora i vraća njihov broj; ponovni poziv vraća 0 |

Svaki upit je ograničen na projekat. Tag drugog projekta ponaša se kao da ne postoji, bez otkrivanja podataka (granica projekta, SC-S4). Prazan `Guid` u bilo kojoj operaciji baca `InvalidTagDefinitionException`, a `Field` imenuje argument (`projectId`, `tagId`, `sourceId`). Tako radi i `InMemoryProjectRepository` kod SC-01.

Definicije se ne menjaju: izmena znači uklanjanje i ponovno dodavanje. Dodavanje i uklanjanje tagova menja konfiguraciju projekta. Pozivalac zato u istom `IUnitOfWork` poziva i `IProjectLookup.RecordConfigurationChangeAsync`, kao što to radi SC-01.

## Izuzeci

Svi nasleđuju `TagException` i imaju stabilan `Code`. Poruke ne sadrže poslate vrednosti.

| Izuzetak | `Code` | Predlog za SC-01 mapiranje |
| --- | --- | --- |
| `InvalidTagKeyException` | `TAG_KEY_INVALID` | 400 `VALIDATION_ERROR` |
| `InvalidTagDefinitionException` (`Field`) | `TAG_DEFINITION_INVALID` | 400 `VALIDATION_ERROR`, detalj po polju |
| `InvalidTagValueException` | `TAG_VALUE_INVALID` | 400 `VALIDATION_ERROR` |
| `TagValueTypeMismatchException` (`Expected`, `Actual`) | `TAG_VALUE_TYPE_MISMATCH` | 400 `VALIDATION_ERROR` |
| `InvalidTagReadingException` | `TAG_READING_INVALID` | 400 `VALIDATION_ERROR` |
| `DuplicateTagException` | `DUPLICATE_TAG` | 409 `CONFLICT` |
| `TagSourceKindConflictException` | `TAG_SOURCE_KIND_CONFLICT` | 409 `CONFLICT` |
| `TagNotFoundException` | `TAG_NOT_FOUND` | 404 `NOT_FOUND`, i za tag tuđeg projekta |

Registar vraća `null` umesto `TagNotFoundException`. Izuzetak bacaju slučajevi korišćenja i prijem telemetrije.

## Memorijska implementacija i transakcija

`InMemoryTagStore` čuva definicije u dva rečnika: po `Id` i po prirodnom ključu. Traženje po ključu je O(1), što važi i za 100 tagova u sekundi (NF-SC-02). Prodavnica implementira `IInMemoryTransactionParticipant` iz SC-01. Neuspeli uvoz ili kopiranje u `InMemoryUnitOfWork` zato vraća i tagove, ne samo projekat.

```csharp
// Samo InMemory grana (Development), uz AddInMemoryProjectRepository.
services.AddInMemoryProjectRepository();
services.AddInMemoryTagRegistry();   // ITagRegistry i ITagLookup (ista instanca), učesnik u transakciji
services.AddTagsConfigSection();     // sekcija "tags"; posle sekcije instanci, pre sekcije ekrana
```

**Obe registracije važe samo za InMemory granu.** Postgres registar tagova još ne postoji i čeka člana 4. Uz Postgres skladište projekata memorijski tagovi ne bi ušli u transakciju baze, pa bi neuspeli uvoz ili kopiranje ostavio tagove. Postgres grana zato za sada ne registruje ni registar ni sekciju.

`AddTagsConfigSection` baca `InvalidOperationException` ako `ITagRegistry` nije registrovan pre nje. Dvostruki poziv nema efekta.

Registracija još nije u `Program.cs`, da ne bude konflikta sa granom `sc01`.

## Sekcija `"tags"` (izvoz, uvoz, kopiranje)

`TagsConfigSection` implementira `IProjectConfigSection` iz SC-01 (`docs/contracts/project-export.md`). Prenosi **samo definicije tagova**. Telemetrija, očitavanja i redovi CSV skupova nikad nisu deo sekcije.

JSON Schema 2020-12 podataka sekcije je `contracts/project-export/sections/tags.schema.json`, a validan primer je `contracts/project-export/sections/examples/tags.valid.json`. Šema ne može da izrazi sva pravila (jedinstvenost ključa u izvoru, jednu vrstu po izvoru, `min < max`, dužinu jedinice posle skraćivanja), pa je čitač platforme merodavan. `TagsSectionContractTests` drže šemu i primer usklađenim sa kodom.

### Format, `name: "tags"`, `version: "1.0"`

```json
{
  "tags": [
    {
      "id": "3f0c8a1e-6b1d-4c4e-9a51-0f2b7d1e9c10",
      "sourceKind": "simulator",
      "sourceId": "a1a1a1a1-0000-4000-8000-00000000000a",
      "key": "level",
      "type": "float",
      "access": "read",
      "unit": "%",
      "min": 0,
      "max": 100
    }
  ]
}
```

| Polje | Obavezno | Sadržaj |
| --- | --- | --- |
| `id` | da | `TagId`, Guid u obliku `xxxxxxxx-xxxx-xxxx-xxxx-xxxxxxxxxxxx` |
| `sourceKind` | da | `simulator` ili `csv` |
| `sourceId` | da | Guid izvora, isti oblik |
| `key` | da | ključ po `TagKeyRules` |
| `type` | da | `float`, `integer` ili `boolean` |
| `access` | da | `read` ili `readwrite` |
| `unit` | ne | tekst ili `null`; izostavlja se kad ne postoji |
| `min`, `max` | ne | konačan broj ili `null`; za `integer` ceo broj bez razlomka i eksponenta, čitan i pisan tačno kao `long`; izostavljaju se kad ne postoje |

- **`projectId` se ne zapisuje.** Tag dobija odredišni projekat, pa sekcija nikad ne prijavljuje `ProjectReferences`.
- **Izvoz** je sortiran po `sourceId`, pa po `key`. Isti projekat zato uvek daje isti sadržaj sekcije. Checksum fajla nije isti, jer u njega ulazi i `exportedAt`.
- **Čitanje je strogo.** Nepoznato ili ponovljeno polje, pogrešan JSON tip i svako pravilo modela iz odeljka „Pravila” prijavljuju se kao `SectionIssue` sa putanjom (`$.tags[3].unit`). Poruke ne sadrže poslatu vrednost. Polja telemetrije (`value`, `quality`, `sequence`) su nepoznata polja.
- **U istom fajlu proverava se i:** isti `key` dva puta u istom izvoru (`$.tags[i].key`), isti `sourceId` sa dve vrste (`$.tags[i].sourceKind`) i isti `id` dva puta (`$.tags[i].id`, deklariše se samo jednom).

### Šta sekcija prijavljuje

| `SectionManifest` | Sadržaj |
| --- | --- |
| `DeclaredIds` | `("tag", id)` za svaki ispravan tag, Id u obliku `"D"` malim slovima |
| `References` | prazno, vidi „Izvor” |
| `ProjectReferences` | prazno |
| `Issues` | greške sadržaja; bilo koja odbija ceo uvoz (`SECTION_INVALID`) |

`Describe` ne čita i ne upisuje registar. Sve što bi `ImportAsync` odbio, `Describe` unapred prijavljuje kao `Issue`. To je važno jer `ImportProjectHandler` izuzetke tagova ne prepoznaje kao odbijanje, pa bi završili kao 500.

### Uvoz

- Svaki tag dobija `idMap.Map("tag", id)`, a izvor dobija `idMap.Map("instance", sourceId)` za simulator, odnosno `idMap.Map("dataset", sourceId)` za CSV. `Key` i ostali atributi ostaju isti, pa telemetrija nove instance pronalazi novi tag po istom ključu.
- Svi tagovi se upisuju jednim `ITagRegistry.AddAsync`, dakle sve ili ništa.
- Sekcija **ne otvara transakciju.** Radi u transakciji pozivaoca. U memoriji je `InMemoryTagStore` učesnik u `InMemoryUnitOfWork`, pa neuspeli uvoz ili kopiranje vraća i tagove. Buduća Postgres implementacija registra ulazi u istu transakciju preko `ProjectDbTransactionAccessor`; sekcija ne zna za skladište.
- Sekcija ne menja `ConfigVersion` ni izvornog ni odredišnog projekta.

### Izvor

Izvor se **mapira preko `IIdMap`, ali se ne prijavljuje kao referenca.** `IdMap` za isti kind i stari Id uvek vraća isti novi Id, bez obzira koja sekcija ga prva zatraži. Kad SC-02 doda sekciju instanci i pozove `Map("instance", stariId)`, dobiće isti Id koji su tagovi već dobili, pa veza ostaje.

Prijava reference `("instance", sourceId)` bi sada oborila svaki uvoz sa `DANGLING_REFERENCE`, jer instance još niko ne deklariše. Kad SC-02 isporuči sekciju, `Describe` dobija `References: ("instance", sourceId)` za simulatorske izvore, a **verzija sekcije raste na `"2.0"`**. Posle toga se fajl sa sekcijom `tags` verzije `"1.0"` odbija greškom verzije: `ProjectTransferService` ga prijavljuje kao `UNKNOWN_SECTION` (422) sa `sectionPath`, pre bilo kakvog upisa. Stari format ne podržavamo, jer smo u razvoju.

**CSV:** tagovi CSV izvora se izvoze i izvor se mapira kroz `"dataset"`. Ekrani i alarmi vezani za te tagove tako ostaju povezani. Sam skup (redovi) se ne prenosi. Dok SC-11 nema sekciju sa opisom skupa, novi projekat ima CSV tagove bez vrednosti.

### Kind-ovi za `IIdMap` i `ConfigReference`

| Kind | Šta | Ko deklariše |
| --- | --- | --- |
| `"tag"` | tag | sekcija `"tags"` (SC-04) |
| `"instance"` | instanca simulatora | sekcija instanci (SC-02) |
| `"dataset"` | CSV skup | sekcija skupova (SC-11), ako je bude |

Id u `ConfigReference` je uvek Guid u obliku `"D"`, malim slovima (`Guid.ToString("D")`). Konstante su `TagsConfigSection.TagKind`, `InstanceKind` i `DatasetKind`.

### Redosled registracije

Sekcije se izvoze i uvoze redom registracije. Provera referenci ne zavisi od redosleda, ali redosled upisa je bitan za strane ključeve u bazi:

```csharp
// SC-02: sekcija instanci
services.AddTagsConfigSection();   // SC-04
// SC-05: sekcija ekrana
```

## Dogovori za druge timove

**SC-02**
1. Kind instance je `"instance"`, a `ConfigReference.Id` je Guid u obliku `"D"`.
2. **Pri uvozu i kopiranju sekcija instanci ne registruje tagove iz manifesta.** Tagove u prenosu daje samo sekcija `"tags"`; inače dolazi do `DuplicateTagException`.
3. Sekcija instanci se registruje pre `"tags"`. Kad postoji, SC-04 dodaje `References ("instance", sourceId)` za simulatorske izvore i podiže verziju sekcije `tags` na `"2.0"`. Fajlovi sa `tags` `"1.0"` se tada odbijaju greškom verzije.
4. Brisanje instance poziva `ITagRegistry.RemoveSourceAsync`.

**SC-05**
1. Ekran upućuje na tag kao `References ("tag", tagId)` i mapira ga preko `idMap.Map("tag", stariId)`.
2. Sekcija ekrana se registruje posle `"tags"`.
3. Vezivanje po paru `instanceId`+`key` koristi isti kind `"instance"`.

**SC-11**
1. Kind skupa je `"dataset"`. Sekcija sa opisom skupa je opciona; bez nje CSV tagovi u kopiji nemaju vrednosti.

## Testovi

```bash
dotnet test tests/ScadaLattice.TagTests
```

- `Domain/`: pravila ključa, definicije, opsega, vrednosti, očitavanja i tokena, bez baze i weba.
- `Registry/TagRegistryContractTests`: ugovor registra. `InMemoryTagRegistryTests` ga pokreće nad memorijom, a buduća Postgres implementacija nasleđuje isti skup (ARH-05).
- `Registry/InMemoryTagTransactionTests` i `TagRegistryRegistrationTests`: vraćanje tagova kroz `InMemoryUnitOfWork` i registracija servisa.
- `Transfer/`: sekcija `"tags"`:
  - izvoz;
  - `Describe` sa svim slučajevima `Issue` i registrom koji baca izuzetak na svaki poziv;
  - uvoz sa novim Id-jevima;
  - round-trip kroz pravi izvozni fajl;
  - vraćanje neuspelog uvoza;
  - kopiranje;
  - pun tok kroz SC-01 handlere (izvoz, uvoz, ponovljen uvoz, kopiranje, neuspelo kopiranje i uvoz);
  - usklađenost šeme i primera iz `contracts/project-export/sections/` sa kodom.

## Za ostale članove SC-04

Svi pišu testove u `tests/ScadaLattice.TagTests`, u svom folderu (`Telemetry/`, `Quality/`, `Storage/`), i koriste `Support/TagExamples`:

- `TagExamples.Level()`, `Flow()` i `PumpEnabled()`: tagovi iz specifikacije. Svi parametri su opcioni (`projectId`, `sourceId`, `sourceKind`, `id`).
- `TagExamples.Tank(sourceId, sourceKind)`: sva tri taga za jedan izvor.
- `TagExamples.ProjectId`, `OtherProjectId`, `InstanceA`, `InstanceB` i `CsvDataset`: fiksni identifikatori.
- `TagExamples.Reading(tag, value, quality, sequence, simulatedAtSeconds, receivedAt)` i `SpecificationLevelReading(level)`, primer iz 7.1.

**Član 2 (prijem telemetrije)**
- Ključ iz poruke prevodi preko `ITagLookup.FindAsync`. Rezultat `null` znači nepostojeći tag (`TagNotFoundException`).
- Token tipa i kvaliteta parsira preko `TagTokens.TryParse*`.
- Vrednost pravi preko `TagValue.Float`, `Integer` ili `Boolean` prema `tag.DataType`. Integer čita kao `long`, ne preko `double`.
- `unit` iz poruke poredi sa `tag.Unit` (ordinalno, posle skraćivanja; poruka bez jedinice odgovara tagu bez jedinice).
- Opseg proverava sa `tag.Range?.Contains(value)`. Vrednost van opsega ili odbija, ili je prima kao `BAD`. `TagReading.Create` je ne prima kao `GOOD`, `UNCERTAIN` ni `STALE`.
- Očitavanje pravi preko `TagReading.Create`.

**Član 3 (kvalitet i redosled)**
- `STALE` se računa iz `ReceivedAt` i roka svežine. Model ga ne postavlja sam.
- Za pravilo redosleda koristi `TagReading.Sequence`.

**Član 4 (čuvanje)**
- Ključ trenutne vrednosti je `TagReading.TagId`.
- Za Postgres očitavanja treba dodati `internal static TagReading Restore(...)` u `Domain/Tags`, po uzoru na `ScadaProject.Restore`, jer `Create` traži `TagDefinition`.
- Za Postgres definicija nasleđuje se `TagRegistryContractTests`.

## Otvorena pitanja

**SC-02 (manifest i telemetrija)**
1. Da li je `instanceId` `Guid`? Model to pretpostavlja; `"tank-01"` bi bio samo naziv za prikaz.
2. Da li SC-02 pri kreiranju instance poziva `ITagRegistry.AddAsync` i `IProjectLookup.RecordConfigurationChangeAsync` u istom `IUnitOfWork`?
3. Polja manifesta: `id` postaje `Key`, `type` je `float`, `integer` ili `boolean`. **Da li treba tip `string`?** `access` je `read` ili `readwrite`; treba li tag samo za upis? Uz to `unit`, `min` i `max`.
4. Telemetrija:
   - `projectId` kao `Guid`;
   - da li se `sequence` broji po instanci ili po tagu;
   - da li `receivedAt` postavlja platforma (preporuka: da);
   - da li simulator sme da pošalje `STALE`.
5. Sekcija instanci i izvoz: vidi „Dogovori za druge timove”.

**SC-05 (vezivanje ekrana)**
1. Vezivanje za `TagId` (`Guid`) preživljava uvoz kroz `IIdMap`. Par `instanceId`+`tagId` iz `screen-01.json` editor prevodi preko `FindAsync`.
2. Provera pre objave: `ITagLookup.GetAsync(projectId, tagId)`. Rezultat `null` znači nevažeći tag, i to pokriva i tag tuđeg projekta.
3. Ko sprečava uklanjanje izvora čije tagove koristi ekran?

**SC-01 (greške i prenos)**
1. `ApiExceptionMapper` ne poznaje `TagException` i vraća 500. Predlog mapiranja je u tabeli izuzetaka.
2. `ApiStatusCodePages` radi samo za `/api/v1/projects`.
3. Kind-ovi `"tag"`, `"instance"` i `"dataset"` su dogovoreni (vidi „Kind-ovi za `IIdMap`”). Ostali, npr. `"screen"`, dodaju se na isti spisak.

**SC-11 (CSV reprodukcija)**
1. Da li CSV skup ima sopstvene tagove (`SourceKind.Csv`), kako ovaj model pretpostavlja, ili upisuje u tagove postojeće instance?
