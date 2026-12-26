# Bezbednost: uloge, matrica pristupa, kontrole i incidentni scenariji (SC-12)

Deo SC-12. Ovaj dokument pokriva zahtev specifikacije za `docs/security` (poglavlje 11.2): uloge, matrica pristupa, kontrole, ograničenja i incidentni scenariji. Opisuje i šta SC-12 beleži u audit (SC-09).

Sve ovde mora da odgovara kodu. Ko menja kod naveden u tabeli „Gde je kod“, menja i ovaj dokument.

Oznake statusa: ✅ urađeno i testirano · ⚠️ delimično · ❌ nije urađeno.

## 1. Gde je kod

| Šta | Mesto |
| --- | --- |
| uloge, prava, matrica | `backend/ScadaLattice.Domain/AccessControl/` (`RoleType`, `Permission`, `RolePermissions`) |
| članstvo u projektu | `backend/ScadaLattice.Application/AccessControl/IProjectMembershipRepository.cs`, implementacije u `backend/ScadaLattice.Infrastructure/AccessControl/` |
| lista članova, dodela uloge, uklanjanje člana | `backend/ScadaLattice.Application/AccessControl/ProjectMembershipService.cs`, `GET`/`PUT`/`DELETE /api/v1/projects/{projectId}/members` (`backend/ScadaLattice.Adapters/Rest/AccessControl/ProjectMembersController.cs`) |
| odluka „sme li korisnik X pravo P u projektu“ | `backend/ScadaLattice.Application/AccessControl/ProjectAuthorizer.cs` |
| autorizacija operacija nad projektima (SC-01) | `backend/ScadaLattice.Application/AccessControl/ProjectAuthorizationPort.cs` |
| autor projekta postaje administrator | `backend/ScadaLattice.Application/AccessControl/ProjectCreatorMembership.cs` |
| politike `perm:*`, obavezna prijava, 404 za nečlana | `backend/ScadaLattice.Adapters/Rest/Authorization/` |
| „moja prava u projektu“ | `backend/ScadaLattice.Application/AccessControl/GetProjectAccessHandler.cs`, `GET /api/v1/projects/{id}/me` |
| prijava i token | `backend/ScadaLattice.Application/Authentication/LoginHandler.cs`, `POST /api/v1/auth/login`, `backend/ScadaLattice.Adapters/Rest/Authentication/` |
| heširanje lozinki | `backend/ScadaLattice.Infrastructure/Authentication/IdentityPasswordHashing.cs` |
| format grešaka | `backend/ScadaLattice.Adapters/Rest/Errors/` |
| audit port i događaj | `backend/ScadaLattice.Application/AccessControl/IAccessControlAuditPort.cs`, `AccessControlAuditEvent.cs`, `AccessControlAuditActions.cs` |
| razvojni stub audita | `backend/ScadaLattice.Infrastructure/Development/DevelopmentAccessControlAuditPort.cs` |
| UI prema ulozi | `frontend/src/auth/` (`PermissionButton`, `useProjectAccess`) |
| testovi | `tests/ScadaLattice.ProjectTests/AccessControl/`, `Authentication/`, `Architecture/`, `Adapters/` |

## 2. Uloge

Specifikacija (9.1) traži četiri uloge, sa pravima po projektu. Korisnik ima najviše jednu ulogu u jednom projektu, a uloga u jednom projektu ne daje ništa u drugom.

| Uloga | Sme (specifikacija 9.1) | Ne sme (specifikacija 9.1) |
| --- | --- | --- |
| viewer | pregled objavljenih ekrana, signala, alarma i istorije | izdavanje komandi, izmena projekta, potvrda alarma |
| operator | sve kao viewer, uz dozvoljene komande i potvrđivanje alarma | promena šema, modela i korisničkih ovlašćenja |
| engineer | konfiguracija modela, HMI-ja i alarmnih pravila | administracija tuđih naloga, prekoračenje projektnih prava |
| administrator | dodela uloga, projektna administracija, konfiguracioni nadzor | zaobilaženje validacije komandi i domenskih pravila |

## 3. Matrica pristupa

Matrica je u kodu, u `RolePermissions`, i samo ona odlučuje. Tabela ispod je njen prepis.

