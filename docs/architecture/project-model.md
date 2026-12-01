# Model projekta i pravila verzije

Deo SC-01, član 1. Pokriva čuvanje projekta uz identitet i verziju konfiguracije (entitet 4.1, ARH-05).

Ovaj modul ne kreira REST operacije, ne uvozi i ne izvozi konfiguraciju, i ne zna za korisnike, tagove, ekrane, alarme ni audit. Te stvari rade drugi članovi i drugi timovi preko interfejsa opisanih ovde.

## Gde je kod

Rešenje je već podeljeno na Clean Architecture projekte, pa su isporuke iz podele rada smeštene ovako:

| Podela rada | Mesto u rešenju |
| --- | --- |
| `backend/domain/project/` | `backend/ScadaLattice.Domain/Project/` |
| `backend/infrastructure/project_repository` | `backend/ScadaLattice.Infrastructure/ProjectRepository/` |
| testovi | `tests/ScadaLattice.ProjectTests/` |
| migracije | `backend/ScadaLattice.Infrastructure/ProjectRepository/Postgres/Migrations/` |

Domen ne referencira bazu, HTTP ni ORM. Obe implementacije repozitorijuma zavise od domena, ne obrnuto.

## ScadaProject

Projekat izoluje konfiguraciju. Atributi:

| Atribut | Značenje |
| --- | --- |
| `Id` | UUID projekta. Dodeljuje ga pozivalac pri kreiranju. |
| `Name` | Naziv posle skraćivanja belina sa krajeva. |
| `ConfigVersion` | Pozitivna verzija konfiguracije. Nov projekat počinje od 1. |
| `Status` | `Active`. Poglavlje 4.2 ne definiše životni ciklus projekta, pa model ne uvodi prelaze. Reč `CREATED` iz poglavlja 7 je rezultat operacije kreiranja (član 2), nije vrednost ovog polja. |
| `Ownership.UserId` | Identitet vlasnika iz SC-12. Čuva se kao neprozirna niska (1 do 128 znakova). Ovaj modul ne proverava nalog, ulogu ni sesiju. Primer iz specifikacije (`operator-2`) nije UUID, zato vlasnik nije UUID. |
| `CreatedAt`, `UpdatedAt` | UTC, pomeraj tačno `+00:00`. `CreatedAt` se ne menja. `UpdatedAt` prati poslednju verziju. |

Istorija je deo agregata. Zapis `ProjectConfigVersion` ima broj verzije, `ChangedBy` (isti neprozirni korisnički identifikator), `OccurredAt` u UTC i razlog:

| Razlog u bazi | Kada |
| --- | --- |
| `CREATED` | Prva verzija, obično kreiranje. |
| `IMPORTED` | Prva verzija projekta nastalog uvozom. |
| `COPIED` | Prva verzija projekta nastalog kopiranjem. |
| `CONFIG_CHANGED` | Svaka sledeća izmena konfiguracije. |

Verzija 1 ne može biti `CONFIG_CHANGED`. Verzije od 2 naviše mogu biti samo `CONFIG_CHANGED`. Brojevi su neprekidan niz 1..N, a N je `ConfigVersion`.

## Pravila

1. Naziv nije prazan. Posle skraćivanja belina ima od 3 do 100 Unicode znakova (skalarne vrednosti, ne UTF-16 jedinice) i ne sadrži kontrolne znakove. `"  Postrojenje A  "` čuva se kao `"Postrojenje A"`.
2. Naziv je jedinstven kod istog vlasnika. Isti naziv smeju imati različiti vlasnici. Poređenje je osetljivo na velika i mala slova.
3. `ConfigVersion` počinje od 1. Svaka izmena konfiguracije povećava je za tačno 1.
4. Izmena čija očekivana verzija nije jednaka trenutnoj odbija se izuzetkom `ProjectVersionConflictException`. Agregat i baza ostaju nepromenjeni. Sloj API-ja (član 2) to mapira na HTTP 409.
5. Vremenska oznaka izmene ne sme biti pre trenutnog `UpdatedAt` i mora biti UTC.
6. `Save` ne menja naziv, vlasnika, status ni vreme kreiranja i ne prepisuje postojeću istoriju. Za te izmene nema operacije u ovom delu.

Jedinstvenost naziva ne može da se proveri na samom objektu, jer objekat ne vidi ostale projekte. Proveravaju je obe implementacije repozitorijuma, a u PostgreSQL-u i jedinstveni indeks `(owner_id, name)`.

## Čuvanje i konflikt verzije

`IProjectRepository.SaveAsync(project, expectedConfigVersion)`:

- nov projekat: `expectedConfigVersion` je `ProjectConfigVersions.NotStored` (`0`), a projekat je u verziji 1;
- izmena: `expectedConfigVersion` je verzija koja je pročitana, a projekat u memoriji je već na toj verziji plus 1;
- ako je red već na drugoj verziji, baca se `ProjectVersionConflictException` i ne upisuje se ni projekat ni istorija;
- ako dve izmene krenu od iste verzije, jedna uspeva, druga dobija konflikt. U PostgreSQL-u to radi uslov `UPDATE ... WHERE config_version = očekivana`. U memoriji isto pravilo drži brava oko čitanja i upisa.

