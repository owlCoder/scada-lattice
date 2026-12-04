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

Lozinke i tokeni se ne smeju upisivati u stanja (zadatak za bezbednost, SC-09 granični uslov).

## Radnje (`action`)

| Kategorija | Radnje | Izvor |
|---|---|---|
| SECURITY | `auth.login` (neuspeli pokušaji, opciono), `user.role.assign` | autentifikacija, SC-12 |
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
Podrazumevano najnovije prvo; `Page` ≥ 1, `PageSize` 1..200 (podrazumevano 50). Istovremeni događaji se sortiraju po `id`.
Neispravan upit baca `InvalidAuditQueryException` (kod `AUDIT_QUERY_INVALID`, HTTP 400).

## Greške

| Izuzetak | Kod |
|---|---|
| `InvalidAuditEventException` | `AUDIT_EVENT_INVALID` |
| `DuplicateAuditEventException` | `AUDIT_EVENT_DUPLICATE` |
| `InvalidAuditQueryException` | `AUDIT_QUERY_INVALID` |

## Otvoreno

- Ko sme da čita audit: specifikacija ne kaže, odlučuje tim.
- Maskiranje lozinki i tokena u stanjima (Lazar).
- PostgreSQL skladište (Vojin).