| Pravo (`Permission`) | Značenje | Viewer | Operator | Engineer | Administrator |
| --- | --- | :---: | :---: | :---: | :---: |
| `ProjectRead` | pregled projekta, ekrana, signala, alarma, istorije | ✓ | ✓ | ✓ | ✓ |
| `CommandExecute` | izdavanje upravljačke komande |  | ✓ |  |  |
| `AlarmAck` | potvrda alarma |  | ✓ |  |  |
| `ScreenEdit` | izmena HMI ekrana |  |  | ✓ |  |
| `ModelConfigure` | konfiguracija modela i instanci |  |  | ✓ |  |
| `TagConfigure` | konfiguracija tagova |  |  | ✓ |  |
| `AlarmRuleConfigure` | konfiguracija alarmnih pravila |  |  | ✓ |  |
| `ProjectAdminister` | projektna administracija |  |  |  | ✓ |
| `UserAssignRole` | dodela i promena uloge |  |  |  | ✓ |
| `ProjectMemberRemove` | uklanjanje člana |  |  |  | ✓ |

Napomene:

- Uloge u kodu **nisu kumulativne**. Svaka uloga ima `ProjectRead`, ali na primer Administrator nema `CommandExecute`, a Engineer nema `AlarmAck`. To je u skladu sa 9.1, koja za engineer i administrator ne navodi komande. Ako tim odluči da uloge budu kumulativne, menja se `RolePermissions` i ova tabela.
- Administrator ne može da zaobiđe validaciju komandi ni domenska pravila (9.1): prava samo dozvoljavaju pokušaj, a validacija i dalje važi za sve uloge.

## 4. Kako server odlučuje

1. Identitet dolazi iz JWT-a (`sub`), preko `ICurrentUser`. Token ne nosi ulogu; uloga se čita iz baze pri svakom zahtevu, pa promena uloge važi odmah.
2. Bez prijave: `UnauthenticatedException` (401).
3. Uloga se čita iz članstva (`IProjectMembershipRepository.GetRoleAsync`). Nečlan dobija isti odgovor kao za nepostojeći projekat (404), da se ne otkrije da projekat postoji.
4. `RolePermissions.Allows(uloga, pravo)` odlučuje. Ako pravo nedostaje: `ForbiddenException` (403).
5. Izmena članstva zaključava projekat (`LockProjectAsync`), pa opoziv uloge i izmena koju je ta uloga odobrila imaju jedan redosled.

`GET /api/v1/projects/{id}/me` vraća ulogu i prava samo da bi UI mogao da onemogući dugmiće. Skrivanje dugmeta nije autorizacija; server svaku operaciju mora da proveri sam.

### Kako se štiti endpoint

- **Prijava je obavezna svuda.** `FallbackPolicy` traži prijavljenog korisnika za svaki endpoint koji nema `[AllowAnonymous]`. Javna je samo prijava (`POST /api/v1/auth/login`).
- **Pravo u projektu.** Endpoint sa `[Authorize(Policy = "perm:<Permission>")]` (npr. `perm:CommandExecute`) proverava `ProjectPermissionHandler`: projekat čita iz rute (`{projectId}`), a ulogu iz članstva. Nečlan ili ruta bez projekta daju 404, preniska uloga 403, i u oba slučaja kod endpointa se ne izvršava.
- **Operacije nad projektima (SC-01)** idu kroz `IProjectAuthorizationPort`, čija je prava implementacija `ProjectAuthorizationPort`:

| Operacija | Ko sme |
| --- | --- |
| pravljenje, uvoz | svaki prijavljen korisnik |
| čitanje (i lista projekata) | član projekta (`ProjectRead`) |
| kopiranje, izvoz | administrator projekta (`ProjectAdminister`) |

- **Autor projekta postaje njegov administrator** pri pravljenju, kopiranju i uvozu, u istoj transakciji kao i sam projekat.
- **Projekat uvek ima bar jednog administratora.** Poslednji administrator ne može sebi da spusti ulogu ni da izađe iz projekta (422 `DOMAIN_RULE`, `domainCode: LAST_ADMINISTRATOR`). Provera ide pod zaključavanjem projekta, pa dva administratora ne mogu istovremeno da odstupe.
- **Test čuva pravilo.** `EndpointProtectionTests` pada ako neko doda endpoint koji nije javan, nema `perm:*` politiku i nije na spisku endpointa koji proveru rade u svom handleru (sa razlogom za svaki).

## 5. Kodovi odgovora

Sve greške imaju isti oblik (specifikacija 7.2), a isti `correlationId` je i u zaglavlju `X-Correlation-ID`:

