# Audit model (SC-09)

Jedna tabela `audit`, samo dodavanje zapisa (bez izmene i brisanja). Domen: `backend/ScadaLattice.Domain/Audit`. Port: `IAuditEventRepository` (`AppendAsync`, `QueryAsync`).

## Polja

| Polje | Tip | Obavezno | Opis |
|---|---|---|---|
| `id` | uuid | da | ID događaja (`eventId` iz 9.4). Postavlja ga pozivalac. |
| `occurredAt` | timestamptz | da | Vreme događaja, UTC (offset 0). Postavlja ga pozivalac. |
| `category` | enum | da | `SECURITY`, `CONFIGURATION`, `PROCESS`. Određuje je radnja, ne ishod. |
| `action` | varchar(64) | da | `oblast.radnja` malim slovima, npr. `alarm.ack`. Format `^[a-z][a-z0-9_]*(\.[a-z][a-z0-9_]*)+$`. Tekst, ne enum. |
| `outcome` | enum | da | `SUCCEEDED`, `DENIED` (nije prijavljen ili nema pravo), `FAILED` (sve ostalo). |
| `reason` | varchar(64) | uslovno | Kod velikim slovima (`FORBIDDEN`). Zabranjen kod `SUCCEEDED`, obavezan kod `DENIED` i `FAILED`. |
| `correlationId` | varchar(128) | da | Povezuje zahtev i njegov ishod. Čita se iz `ICorrelationContext`. |
| `actorId` | varchar(128) | ne | ID korisnika kao neprozirni tekst (nema tabele korisnika). Prazno za sistemske događaje. |
| `projectId` | uuid | ne | Projekat na koji se događaj odnosi. |
| `instanceId` | uuid | ne | Instanca simulatora, ako je relevantna. |
| `resourceId` | varchar(128) | ne | Resurs nad kojim je radnja izvršena (`resourceId` iz 9.4). |
| `previousState` | json | ne | Stanje pre izmene, validan JSON tekst. |
| `newState` | json | ne | Stanje posle izmene, validan JSON tekst. |
| `version` | varchar(64) | ne | Verzija konfiguracije na koju se događaj odnosi. |

Lozinke i tokeni se ne smeju upisivati u stanja (SC-09 granični uslov).

## Maskiranje tajni

Svaki zapis prolazi kroz `AuditEvent.Create`, pa se tu `previousState` i `newState` maskiraju (`AuditStateRedactor`). Zapis se ne odbija, jer bi tada nepažljiv pozivalac sprečio da radnja uopšte bude zabeležena.

- Vrednost se zamenjuje sa `"***"` kada naziv ključa, bez obzira na velika i mala slova, `_` i `-`, sadrži `password`, `passwd`, `passphrase`, `secret`, `token`, `apikey`, `authorization`, `credential`, `privatekey`, `connectionstring` ili `cookie`, ili je tačno `pwd`. Pod takvim ključem se maskira cela vrednost, i kada je objekat.
- Pod bilo kojim ključem, u nizu ili kao celo stanje, maskiraju se vrednosti oblika `Bearer ...` i JWT (`eyJ...`).
- Provera ide kroz ugnježdene objekte i nizove. `null` vrednost ostaje `null`.
- Stanje bez tajni čuva se tačno kako je poslato. Maskirano stanje je isti JSON sa zamenjenim vrednostima.
- Stanje sa dupliranim ključem se odbija (`AUDIT_EVENT_INVALID`), jer bi drugi ključ mogao da sakrije tajnu.

Testovi: `tests/ScadaLattice.AuditTests/Domain/AuditEventMaskingTests.cs`, a čuvanje maskiranog stanja proverava zajednički ugovorni test nad memorijom i PostgreSQL-om.

## Zaštita od izmene

Port, obe implementacije i `AuditEvent` nemaju operaciju izmene ni brisanja. `AuditTamperingTests` pada čim neko doda takvu operaciju ili setter.

## Radnje (`action`)

| Kategorija | Radnje | Izvor |
|---|---|---|
| SECURITY | `auth.login` (neuspeli pokušaji, opciono), `user.role.assign`, `user.member.remove` | autentifikacija, SC-12 |
| CONFIGURATION | `project.create`, `project.copy`, `project.import`, `project.export` | SC-01 |
| CONFIGURATION | `instance.create` | SC-02 |
| CONFIGURATION | `screen.save`, `screen.publish` | SC-05 |
| CONFIGURATION | `alarm_rule.create`, `alarm_rule.update` | SC-08 |
| PROCESS | `instance.start`, `instance.pause`, `instance.resume`, `instance.stop`, `instance.reset`, `instance.error` | SC-03 |
| PROCESS | `command.execute` | SC-06 |
| PROCESS | `alarm.activate`, `alarm.ack`, `alarm.clear` | SC-08 |
| PROCESS | `tag.quality_change` | SC-04 |

