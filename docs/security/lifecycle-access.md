# Bezbednost životnog ciklusa instance

Deo SC-03, član 2. Opisuje serversku kontrolu pristupa, audit i zaštitu od konkurentnih zahteva za operacije Start, Pause, Resume, Stop i Reset nad instancom simulatora.

Pravila prelaza stanja i REST ugovor opisuje član 1. Izvršavanje modela (runtime) i skladištenje instanci implementiraju članovi 3 i 4. Ovde su opisana samo pravila koja sprovodi aplikacioni sloj.

## Gde je kod

| Šta | Mesto |
| --- | --- |
| slučaj korišćenja (`LifecycleHandler`) | `backend/ScadaLattice.Application/Simulators/Lifecycle/` |
| portovi: pristup, audit, skladište, runtime | `backend/ScadaLattice.Application/Simulators/Lifecycle/` |
| ugovor handlera (`ILifecycleHandler`, `LifecycleCommand`, `LifecycleResult`) | `backend/ScadaLattice.Application/Simulators/` |
| mapiranje izuzetaka na HTTP | `backend/ScadaLattice.Adapters/Rest/Errors/ApiExceptionMapper.cs` |
| testovi pristupa, toka i audita | `tests/ScadaLattice.LifecycleTests/Application/` |

Handler zavisi samo od portova. Ne poznaje HTTP, bazu, SC-12 ni SC-09 implementaciju (ARH-02).

| Port | Šta daje handleru | Implementira |
| --- | --- | --- |
| `ILifecycleAuthorizationPort` | da li korisnik sme lifecycle operacije u projektu | SC-12 adapter `LifecycleAuthorizationPort` |
| `ILifecycleAuditPort` | upis jednog audit događaja | SC-09 adapter |
| `ILifecycleInstanceStore` | čitanje instance u projektu i uslovni upis po verziji | član 4 |
| `ISimulationRuntime` | ključ po instanci i primena promene na živi model | član 3 |

## Uloge i pravo

Lifecycle operacije menjaju izvršavanje procesa, pa po radnom dogovoru koriste isto pravo kao upravljačke komande SC-06: `CommandExecute` iz SC-12 (specifikacija 9.1).

| Uloga | Start / Pause / Resume / Stop / Reset |
| --- | --- |
| viewer | ne sme (403) |
| operator | sme |
| engineer | ne sme (403) |
| administrator | ne sme (403); administracija ne zaobilazi domenska pravila |
| nije član projekta | 404 |

Pravo proverava adapter `LifecycleAuthorizationPort` (`backend/ScadaLattice.Application/AccessControl/`), po istom obrascu kao SC-01 port `ProjectAuthorizationPort`. On pita SC-12 `ProjectAuthorizer` za `CommandExecute` i prevodi odgovor:

| SC-12 `ProjectAccess` | `LifecycleAccess` | HTTP |
| --- | --- | --- |
| `Allowed` | `Allowed` | nastavlja se |
| `NotAMember` (nije član ili projekat ne postoji) | `NotMember` | 404 |
| `InsufficientRole` | `Forbidden` | 403 |

Uloga se čita pri svakom zahtevu, pa promenjena ili oduzeta uloga važi već od sledećeg zahteva. Ako se pravo za lifecycle kasnije promeni (npr. posebno pravo za Reset), menja se samo ovaj adapter.

Autorizacija se proverava na serveru za svaki zahtev. Skrivanje dugmeta u GUI-ju nije kontrola pristupa (9.2, SC-12).

## Redosled provera

1. Identitet dolazi isključivo iz `ICurrentUser`, odnosno iz autentifikovanog konteksta. Telo zahteva ne nosi identitet (`LifecycleCommand` nema korisnika).
2. Nema identiteta: **401** `UNAUTHENTICATED`.
3. `ILifecycleAuthorizationPort.CheckAsync(userId, projectId)`:
   - `NotMember`: **404** `NOT_FOUND`. Isti odgovor kao za nepostojeću instancu, pa korisnik izvan projekta ne saznaje da projekat ili instanca postoje (7.2).
   - `Forbidden`: **403** `FORBIDDEN`.
   - `Allowed`: nastavlja se.
4. Pre provere prava ne čita se nijedan podatak o instanci.
5. Greška porta za autorizaciju (npr. nedostupan SC-12) prosleđuje se dalje i ne tretira se kao odbijanje.

## Tok dozvoljenog zahteva

Sve se izvršava pod ključem instance (`ISimulationRuntime.RunExclusiveAsync`). Isti ključ koriste simulacioni korak i SC-06 komande, pa nad jednom instancom radi samo jedna operacija u isto vreme.