```json
{ "error": { "code": "FORBIDDEN", "message": "You do not have permission to perform this operation.", "correlationId": "…", "details": null } }
```

| Situacija | HTTP | `code` |
| --- | --- | --- |
| nije prijavljen, pogrešna lozinka ili nepostojeći nalog | 401 | `UNAUTHENTICATED` |
| prijavljen, član, ali uloga nema pravo | 403 | `FORBIDDEN` |
| nije član projekta ili projekat ne postoji | 404 | `NOT_FOUND` |
| poslednji administrator pokušava da odstupi | 422 | `DOMAIN_RULE` (`details.domainCode`: `LAST_ADMINISTRATOR`) |
| ciljni korisnik ne postoji | 404 | `NOT_FOUND` |
| nevažeća uloga ili korisnički ID | 400 | `VALIDATION_ERROR` |
| neočekivana greška | 500 | `INTERNAL_ERROR` |

Pogrešna lozinka i nepostojeći nalog daju isti odgovor, da se ne otkrije koji nalozi postoje.

## 6. Obavezne kontrole (specifikacija 9.2)

| Kontrola iz 9.2 | Kako je ostvarena | Status |
| --- | --- | :---: |
| Svaka operacija se proverava na serveru; skrivanje dugmeta nije autorizacija. | Svaki endpoint traži prijavu (`FallbackPolicy`). Članstvo, `/me` i operacije nad projektima proveravaju ulogu na serveru (`ProjectAuthorizationPort`, `ProjectMembershipService`). Za komande, ekrane i alarme su spremne politike `perm:CommandExecute`, `perm:ScreenEdit`, `perm:AlarmAck` itd.; timovi SC-05, SC-06 i SC-08 ih stavljaju na svoje endpointe. `EndpointProtectionTests` pada ako endpoint ostane bez zaštite. | ✅ za SC-12 i SC-01 |
| Proverena autentifikaciona biblioteka; lozinke nisu u čistom tekstu. | JWT preko `Microsoft.AspNetCore.Authentication.JwtBearer` (potpis i rok važenja, najviše 24 h). Lozinke se heširaju sa `PasswordHasher` iz ASP.NET Identity; čuva se samo hash. | ✅ |
| Izmene konfiguracije i izvršene i odbijene upravljačke operacije imaju audit sa identitetom, UTC vremenom i korelacionim ID-jem. | SC-12: dodela uloge, uklanjanje člana i neuspele prijave, za svaki ishod (odeljak 7). Projekti: `IProjectAuditPort` (SC-01). Komande, ekrani i alarmi: portovi drugih timova. | ✅ za SC-12 |
| Ulazni podaci se validiraju prema šemi, opsegu, stanju i pravima korisnika. | Korisnički ID (`ExternalUserIdRules`: 1–128 znakova, bez kontrolnih znakova), uloga (`Enum.IsDefined`), dužina lozinke najviše 256 znakova (manje posla za heširanje), prava po projektu. | ✅ |
| Poruke i greške ne otkrivaju lozinke, interne putanje ni poverljivu konfiguraciju. | Jedinstveni format grešaka sa fiksnim porukama; poruka izuzetka se ne prosleđuje. Lozinka, hash i token nikad ne idu u audit. Testovi: `ApiExceptionHandlerTests`, `ApiExceptionMapperTests`, `AuthHttpTests`, `LoginHandlerTests`. | ✅ |
| Kontrolisani incidenti i kvarovi ne smeju preskočiti stvarne kontrole pristupa. | Provera prava je u Application sloju i ne zavisi od stanja simulatora. Ubacivanje kvarova još ne postoji, pa ovo nije posebno testirano. | ⚠️ |
| Podaci različitih projekata se ne smeju mešati. | Uloga važi samo u svom projektu (ključ korisnik + projekat). Nečlan dobija 404 bez podataka o projektu. Uvoz odbija reference na tuđi projekat (`ForeignProjectReferenceException`). | ✅ |
| Tajne nisu u repozitorijumu (ARH-04). | `.env` je u `.gitignore`; `.env.example` ima samo neosetljive primere. Ključ za JWT i demo lozinka se čitaju iz okruženja ili `dotnet user-secrets`. | ✅ |
| Domen ne zavisi od infrastrukture (11.1). | `ArchitectureTests`: Domain i Application ne referenciraju EF Core, ASP.NET Core, `System.Net.Http` ni Npgsql. | ✅ |

## 7. Audit (SC-09)

