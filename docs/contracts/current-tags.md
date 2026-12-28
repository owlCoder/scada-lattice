# Ugovor za trenutne vrednosti tagova

SC-04. Za prikaz uživo (SC-05): svi tagovi projekta sa poslednjom vrednošću, kvalitetom i vremenima. Ruta samo čita.

`GET /api/v1/projects/{projectId}/tags/current?instanceId={guid}`

| Parametar | Obavezno | Značenje |
| --- | --- | --- |
| `projectId` (u putanji) | da | projekat čiji se tagovi čitaju |
| `instanceId` (u upitu) | ne | samo tagovi jedne instance simulatora |

## Odgovor

```json
{
  "projectId": "6f1c2b7e-0000-4000-8000-000000000001",
  "serverTime": "2026-10-08T12:00:03Z",
  "tags": [
    {
      "tagId": "0b0f6a52-0000-4000-8000-000000000011",
      "key": "level",
      "dataType": "float",
      "access": "read",
      "unit": "%",
      "min": 0,
      "max": 100,
      "sourceKind": "simulator",
      "sourceId": "a1a1a1a1-0000-4000-8000-00000000000a",
      "value": 52.5,
      "quality": "GOOD",
      "sequence": 302,
      "simulatedAtSeconds": 302,
      "receivedAt": "2026-10-08T12:00:00Z",
      "measuredAt": "2026-10-08T12:00:00Z",
      "lastReliable": { "value": 52.5, "measuredAt": "2026-10-08T12:00:00Z" }
    }
  ]
}
```

Sadržaj je isti kao u poruci telemetrije iz 7.1. Razlikuju se samo identiteti, kao i u istoriji (SC-07):

| Poruka 7.1 | Ovde |
| --- | --- |
| `tagId` (npr. `level`) | `key`; `tagId` je Guid taga, isti u prikazu i u istoriji |
| `instanceId` | `sourceId`, uz `sourceKind` |
| `schemaVersion` | verzija je u putanji (`v1`) |

Dodata su:

- `serverTime` i `measuredAt`: `measuredAt` je vreme kada je platforma prvi put primila ovo merenje. **Starost je `serverTime - measuredAt`**, pa ne zavisi od sata na klijentu.
- `lastReliable`: poslednja `GOOD` vrednost. `BAD` i `UNCERTAIN` je ne menjaju. `null` je dok nije bilo nijedne.

## Pravila za prikaz

| `quality` | Šta se prikazuje |
| --- | --- |
| `GOOD` | `value` |
| `UNCERTAIN` | `value`, vidno označena |
| `BAD` | crtice umesto vrednosti; `value` može biti `null` ili van opsega, pa se ne prikazuje kao ispravna |
| `STALE` | `lastReliable.value` i njena starost (`serverTime - lastReliable.measuredAt`), vidno označena; crtice ako je `lastReliable` `null` |
| `null` | tag još nema nijedno očitavanje; tada su i sva ostala polja vrednosti `null` |

- **Za `STALE` se ne prikazuje `value`.** Poslednje očitavanje pre prekida moglo je da bude `BAD`, na primer 250 za opseg 0–100. Takva vrednost ne sme da izgleda kao poslednje poznato stanje (AT-SC-07, SC-S5).
- Tagovi su sortirani po izvoru, pa po ključu.
- Ekran se vezuje za `tagId`.
- Promena mora da se vidi za najviše 2 s (NF-SC-03), pa klijent čita na 1 s.

## Pristup i greške

Rutu štiti zajednička politika `perm:ProjectRead` iz SC-12 (`docs/security/access-matrix.md`). To pravo ima svaka uloga u projektu, jer i posmatrač sme da vidi signale (9.1). Odbijene zahteve beleži SC-12.

| Slučaj | Status | `code` |
| --- | --- | --- |
| `instanceId` nije Guid | 400 | `VALIDATION_ERROR` |
| nema prijavljenog korisnika | 401 | `UNAUTHENTICATED` |
| `projectId` nije Guid, projekat ne postoji ili korisnik nije član | 404 | `NOT_FOUND` |

Nepoznata instanca ili instanca drugog projekta nije greška: lista `tags` je prazna, pa se tuđi podaci ne otkrivaju (SC-S4).
