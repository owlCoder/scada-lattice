# Model rezervoara sa pumpom (`tank-model`)

Primer simulatora iz specifikacije. Kod je u `simulators/tank_example/`, manifest u `simulators/tank_example/manifest.json`.

## Šta model predstavlja

Jedan rezervoar. Pumpa ga puni stalnim protokom, a odvod ga prazni stalnim protokom. Zapremina ostaje između nule i kapaciteta.

## Parametri

| Parametar | Podrazumevano | Jedinica | Pravilo |
| --- | --- | --- | --- |
| `capacityM3` | 10 | m³ | veći od nule |
| `initialM3` | 4 | m³ | od nule do kapaciteta |
| `inflowM3PerS` | 0.1 | m³/s | nije negativan |
| `outflowM3PerS` | 0.05 | m³/s | nije negativan |

Parametar koji prekrši pravilo odbija se pri registraciji instance, sa nazivom polja (na primer `parameters.initialM3`).

## Tagovi i komande

| Tag | Tip | Pristup | Značenje |
| --- | --- | --- | --- |
| `level` | float, %, 0 do 100 | čitanje | popunjenost rezervoara |
| `pump_enabled` | boolean | čitanje i upis | da li pumpa radi |

| Komanda | Argument | Dejstvo |
| --- | --- | --- |
| `set_pump` | `enabled` (boolean) | uključuje ili isključuje pumpu |

## Pravila proračuna

Za korak trajanja `dt` sekundi:

```
dotok = pumpa uključena ? inflowM3PerS : 0
V     = ograniči(V + (dotok - outflowM3PerS) * dt, 0, capacityM3)
level = 100 * V / capacityM3
```

Pumpa je na početku uključena. Korak sa `dt` manjim ili jednakim nuli se odbija.

## Referentni primer (AT-SC-03)

Sa podrazumevanim parametrima i 20 koraka od po jedne sekunde: `V = 4 + (0.1 - 0.05) * 20 = 5 m³`, pa je `level = 50 %`. Proverava ga test `ReferenceTank_After20Steps_Has50PercentLevel`.

## Pretpostavke i granice primene

- Protoci su stalni: ne zavise od nivoa, pritiska ni otpora cevi.
- Kad je rezervoar pun, višak se odbacuje (nema prelivanja kao posebnog stanja). Kad je prazan, odvod ne daje negativnu zapreminu.
- Proračun je eksplicitan po koracima; rezultat zavisi samo od početnog stanja i niza koraka i komandi, pa je ponovljiv (NF-SC-05).
- Model nema šum, kašnjenje senzora ni kvarove. Namenjen je demonstraciji platforme, ne projektovanju stvarnog postrojenja.
- Svaka instanca ima sopstveno stanje; dve instance se ne mešaju.