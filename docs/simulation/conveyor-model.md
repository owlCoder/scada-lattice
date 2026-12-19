# Model transportne trake (`conveyor-model`)

Drugi simulator, dodat samo kroz SDK i manifest (AT-SC-08). Kod je u `simulators/conveyor_example/`, manifest u `simulators/conveyor_example/manifest.json`.

## Šta model predstavlja

Traka nosi predmete od početka do kraja. Prvi predmet je na početku trake kad simulacija krene, a sledeći se stavlja posle svakog pređenog razmaka. Predmet je isporučen kad pređe celu dužinu trake.

## Parametri

| Parametar | Podrazumevano | Jedinica | Pravilo |
| --- | --- | --- | --- |
| `lengthM` | 10 | m | veći od nule |
| `speedMPerS` | 0.5 | m/s | od 0 do 5 |
| `itemSpacingM` | 2 | m | veći od nule |

## Tagovi i komande

| Tag | Tip | Pristup | Značenje |
| --- | --- | --- | --- |
| `speed` | float, m/s, 0 do 5 | čitanje i upis | trenutna brzina; nula kad traka stoji |
| `running` | boolean | čitanje i upis | da li traka radi |
| `items_delivered` | integer, najmanje 0 | čitanje | broj isporučenih predmeta |

| Komanda | Argument | Dejstvo |
| --- | --- | --- |
| `set_running` | `running` (boolean) | pokreće ili zaustavlja traku |
| `set_speed` | `speed` (float, 0 do 5) | menja zadatu brzinu |

Odbijena komanda ne menja stanje i vraća razlog (NF-SC-04).

## Pravila proračuna

Za korak trajanja `dt` sekundi:

```
brzina   = traka radi ? zadata brzina : 0
put      = put + brzina * dt
isporuka = put < lengthM ? 0 : ceo_deo((put - lengthM) / itemSpacingM) + 1
```

Traka na početku radi. Zaustavljena traka pamti pređeni put, pa posle ponovnog pokretanja nastavlja odatle. Korak sa `dt` manjim ili jednakim nuli se odbija.

## Referentni primer

Sa podrazumevanim parametrima: prvi predmet stiže posle `10 / 0.5 = 20 s`, a posle 40 s traka je prešla 20 m i isporučila `(20 - 10) / 2 + 1 = 6` predmeta. Proveravaju ga testovi `ReferenceBelt_DeliversTheFirstItem_AfterTheWholeLength` i `ReferenceBelt_After40Steps_HasDelivered6Items`.

## Pretpostavke i granice primene

- Brzina se menja trenutno; nema ubrzanja ni inercije.
- Predmeti su tačke na jednakom razmaku; nema težine, zagušenja ni padanja sa trake.
- Poređenje pređenog puta sa dužinom koristi toleranciju `1e-9`, da zaokruživanje ne pomeri trenutak isporuke.
- Rezultat zavisi samo od početnog stanja i niza koraka i komandi, pa je ponovljiv (NF-SC-05).
- Svaka instanca ima sopstveno stanje; dve trake se ne mešaju.