SC-12 ne piše u audit direktno. Handleri zovu `IAccessControlAuditPort`, a adapter koji upisuje u audit piše tim SC-09. Dok adapter ne stigne, u Development okruženju radi `DevelopmentAccessControlAuditPort`, registrovan sa `TryAddSingleton`, pa ne pregazi pravi adapter. Sve radnje su kategorije Security.

### Radnje

| `Action` | Kada | `ActorId` | `ProjectId` | `ResourceId` | `PreviousState` / `NewState` |
| --- | --- | --- | --- | --- | --- |
| `user.role.assign` | svaki ishod dodele ili promene uloge | ko menja | projekat | userId kome se menja uloga | `{"role":"viewer"}` / `{"role":"operator"}`; prethodno `null` ako nije bio član |
| `user.member.remove` | svaki ishod uklanjanja člana | ko uklanja | projekat | userId koji se uklanja | `{"role":"operator"}` / `null` |
| `auth.login` | samo **neuspeli** pokušaji | `null` | `null` | `null` | `null` / `null` |

Stanja postoje samo kod uspeha. Uspešne prijave se ne beleže. Kod prijave se ne upisuje ni uneto korisničko ime, jer ljudi ponekad u to polje upišu lozinku.

Primer zapisa za odbijenu dodelu uloge:

```json
{
  "eventId": "3f0c…",
  "occurredAt": "2026-12-23T10:15:00+00:00",
  "actorId": "sc12-operator",
  "action": "user.role.assign",
  "projectId": "…",
  "resourceId": "sc12-viewer",
  "outcome": "DENIED",
  "reason": "FORBIDDEN",
  "correlationId": "0HN8…"
}
```

### Ishodi i razlozi

| Situacija | `Outcome` | `Reason` |
| --- | --- | --- |
| uspeh | `SUCCEEDED` | `null` |
| nije prijavljen (izmena članstva) | `DENIED` | `UNAUTHENTICATED` |
| uloga nema pravo | `DENIED` | `FORBIDDEN` |
| prijava: prazna lozinka, nepostojeći nalog, pogrešna lozinka | `DENIED` | `INVALID_CREDENTIALS` (isti razlog, da se ne otkrije koji nalozi postoje) |
| nečlan ili nepostojeći projekat | `FAILED` | `PROJECT_NOT_FOUND` |
| ciljni korisnik ne postoji | `FAILED` | `USER_NOT_FOUND` |
| nevažeća uloga | `FAILED` | `INVALID_PROJECT_ROLE` |
| poslednji administrator pokušava da odstupi | `FAILED` | `LAST_ADMINISTRATOR` |
| nevažeći korisnički ID | `FAILED` | `INVALID_USER_ID` |
| nedostupna zavisnost | `FAILED` | `DEPENDENCY_UNAVAILABLE` |

### Pravila polja

- `EventId` je nov `Guid` za svaki događaj.
- `OccurredAt` je stvarno UTC vreme iz `TimeProvider`, offset `+00:00`, nikad simulaciono vreme.
- `ActorId` je iz `ICurrentUser`; `null` kad niko nije prijavljen, nikad prazan tekst.
- `ProjectId` nikad nije `00000000-...`; za „nema projekta“ šalje se `null`.
- `CorrelationId` je iz `ICorrelationContext`, isti kao u odgovoru korisniku; nikad se ne generiše nov.
- `Reason` je kod velikim slovima, obavezan kad ishod nije `SUCCEEDED`, a zabranjen kad jeste.
- Lozinke, hash-evi i tokeni nikad ne idu u audit, ni u stanja.
- Neuspeh se upisuje posle poništene transakcije, a uspeh posle commit-a, pa poništena transakcija ne briše audit zapis.
- Ako upis u audit ne uspe, greška se prosleđuje pozivaocu (isto kao `IProjectAuditPort`), ne prećutkuje se.
- Audit se samo dodaje: SC-12 nema operaciju za izmenu ni brisanje audit zapisa.

## 8. Incidentni scenariji (specifikacija 9.3)