Nova radnja ne traži promenu baze.

## Pretraga (`AuditEventQuery`)

Filteri (svi opcioni, kombinuju se sa I): `ProjectId`, `Category`, `ActorId`, `InstanceId`, `From` (uključivo), `To` (isključivo), `CorrelationId`.
Podrazumevano najnovije prvo; `Page` 1..10 000, `PageSize` 1..200 (podrazumevano 50). Istovremeni događaji se sortiraju po `id`.
Neispravan upit baca `InvalidAuditQueryException`. API ga vraća kao 400 `VALIDATION_ERROR` sa `details.reasonCode` = `AUDIT_QUERY_INVALID`.

## API

`GET /api/v1/events`, samo čitanje. Kontroler: `Rest/Events/EventsController.cs`. Pristup proverava `Application/Audit/SearchAuditEventsHandler.cs`.

| Parametar | Obavezan | Format |
|---|---|---|
| `projectId` | da | UUID |
| `category` | ne | `SECURITY`, `CONFIGURATION` ili `PROCESS` |
| `actorId`, `correlationId` | ne | tekst, tačno poklapanje |
| `instanceId` | ne | UUID |
| `from` (uključivo), `to` (isključivo) | ne | ISO 8601; bez pomeraja se računa kao UTC. Znak `+` u adresi piše se kao `%2B`. |
| `page`, `pageSize` | ne | podrazumevano 1 i 50; `page` najviše 10 000, `pageSize` najviše 200 |

Prazan parametar (`category=`) je isto kao da nije poslat. Odgovor: `items`, `totalCount`, `page`, `pageSize`. `previousState` i `newState` su JSON tekst, ne ugnježdeni objekti.

| Status | `code` | Kada |
|---|---|---|
| 400 | `VALIDATION_ERROR`, uz `details.reasonCode` = `AUDIT_QUERY_INVALID` | nedostaje `projectId` ili je neki filter neispravan |
| 401 | `UNAUTHENTICATED` | korisnik nije prijavljen |
| 404 | `NOT_FOUND` | projekat ne postoji ili ga korisnik ne vidi; odgovor je isti |

`projectId` je obavezan jer bi pretraga bez njega vratila događaje svih projekata. Zato se događaji bez projekta (npr. `auth.login`) ne vide kroz ovaj API.

## Greške

| Izuzetak | Kod |
|---|---|
| `InvalidAuditEventException` | `AUDIT_EVENT_INVALID` |
| `DuplicateAuditEventException` | `AUDIT_EVENT_DUPLICATE` |
| `InvalidAuditQueryException` | `AUDIT_QUERY_INVALID` |

## Skladište (`Audit:Storage`)

Bira se u `Program.cs` preko `AddAuditStorage` (`Adapters/Audit/AuditStorageServiceCollectionExtensions.cs`), isto kao `Projects:Storage`.

| Vrednost | Skladište | Napomena |
|---|---|---|
| `InMemory` | memorija | Samo u Development okruženju, jer se audit gubi pri restartu. |
| `Postgres` | PostgreSQL | Konekcija: `ConnectionStrings:Audit`, pa `SCADALATTICE_AUDIT_CONNECTION`, pa baza projekata (`ConnectionStrings:Projects` ili `SCADALATTICE_PROJECTS_CONNECTION`). |

Bez podešavanja: `InMemory` u Development okruženju, `Postgres` u ostalim. Druga vrednost zaustavlja pokretanje sa jasnom porukom. Uz skladište se registruje i `IProjectAuditPort` (SC-01 → audit), u oba slučaja.

Registracija ne pokreće migraciju, isto kao kod projekata. Za to postoji `MigrateAuditDatabaseAsync`.

Testovi: `tests/ScadaLattice.AuditTests/Adapters/AuditStorageRegistrationTests.cs`.

## Odluke tima

- Kod greške: API vraća `VALIDATION_ERROR` (specifikacija 7.2), a naš kod `AUDIT_QUERY_INVALID` ide u `details.reasonCode`.
- Ko sme da čita audit: specifikacija to ne ograničava, pa audit projekta čita svako ko sme da čita projekat (`ProjectAction.Read`).
- Događaji bez projekta (npr. `auth.login`) ne prikazuju se kroz `GET /api/v1/events`. Specifikacija traži pretragu po projektu, a ti događaji su opcioni.
- `Page` je ograničen na 10 000 (`AuditEventQuery.MaxPage`), da `(Page - 1) * PageSize` ne prekorači `int`.

## Otvoreno

- Adapter za SC-03 (`ILifecycleAuditPort`): radi Jovan, uz dogovor sa timom 3.
- Adapter za SC-06 (`ICommandAuditPort`): Jovan.
- Ekran događaja na `GET /api/v1/events`: Lazar, kada ovaj API uđe u `sc09`.
