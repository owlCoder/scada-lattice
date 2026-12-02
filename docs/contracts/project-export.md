# Izvoz, uvoz i kopiranje konfiguracije projekta

Deo SC-01, član 3. Pokriva „uvesti i izvesti” konfiguraciju projekta, prenos konfiguracije pri kopiranju i granične uslove SC-01: nevažeći format, nepoznata verzija i tuđi projektni identifikator (ARH-06, AT-SC-10).

Ovaj modul ne zna sadržaj tagova, ekrana, alarma ni instanci. Svaki modul izvozi i uvozi svoju sekciju preko `IProjectConfigSection`, a ovaj modul proverava pravila koja važe za ceo fajl.

## Gde je kod

| Šta | Mesto |
| --- | --- |
| format, čitanje, upis, prenos, slučajevi korišćenja | `backend/ScadaLattice.Application/ProjectTransfer/` |
| REST | `backend/ScadaLattice.Adapters/Rest/ProjectTransfer/` |
| šema i primeri fajla | `contracts/project-export/` |
| šema i primer podataka sekcije `tags` (SC-04) | `contracts/project-export/sections/tags.schema.json` |
| testovi | `tests/ScadaLattice.ProjectTests/ProjectTransfer/` |

## API

| Operacija | Ulaz | Rezultat |
| --- | --- | --- |
| `GET /api/v1/projects/{id}/export` | prava `Read` i `Export` | JSON fajl `project-{id}.json` |
| `POST /api/v1/projects/import` | telo je izvozni fajl, `Idempotency-Key`, opcioni `?name=` | 201: `projectId`, `configVersion = 1`, `CREATED` |
| `POST /api/v1/projects/{id}/copy` | član 2 | sekcije se prenose preko `IProjectConfigurationCopyPort` |

Izvoz samo čita. Nevidljiv projekat daje 404, a vidljiv bez prava izvoza 403.

Fajl veći od 10 MB odbija se sa 413 (`IMPORT_TOO_LARGE`) i beleži u auditu. Server pročita telo do kraja, bez čuvanja viška u memoriji, pa i browser dobija JSON odgovor umesto prekinute veze. Telo veće od 30 MB server odbija već na nivou konekcije, kao zaštitu od zloupotrebe. Frontend treba da proveri veličinu fajla pre slanja.

Uvoz traži prava `Import` i `Create` bez ciljnog projekta i uvek pravi novi projekat. Vlasnik je prijavljeni korisnik; ništa iz fajla ne određuje vlasnika. Bez `?name=` koristi se naziv iz fajla, uz istu validaciju i proveru jedinstvenosti kao pri kreiranju. Isti ključ uz isti fajl i naziv vraća raniji rezultat; isti ključ uz drugi fajl ili naziv daje 409.

Audit: `project.export` i `project.import`, sa ishodima `SUCCEEDED`, `DENIED` i `FAILED`. Kopiranje ostaje `project.copy`.

## Format fajla 1.0

```json
{
  "format": "scadalattice-project",
  "schemaVersion": "1.0",
  "exportedAt": "2026-12-01T12:00:00+00:00",
  "source": { "projectId": "6f1c2b7e-…", "name": "Postrojenje A", "configVersion": 7 },
  "sections": [
    { "name": "tags", "version": "1.0", "data": { } }
  ],
  "checksum": "sha256:919c4f1a…"
}
```

`checksum` je SHA-256 kompaktnog kanonskog oblika svih ostalih polja, kao `sha256:` i 64 mala heksadecimalna znaka. Računa ga `ProjectExportDocumentWriter.ComputeChecksum`. Promena belina i zapis UTC vremena kao `Z` ili `+00:00` ne menjaju zbir; svaka promena sadržaja ga menja.

Šema omotača je `contracts/project-export/project-export.schema.json`. Fajl ne sadrži korisnike, lozinke, tokene, telemetriju ni audit.

## Redosled provere pri uvozu

Ništa se ne upisuje dok sve provere ne prođu:

1. veličina do 10 MB, ispravan JSON, dubina do 64;
2. nema ponovljenih polja, `format` je `scadalattice-project`;
3. `schemaVersion` je podržana — inače `UNSUPPORTED_SCHEMA_VERSION`, bez obzira na ostatak fajla;
4. stroga provera omotača: nepoznata i obavezna polja, UTC vreme, oblik zbira, sve greške sa putanjom;
5. zbir odgovara sadržaju — inače `CHECKSUM_MISMATCH`;
6. svaka sekcija postoji u sistemu u istoj verziji;
7. sadržaj sekcija i jedinstvenost elemenata;
8. nijedna referenca ne vodi u drugi projekat;
9. svaka referenca vodi na element iz istog fajla.

Zatim se u jednoj transakciji pravi projekat (razlog `IMPORTED`), upisuju sekcije i čuva rezultat idempotencije. Greška bilo koje sekcije poništava sve.

## Greške

| Slučaj | HTTP | `code` | razlog |
| --- | --- | --- | --- |
| nije JSON, pogrešan format ili tip, nepoznato polje | 400 | `VALIDATION_ERROR` | `reasonCode: IMPORT_FORMAT_INVALID`, `errors[].path` |
| fajl veći od 10 MB | 413 | `VALIDATION_ERROR` | `reasonCode: IMPORT_TOO_LARGE` |
| fajl izmenjen posle izvoza (zbir se ne slaže) | 422 | `DOMAIN_RULE` | `domainCode: CHECKSUM_MISMATCH` |
| nepodržana verzija | 422 | `DOMAIN_RULE` | `domainCode: UNSUPPORTED_SCHEMA_VERSION`, `supportedVersions` |
| nepoznata sekcija ili verzija sekcije | 422 | `DOMAIN_RULE` | `domainCode: UNKNOWN_SECTION`, `sectionPath` |
| neispravan sadržaj sekcije | 422 | `DOMAIN_RULE` | `domainCode: SECTION_INVALID`, `errors[].section`, `errors[].path` |
| referenca na drugi projekat | 422 | `DOMAIN_RULE` | `domainCode: FOREIGN_PROJECT_REFERENCE`, `section` |
| referenca na element koji nije u fajlu | 422 | `DOMAIN_RULE` | `domainCode: DANGLING_REFERENCE`, `section`, `kind` |
| naziv već postoji kod vlasnika | 409 | `CONFLICT` | `domainCode: DUPLICATE_PROJECT_NAME` |

Poruke ne sadrže poslate vrednosti ni podatke drugih projekata.

## Sekcija drugog modula

Modul koji ima konfiguraciju projekta implementira `IProjectConfigSection` i registruje je kao scoped servis. Sekcije se izvoze i uvoze redom registracije, pa se sekcija na koju druge upućuju registruje pre njih (na primer tagovi pre ekrana).

| Član | Šta radi |
| --- | --- |
| `Name`, `Version` | naziv i verzija sadržaja sekcije; promena oblika podataka znači novu verziju |
| `ExportAsync(projectId)` | vraća `data` sekcije za projekat |
| `Describe(data)` | bez upisa vraća elemente koje sekcija definiše (`DeclaredIds`), na koje upućuje (`References`), ID-jeve projekata u podacima (`ProjectReferences`) i greške sadržaja (`Issues`) |
| `ImportAsync(destinationProjectId, data, idMap)` | upisuje podatke u odredišni projekat; nove ID-jeve uzima iz `idMap.Map(kind, staroId)`, i za svoje elemente i za reference |

`idMap` za istu vrstu i isti stari ID uvek vraća isti novi ID, pa kopirani ekran pokazuje na kopirani tag bez obzira na redosled sekcija.

`ImportAsync` radi u transakciji pozivaoca i ne otvara svoju:

- PostgreSQL: otvoriti svoj DbContext nad `ProjectDbTransactionAccessor.Connection` i pozvati `Database.UseTransaction(CurrentTransaction)`;
- memorija: registrovati skladište sekcije kao `IInMemoryTransactionParticipant`.

Primer obe varijante je u testovima `PostgresSectionTransactionTests` i `TestSections`.

## Testovi

```bash
dotnet test tests/ScadaLattice.ProjectTests
```

PostgreSQL testovi koriste Testcontainers i traže pokrenut Docker.
