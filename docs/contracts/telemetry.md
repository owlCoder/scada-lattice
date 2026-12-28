# Ugovor telemetrije

SC-04. Poruka kojom izvor šalje jedno očitavanje jednog taga (specifikacija 7.1).

| Šta | Mesto |
| --- | --- |
| šema poruke, verzija `1.0` | `contracts/telemetry/telemetry-message.schema.json` |
| ispravan primer | `contracts/telemetry/examples/telemetry-message.valid.json` |
| provera (`TelemetryIntake`) | `backend/ScadaLattice.Application/Tags/Telemetry/` |
| testovi | `tests/ScadaLattice.TagTests/Telemetry/` |

## Dva ulaza, ista provera

- `AcceptMessageAsync` prima jednu JSON poruku.
- `AcceptStepAsync` prima sva očitavanja jednog koraka simulatora (SC-03).

Prijem ništa ne upisuje. Vraća prihvaćeno očitavanje ili razlog odbijanja, a upis radi `TagReadingRecorder` (`docs/architecture/tag-storage.md`). HTTP ruta za prijem za sada ne postoji. Prijem ne proverava ko šalje poruku, pa ruta koja se bude dodala mora prvo da proveri pravo pošiljaoca nad projektom.

## Pravila

- `tagId` je tekstualni ključ taga u izvoru, na primer `level`, a ne njegov UUID.
- Vreme prijema (`receivedAt`) uvek postavlja platforma. Vrednost iz poruke se ne koristi.
- `STALE` određuje samo platforma. Izvor sme da pošalje `GOOD`, `UNCERTAIN` ili `BAD`.
- Vrednost sme da nedostaje samo uz `BAD`.
- Vrednost van opsega taga se prihvata, ali uvek kao `BAD` (SC-S5).
- Nepoznato ili ponovljeno polje odbija celu poruku.

## Odbijena očitavanja

Odbijeno očitavanje ne menja ništa u sistemu. Razlog nosi kod, polje i objašnjenje, a poslata vrednost se nikad ne ponavlja.

| Kod | Kada |
| --- | --- |
| `TELEMETRY_MESSAGE_INVALID` | nije JSON objekat, polje nedostaje, ima pogrešan oblik, nepoznato je ili ponovljeno |
| `TELEMETRY_SCHEMA_VERSION_UNSUPPORTED` | `schemaVersion` nije `1.0` (ARH-06) |
| `TAG_KEY_INVALID` | `tagId` ne poštuje pravila ključa |
| `TAG_NOT_FOUND` | izvor nema taj tag u tom projektu; isto važi i za tuđ projekat (SC-S4) |
| `TAG_VALUE_TYPE_MISMATCH` | tip vrednosti nije tip taga |
| `TELEMETRY_VALUE_REQUIRED` | vrednost nedostaje, a kvalitet nije `BAD` |
| `TELEMETRY_UNIT_MISMATCH` | jedinica nije jedinica taga |
| `TELEMETRY_QUALITY_INVALID` | nepoznat kvalitet ili `STALE` od izvora |

Primer: za tag `level` tipa `float` poslato je `"value": "52.5"`, dakle tekst umesto broja.

| Polje odgovora | Vrednost |
| --- | --- |
| `Code` | `TAG_VALUE_TYPE_MISMATCH` |
| `Field` | `value` |
| `Message` | `The tag takes a value of type float.` |

## Verzije

Svaka izmena oblika poruke dobija novu `schemaVersion`. Poruka nepoznate verzije se odbija pre svih ostalih provera, jer u njoj svako polje može da znači nešto drugo.