| ID | Incident | Očekivani odgovor (9.3) | Kako je pokriveno | Status |
| --- | --- | --- | --- | :---: |
| SC-S1 | Viewer pokušava da uključi pumpu. | 403, nepromenjeno stanje instance, audit sa `actorId` i `reason`. | Matrica: viewer nema `CommandExecute`. Endpoint za komande i njegov audit (`command.execute`) pravi SC-06. Isti obrazac je testiran na članstvu: odbijena izmena daje `DENIED` / `FORBIDDEN` sa `actorId`, a članstvo ostaje nepromenjeno (`Denied_role_change_is_audited_and_leaves_memberships_unchanged`). Test prihvatanja AT-SC-04 se piše kad endpoint za komande stigne u `main`. | ⚠️ |
| SC-S2 | Telemetrija je starija od definisanog roka. | Tag prelazi u `STALE`, HMI označava nepouzdanost. | Van SC-12 (SC-04, SC-05). | — |
| SC-S3 | Dve identične upravljačke poruke. | Jedan logički efekat; druga poruka vraća prethodni rezultat ili kontrolisan konflikt. | Van SC-12 (SC-06). Isti princip za projekte: `Idempotency-Key` (SC-01). | — |
| SC-S4 | Pokušaj vezivanja taga drugog projekta. | Odbijanje bez prikazivanja podataka tuđeg projekta. | Uloga važi samo u svom projektu; nečlan dobija 404 bez imena i podataka projekta. Uvoz odbija reference na tuđi projekat (`ForeignProjectReferenceException`). Vezivanje taga na HMI ekranu pravi SC-05 i tamo mora da proveri da tag pripada istom projektu. | ⚠️ |
| SC-S5 | Neispravan podatak senzora izvan tipa ili opsega. | Odbijanje ili `BAD` kvalitet, bez tihog prepisivanja. | Van SC-12 (SC-04: `TagRange`, `TagQuality`). | — |

## 9. Ograničenja i otvorene stavke

Ove stavke su poznate i treba ih rešiti pre predaje:

- **Komande (SC-06) još nemaju SC-12 adapter.** SC-06 definiše `ICommandAuthorizationPort`; adapter treba da pozove `ProjectAuthorizer.CheckAsync` sa `CommandExecute` (a pregled sa `ProjectRead`) kad SC-06 stigne u `main`.
- Odbijeni HTTP zahtevi (403/404 iz politika) se još ne beleže u audit. Mesto za to je `ProjectAuthorizationResultHandler`, gde su razlog, projekat i pravo već dostupni.
- **AT-SC-04 još nije pokriven testom**, jer endpoint za komande (SC-06) nije u `main`.
- Neuspele prijave se čuvaju bez `ProjectId`, pa se ne vide kroz `GET /api/v1/events`, koji traži `projectId`. Da li i ko sme da ih vidi, odlučuju SC-09 i SC-12.
- Zahtev za prijavu koji ne prođe validaciju tela (npr. lozinka duža od 256 znakova) odbija se pre handlera (400) i ne beleži se u audit.
- Greška baze koja nije `DependencyUnavailableException` (npr. pad konekcije) ne beleži se kao `DEPENDENCY_UNAVAILABLE`.
- Razvojni audit stub se registruje samo u Development okruženju; van njega potreban je pravi adapter SC-09, inače prijava i izmena članstva ne mogu da se izvrše. Autorizacija projekata je prava u svim okruženjima (`AddScadaAuthorization`).
- Nema globalnog administratora platforme, zaključavanja naloga posle više neuspelih prijava, ni opoziva izdatog tokena pre isteka roka.
- Rezultati testova se još ne čuvaju u CI izveštaju (11.1), jer repozitorijum nema CI.

## 10. Odluke

- Nečlan dobija 404, a član bez prava 403.
- Izvoz i kopiranje projekta su samo za administratora; listu članova vidi samo administrator.
- Token nosi samo identitet (`sub`), nikad ulogu.
- Jedan port (`IAccessControlAuditPort`) i jedan tip događaja za sve tri radnje; razlikuju se samo po `Action` (dogovoreno sa SC-09).
- Uspešne prijave se ne beleže; neuspele se beleže bez unetog korisničkog imena.
- `user.member.remove` je dodat na predlog SC-09; treba ga upisati i u `docs/architecture/audit-model.md`.

## 11. Kako se proverava

Iz root foldera repozitorijuma, uz pokrenut Docker Desktop (za Postgres testove):

```powershell
dotnet test backend/ScadaLattice.sln
```

Samo testovi iz ovog dokumenta:

```powershell
dotnet test tests/ScadaLattice.ProjectTests --filter "FullyQualifiedName~AccessControl|FullyQualifiedName~LoginHandlerTests|FullyQualifiedName~AuthHttpTests|FullyQualifiedName~ArchitectureTests|FullyQualifiedName~ApiException"
```