`GetAsync` vraća `null` kada projekat ne postoji, i uvek vraća kopiju. Izmena te kopije ne menja skladište dok se ne pozove `SaveAsync`.

`ListAsync` vraća sve projekte, redom po `CreatedAt`, pa po `Id`. Filtriranje po pravima je SC-12, ne ovaj repozitorijum.

`ExistsByNameAsync(ownerId, name)` koristi ista pravila normalizacije kao kreiranje. Neispravan naziv ili korisnički identifikator baca isti izuzetak kao `ScadaProject.Create`.

## Transakcija

`IUnitOfWork.ExecuteAsync` izvršava rad u jednoj transakciji. Ako delegat baci izuzetak, nema ni novog projekta ni podignute verzije iz tog pokušaja. Ugnježdena transakcija se odbija.

Transakcija pokriva upise ovog modula. Član 3 u istom delegatu čuva projekat; sekcije drugih timova ulaze u istu transakciju tek kada njihovi repozitorijumi koriste isto skladište (isti `InMemoryProjectStore`, odnosno isti `ProjectDbContext`). Registracija servisa to povezuje za projekat.

Modul sa sopstvenim skladištem ulazi u istu transakciju ovako:

- PostgreSQL: `ProjectDbTransactionAccessor` daje konekciju i trenutnu transakciju `ProjectDbContext`-a. Modul otvara svoj DbContext nad tom konekcijom i poziva `Database.UseTransaction(CurrentTransaction)`. Commit i rollback radi samo `PostgresUnitOfWork`.
- Memorija: modul registruje `IInMemoryTransactionParticipant`. `InMemoryUnitOfWork` pre posla uzima snimak njegovog stanja i vraća ga ako posao padne.

## ProjectLookup

Interfejs za druge timove. Oni ne otvaraju repozitorijum.

- `ExistsAsync` — da li projekat postoji.
- `GetConfigVersionAsync` — trenutna verzija, ili `null` ako ne postoji.
- `RecordConfigurationChangeAsync` — upisuje `CONFIG_CHANGED`, podiže verziju za 1 i vraća novi broj. Ako projekta nema, `ProjectNotFoundException`. Ako očekivana verzija nije aktuelna, `ProjectVersionConflictException` i ništa se ne upisuje.

## Izuzeci

Svi nasleđuju `ProjectException` i imaju stabilan `Code`. Ovaj modul ne vraća HTTP status.

| Izuzetak | `Code` | Predlog za član 2 |
| --- | --- | --- |
| `InvalidProjectNameException` | `PROJECT_NAME_INVALID` | 400, uz polje naziva |
| `InvalidExternalUserIdException` | `INVALID_USER_ID` | 400 |
| `ProjectVersionConflictException` | `PROJECT_VERSION_CONFLICT` | 409 |
| `DuplicateProjectNameException` | `DUPLICATE_PROJECT_NAME` | 409 |
| `ProjectNotFoundException` | `PROJECT_NOT_FOUND` | 404, bez otkrivanja tuđeg projekta |
| `InvalidProjectStateException` | `INVALID_PROJECT_STATE` | 422 |

`ProjectVersionConflictException` nosi `ProjectId`, `ExpectedConfigVersion` i `ActualConfigVersion`.

## Baza

Samo naše tabele:

- `projects` — `id`, `name`, `config_version`, `status`, `owner_id`, `created_at`, `updated_at`
- `project_config_versions` — `project_id`, `version`, `changed_by`, `occurred_at`, `reason`

Vremena su `timestamp with time zone`. Provere u šemi ponavljaju dužinu naziva, početnu verziju i dozvoljene razloge. Strani ključ iz istorije je `ON DELETE CASCADE`.

Primena migracija, iz `backend/` (alat je u `backend/.config/dotnet-tools.json`):

```bash
dotnet tool restore
dotnet dotnet-ef database update --project ScadaLattice.Infrastructure
```

Lozinka ne stoji u kodu kao tajna. Za `dotnet ef` se čita `SCADALATTICE_PROJECTS_CONNECTION`, ili `POSTGRES_PASSWORD` uz ostale `POSTGRES_*` promenljive. Ako njih nema, rezervna vrednost je primer iz `.env.example` (`change_me`).

U sastav aplikacije ovo još nije uključeno, jer krajnje tačke nisu deo ovog zadatka. Ko bude spajao servise poziva jedno od ovoga:

- `services.AddInMemoryProjectRepository()`
- `services.AddPostgresProjectRepository(connectionString)`

PostgreSQL registracija ne pokreće migraciju sama. Za to postoji `MigrateProjectDatabaseAsync`.

## Testovi i ARH-05

Domenski testovi ne otvaraju bazu ni web server: naziv, rast verzije za tačno 1, i konflikt koji ne menja agregat.

Isti skup testova repozitorijuma prolazi nad memorijskom implementacijom i nad PostgreSQL-om (Testcontainers, slika `postgres:16-alpine`). Migracija koristi običan SQL koji važi i za PostgreSQL 18 iz `docker-compose.yml`. U tom skupu je i slučaj dve istovremene izmene iste verzije: jedna uspeva, druga dobija konflikt, a sačuvana verzija raste samo za 1.

```bash
dotnet test tests/ScadaLattice.ProjectTests
```