| Korak | Ako ne uspe |
| --- | --- |
| 1. čitanje instance u projektu | **404**, ništa nije promenjeno |
| 2. domensko pravilo i provera verzije (član 1) | **409** `STATE_CONFLICT` ili `STATE_VERSION_CONFLICT`, odnosno **400** za nevažeću verziju; ništa nije upisano |
| 3. otkazan zahtev | prekid pre bilo kog upisa |
| 4. uslovni upis (`TryUpdateAsync`, verzija mora biti ista) | **409** sa očekivanom i stvarnom verzijom |
| 5. primena na živi model | prethodni zapis se vraća; **503** `DEPENDENCY_UNAVAILABLE` ili neočekivana greška; nema lažnog uspeha |
| 6. audit uspeha i odgovor | vidi „Poznata ograničenja” |

Posle koraka 3 preostali koraci se ne prekidaju tokenom zahteva, da promena ne bi ostala napola izvršena.

Odbijena ili neuspela operacija ne menja sačuvano stanje ni živi model (NF-SC-04).

## Konkurentni i ponovljeni zahtevi

Dve linije zaštite:

- **ključ po instanci:** zahtevi nad istom instancom izvršavaju se jedan po jedan,
- **uslovni upis po verziji:** upis uspeva samo ako je sačuvana verzija jednaka očekivanoj.

Primer: dva korisnika vide `READY`, verzija 1, i istovremeno šalju Start. Prvi menja stanje u `RUNNING`, verzija 2. Drugi dobija **409** `STATE_VERSION_CONFLICT`. Model se pokreće samo jednom.

Ponovljeni Start nad pokrenutom instancom vraća kontrolisan konflikt **409** `STATE_CONFLICT` (zahtev SC-03).

Instance i projekti su izolovani: operacija nad jednom instancom ne menja drugu, a instanca drugog projekta se ponaša kao da ne postoji.

## Audit

Svaki zahtev, uspešan, odbijen ili neuspeo, ostavlja tačno jedan audit događaj (9.2, 9.4).

| Polje | Sadržaj |
| --- | --- |
| `EventId` | jedinstven po zahtevu |
| `OccurredAt` | UTC vreme odluke, offset +00:00, iz `TimeProvider` |
| `ActorId` | autentifikovani korisnik; `null` za neprijavljen pokušaj |
| `ProjectId`, `InstanceId` | projekat i instanca iz zahteva |
| `Action` | `instance.start`, `instance.pause`, `instance.resume`, `instance.stop`, `instance.reset` |
| `Outcome` | `SUCCEEDED`, `DENIED` (401/403/404 kod pristupa), `FAILED` (ostalo) |
| `Reason` | stabilan kod; `null` samo kod uspeha |
| `CorrelationId` | povezuje zahtev, odgovor i događaj |
| stanje i verzija | pre i posle promene kod uspeha (npr. `READY` → `RUNNING`, 1 → 2); kod neuspeha samo stanje pre, kada je poznato, osim u slučaju opisanom ispod |

**Runtime ne uspe, a vraćanje stanja takođe ne uspe.** Tada `FAILED` događaj popunjava i `NewState`/`NewStateVersion` stanjem koje je **ostalo upisano** (npr. `RUNNING`, 2), iako model promenu nije primenio. Ako je vraćanje uspelo, ta polja ostaju prazna.

Pravilo za čitaoca audita glasi: **`FAILED` sa popunjenim `NewState` znači da zapis i model nisu usklađeni i da instancu treba oporaviti.** `Reason` ostaje isti (`DEPENDENCY_UNAVAILABLE` ili `INTERNAL_ERROR`), pa se ne uvodi novi kod razloga. Korisnik u oba slučaja dobija originalnu grešku runtime-a (503 ili 500).

| Situacija | Outcome | Reason |
| --- | --- | --- |
| nema identiteta | DENIED | `UNAUTHENTICATED` |
| nije član / nema pravo | DENIED | `FORBIDDEN` |
| instanca ne postoji | FAILED | `INSTANCE_NOT_FOUND` |
| nedozvoljen prelaz | FAILED | `STATE_CONFLICT` |
| stara verzija | FAILED | `STATE_VERSION_CONFLICT` |
| nevažeća verzija | FAILED | `INSTANCE_INVALID` |
| runtime nedostupan | FAILED | `DEPENDENCY_UNAVAILABLE` |
| neočekivana greška runtime-a | FAILED | `INTERNAL_ERROR` |
| model padne tokom simulacionog koraka (akcija `instance.error`) | FAILED | `MODEL_FAULT` |

**Pad modela (`instance.error`).** Kada `Model.Step` baci grešku, runtime prebaci instancu iz `RUNNING` u `ERROR` i upiše jedan događaj: `ActorId` je prazan (događaj je izazvao sistem, ne korisnik), `CorrelationId` je nov (tick nema HTTP zahtev), a stanje i verzija su pre i posle. Događaj se upisuje samo ako je prelaz u `ERROR` zaista sačuvan. Tekst izuzetka ide samo u log, nikad u audit. Ako upis audita ne uspe, greška se loguje, a simulacioni worker nastavlja rad sa ostalim instancama.

Pravila:

- Audit se ne upisuje tokenom zahteva. Ishod je već odlučen, pa prekid zahteva ne sprečava upis.
- Greška audit porta se ne skriva.
- Razlog je uvek kod, nikad tekst izuzetka. Lozinke, tokeni i interne putanje ne ulaze u događaj (9.2).
- Događaji poštuju pravila SC-09 modela (`AuditEvent.Create`): format akcije i kod razloga velikim slovima. SC-09 adapter ih upisuje u kategoriju `PROCESS` bez odbijanja.

## Incidentni scenariji

| ID | Scenario | Očekivani odgovor | Dokaz |
| --- | --- | --- | --- |
| SC-S1 | viewer pokušava Start | 403, stanje nepromenjeno, audit `DENIED` / `FORBIDDEN` sa `actorId` | `LifecycleAuthorizationTests`, `LifecycleAuditTests` |
| SC-S3 | dva identična Start zahteva | jedan efekat, drugi 409 | `LifecycleServiceTests.TwoParallelStartsWithTheSameVersion_OnlyOneSucceeds` |
| — | korisnik izvan projekta | 404, bez otkrivanja projekta | `LifecycleAuthorizationTests` |
| — | zastarela verzija stanja | 409, bez delimičnog upisa | `LifecycleServiceTests` |
| — | runtime nedostupan | 503, prethodno stanje vraćeno | `LifecycleServiceTests` |
| — | runtime nedostupan i vraćanje ne uspe | 503, audit `FAILED` sa `NewState` koje je ostalo upisano | `LifecycleServiceTests.RuntimeUnavailable_AndRestoreRejected_AuditNamesTheStateThatRemainedStored` |
| — | greška sa osetljivim podacima | audit nosi samo kod | `LifecycleAuditTests.FailureDetails_NeverReachTheAuditEvent` |

## Poznata ograničenja i otvorena pitanja

| Pitanje | Trenutno ponašanje | Dogovor sa |
| --- | --- | --- |
| audit ne uspe posle uspešne promene | greška se prosleđuje; stanje ostaje promenjeno; nema audit zapisa | SC-09, član 4 |
| redosled upis → model i oporavak | prvo uslovni upis, pa model; pri grešci modela zapis se vraća | članovi 3 i 4 |
| vraćanje zapisa ne uspe | zapis i model ostaju neusklađeni do oporavka; slučaj je vidljiv u auditu (`FAILED` + `NewState`), ali se oporavak ne radi automatski | član 4 |
| čitanje van ključa | čitalac koji ne koristi ključ može kratko videti novo stanje pre vraćanja | članovi 3 i 4 |
| posebno pravo za Reset | sada isto kao ostale operacije, `CommandExecute` (samo operator) | tim, SC-12 |

### Registracija u aplikaciji

Lifecycle registruje `AddSimulatorLifecycle` (`backend/ScadaLattice.Adapters/Simulation/`): handler, runtime, store, worker i publisher telemetrije.

| Port | Implementacija u aplikaciji | Gde se registruje |
| --- | --- | --- |
| `ILifecycleAuthorizationPort` | **`LifecycleAuthorizationPort` (SC-12), u svim okruženjima** | `AddScadaAuthorization()`: `RemoveAll` + `AddScoped`, isto kao SC-01 port |
| `ILifecycleAuditPort` | `DevelopmentLifecycleAuditPort` (samo u memoriji) dok SC-09 adapter ne uđe u `sc03`; van Development nije registrovan | `AddDevelopmentLifecyclePorts()`, samo u Development, sa `TryAddSingleton` |

`AddScadaAuthorization()` uklanja allow-all zamenu `DevelopmentLifecycleAuthorizationPort` gde god da je registrovana, pa ni u Development okruženju viewer više ne može da pokrene, pauzira, zaustavi ni resetuje instancu. Za ručno testiranje lifecycle operacija treba se prijaviti kao korisnik sa ulogom operator (u demo podacima `sc12-operator` u projektu A). Klasa `DevelopmentLifecycleAuthorizationPort` ostaje samo za testove.

SC-09 adapter za lifecycle audit postoji na grani SC-09 tima. Dok ne uđe u `sc03`, audit lifecycle operacija u Development okruženju čuva se samo u memoriji procesa, a van Development okruženja aplikacija ne može da napravi handler, jer audit port nije registrovan.

## Testovi

| Klasa | Pokriva |
| --- | --- |
| `LifecycleAuthorizationTests` | identitet, članstvo, pravo, greška porta, odbijanje bez efekta |
| `LifecycleSc12AuthorizationTests` | SC-12 adapter nad demo članstvima: samo operator sme, viewer dobija 403 bez promene stanja i verzije, greška članstava se prosleđuje, `AddScadaAuthorization()` zamenjuje allow-all zamenu |
| `LifecycleServiceTests` | pet operacija, konflikti, verzije, izolacija, runtime greška, konkurentni upis |
| `LifecycleAuditTests` | jedan događaj po zahtevu, polja, razlozi, bez tajni, usklađenost sa SC-09 |

```
dotnet test tests/ScadaLattice.LifecycleTests/ScadaLattice.LifecycleTests.csproj
```
