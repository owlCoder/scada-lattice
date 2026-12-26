# Ugovor API-ja simulatora

SC-02. Rute pod `/api/v1/simulators`: definicije simulatora i instance simulatora u projektu.

| Šta | Mesto |
| --- | --- |
| OpenAPI ugovor | `contracts/openapi/sc02.openapi.json` |
| skripta za izvoz i proveru ugovora | `contracts/openapi/export-sc02.ps1` |
| šema manifesta simulatora i primer | `contracts/simulator-manifest/` |
| šema sekcije instanci u izvozu projekta i primer | `contracts/project-export/sections/` |
| opis ruta, pravila i grešaka | `docs/architecture/simulator-registry.md` |

## Izvoz i provera ugovora

Ugovor se ne piše ručno, nego se izvozi iz pokrenute aplikacije. Pokreni backend (`dotnet run --project backend/ScadaLattice.Adapters --launch-profile http`), pa u drugom terminalu:

```
./contracts/openapi/export-sc02.ps1          # upisuje sc02.openapi.json
./contracts/openapi/export-sc02.ps1 -Check   # proverava da se fajl slaže sa aplikacijom
```

Posle svake izmene ruta ili DTO-a ugovor se izvozi ponovo i ulazi u isti commit.

## Primeri grešaka

Sve greške imaju isti omotač kao SC-01. Ime zauzeto u projektu (409):

```json
{
  "error": {
    "code": "CONFLICT",
    "message": "The project already has an instance with this name.",
    "correlationId": "req-0019",
    "details": {
      "domainCode": "DUPLICATE_INSTANCE_NAME",
      "name": ["The project already has an instance with this name."]
    }
  }
}
```

Parametar koji model ne prihvata (400):

```json
{
  "error": {
    "code": "VALIDATION_ERROR",
    "message": "The simulator instance request is invalid.",
    "correlationId": "req-0020",
    "details": { "domainCode": "INSTANCE_INVALID", "field": "parameters.initialM3" }
  }
}
```

Klijent se oslanja na `code`, `details.domainCode` i `details.field`. Puna tabela statusa je u `docs/architecture/simulator-registry.md`.

## Audit

Svaki pokušaj registracije i uklanjanja instance šalje jedan događaj na port `ISimulatorAuditPort` (tip `SimulatorAuditEvent`). Port zovu handleri u sloju Application, ne kontroler. Adapter koji ga upisuje u audit skladište, u kategoriju `Configuration`, piše tim SC-09.

| Radnja | `Action` |
| --- | --- |
| registracija instance | `simulator.instance.register` |
| uklanjanje instance | `simulator.instance.remove` |

| Ishod | Kada | `Reason` |
| --- | --- | --- |
| `SUCCEEDED` | 200, 201 | nema |
| `DENIED` | 401, 403 | `UNAUTHENTICATED`, `FORBIDDEN` |
| `FAILED` | 400, 404, 409, 422, 503 | kod greške, na primer `DUPLICATE_INSTANCE_NAME` |

Događaj nosi korisnika, projekat, instancu (`InstanceId` i isti Id kao tekst u `ResourceId`) i `correlationId` zahteva; ne nosi poslate vrednosti ni tekst greške. Opis svih polja je u `docs/architecture/simulator-registry.md`.