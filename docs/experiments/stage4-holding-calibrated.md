# Holding cu modelul calibrat pe poziții reale

Reluarea experimentelor din [stage4-holding-real-lines.md](stage4-holding-real-lines.md) cu parametrii simulatorului
calibrați pe pozițiile înregistrate ([stage3-real-data-validation.md](stage3-real-data-validation.md)) și cu mecanismul
care lipsea acolo: **autobuzele nu pleacă de la capăt la secundă**. Rulat local pe 2026-12-23.

**Pe scurt**

- Fără întârzieri la plecare, simulatorul are mult mai puțin bunching decât realitatea (2,4 episoade pe oră față de
  33,5). Cu întârzieri de la plecare de mărimea celor măsurate ajunge la 25,5, iar regularitatea pe linia 1 coincide cu
  cea reală. Nu s-a ajustat alt parametru.
- Cu acest model, la cererea calibrată, holding-ul cu prag reduce așteptarea medie cu **6–15 s (1,7–3%)**, pentru
  48–73 s în plus pe cursă. `daganzo` fără slack: **13–26 s (3–5,5%)**, pentru aproximativ 2,5 minute.
- **Cea mai mare parte din câștig rămâne fără reținere la capăt** (ca în controlul live, ADR-013): 9–13 s cu
  `threshold`, cu mai puțin timp pierdut pe cursă.
- Cu întârzieri moderate (coadă de trei ori mai scurtă) câștigul cu `threshold` scade la 2–8 s. **Cât de mare e
  efectul depinde deci de cât de neregulate sunt plecările**, iar asta e măsurată într-o singură seară.
- `threshold` și `daganzo` fără slack reduc semnificativ așteptarea în toate cele 330 de cazuri rulate. `daganzo` cu
  slack de 60 s o crește uneori și costă 3–6 minute pe cursă.

## 1. Mecanismul adăugat: întârzierea la plecare

Fiecare cursă primește o întârziere la prima stație, `min(900, 34 · e^(σ·N(0,1)))` secunde, trasă o dată pe
(sămânță, cursă), deci aceeași pentru toate politicile. Pasagerii sosiți între timp urcă în autobuzul întârziat.
`σ = 1,84` („măsurate”) reproduce mediana și P90 ale plecărilor reale de pe liniile rare; `σ = 1,0` („moderate”)
dă un P90 de aproximativ 2 minute. Opțiunea e oprită implicit (`--model ...,late=34,sigma=1.84`).

Validare cu `BusSimulator validate`, pe aceeași înregistrare, 10 semințe:

| | Real | Fără întârzieri | Moderate | Măsurate |
|---|---:|---:|---:|---:|
| Întârziere la prima stație, linii rare: P10 / mediană / P90 (s) | −1 / 40 / 366 | 4 / 6 / 10 | 16 / 40 / 138 | 9 / 41 / 488 |
| Headway / headway programat: P10 / mediană / P90 | 0,54 / 0,96 / 1,39 | 0,77 / 1,00 / 1,24 | 0,73 / 1,00 / 1,29 | 0,53 / 1,00 / 1,43 |
| Episoade de bunching pe oră | 33,5 | 2,4 | 6,2 | 25,5 |
| Episoade în care autobuzele ajung la < 150 m | 48% | 36% | 28% | 43% |
| Headway sub 0,25 din cel programat | 2,6% | 0,5% | 1,2% | 4,6% |

Regularitatea pe linii (CV al intervalelor):

| Linie | CV real | CV fără întârzieri | CV moderate | CV măsurate |
|---:|---:|---:|---:|---:|
| 2 | 0,68 | 0,31 | 0,36 | 0,50 |
| 1 | 0,48 | 0,20 | 0,28 | 0,48 |
| 11 | 0,38 | 0,21 | 0,22 | 0,28 |
| 5 | 0,27 | 0,32 | 0,36 | 0,47 |
| 10 | 0,19 | 0,16 | 0,19 | 0,26 |
| 14 | 0,16 | 0,13 | 0,14 | 0,23 |
| 17 | 0,18 | 0,23 | 0,23 | 0,25 |
| 3 | 0,16 | 0,07 | 0,13 | 0,27 |
| 16 | 0,07 | 0,04 | 0,06 | 0,16 |
| 19 | 0,06 | 0,03 | 0,05 | 0,15 |

Linia 1 coincide, linia 2 se apropie mult (0,31 → 0,50 față de 0,68). Pe liniile 3, 5, 16 și 19 varianta măsurată
**depășește** realul: o singură distribuție pentru toate liniile e prea mult acolo. Liniile 2 și 11 rămân sub real.

## 2. Ce s-a rulat

- Rețeaua din 16 decembrie 2026, 30 de semințe, aceleași trageri aleatoare pentru toate politicile, IC 95% pe
  diferențele pereche.
- Linia 1 (dir. 0), 2 (dir. 0), 5 (dir. 1) și 11 (dir. 0) între 06 și 09, și linia 1 între 10 și 13.
- **Calibrare A** (`pax=0.35, base=3`), cea aleasă la validare, și **B** (`pax=0.2, base=8`), aproape la fel de bună.
- Cerere ×0,5–×4; zgomot pe tronson `cv` 0,2 (calibrat), 0,35, 0,5; întârzieri la plecare: fără, moderate, măsurate;
  cu și fără reținere la capăt.
- 1320 de rânduri (330 de cazuri × 4 politici) în [stage4-holding-calibrated.csv](stage4-holding-calibrated.csv).

```bash
DOTNET_ROLL_FORWARD=Major dotnet build BusSimulator -c Release
python3 docs/experiments/run-holding-calibrated.py network-2026-12-16.json   # ~2 minute
```

## 3. Rezultatul principal (calibrarea A, cerere ×1)

Fiecare celulă de politică: Δ așteptare medie / Δ timp de cursă, în secunde, față de „fără control”.

| Linie | Plecări | Așteptare fără control (s) | Episoade | `threshold` | `daganzo`, slack 0 s | `daganzo`, slack 60 s |
|---|---|---:|---:|---:|---:|---:|
| L1 | fără întârzieri | 345 | 0,13 | −1,3 / +7 | −3,6 / +43 | +0,5 / +296 |
|  | moderate | 354 | 0,67 | −5,0 / +23 | −8,1 / +85 | −7,1 / +297 |
|  | măsurate | 404 | 8,33 | −10,7 / +67 | −20,4 / +157 | −28,7 / +300 |
| L2 | fără întârzieri | 443 | 2,93 | −4,6 / +18 | −7,3 / +51 | −4,8 / +286 |
|  | moderate | 446 | 4,20 | −7,5 / +33 | −9,2 / +78 | −7,0 / +285 |
|  | măsurate | 469 | 8,40 | −10,2 / +73 | −13,2 / +143 | −17,0 / +295 |
| L5 | fără întârzieri | 418 | 0,00 | −0,8 / +3 | −2,9 / +41 | +7,4 / +316 |
|  | moderate | 426 | 0,07 | −2,4 / +9 | −6,5 / +74 | +0,6 / +315 |
|  | măsurate | 477 | 1,83 | −14,6 / +48 | −26,1 / +153 | −28,7 / +315 |
| L11 | fără întârzieri | 500 | 0,10 | −1,9 / +8 | −4,4 / +53 | +7,4 / +259 |
|  | moderate | 507 | 0,57 | −4,4 / +19 | −7,8 / +93 | +4,7 / +267 |
|  | măsurate | 556 | 3,83 | −12,9 / +48 | −23,3 / +142 | −21,1 / +262 |
| L1 prânz | fără întârzieri | 303 | 0,03 | −1,4 / +10 | −3,2 / +45 | +5,6 / +350 |
|  | moderate | 318 | 1,30 | −6,2 / +30 | −10,8 / +89 | −6,8 / +344 |
|  | măsurate | 366 | 8,03 | −6,3 / +64 | −15,6 / +150 | −25,2 / +328 |

## 4. Fără reținere la capăt (plecări măsurate, cerere ×1)

| Linie | `threshold`: cu capăt | fără capăt | `daganzo` slack 0: cu capăt | fără capăt |
|---|---:|---:|---:|---:|
| L1 | −10,7 / +67 | −13,3 / +47 | −20,4 / +157 | −22,0 / +111 |
| L2 | −10,2 / +73 | −10,1 / +64 | −13,2 / +143 | −12,2 / +124 |
| L5 | −14,6 / +48 | −12,5 / +33 | −26,1 / +153 | −21,5 / +104 |
| L11 | −12,9 / +48 | −9,1 / +37 | −23,3 / +142 | −17,2 / +100 |
| L1 prânz | −6,3 / +64 | −11,6 / +45 | −15,6 / +150 | −19,6 / +103 |

Pe linia 1 la prânz câștigul cu `threshold` e chiar mai mare fără capăt. O explicație posibilă: reținerea la capăt se
decide înainte să se vadă cât întârzie cursele din urmă. N-am verificat-o.

## 5. Cererea (plecări măsurate)

Δ așteptare medie (s), calibrarea A / calibrarea B.

**`threshold`**

| Linie | ×0,5 | ×1 | ×1,5 | ×2 | ×3 | ×4 |
|---|---:|---:|---:|---:|---:|---:|
| L1 | −7,3 / −5,8 | −10,7 / −7,8 | −13,1 / −9,7 | −13,3 / −11,6 | −13,5 / −13,1 | −14,3 / −13,5 |
| L2 | −7,3 / −6,8 | −10,2 / −8,6 | −13,4 / −10,5 | −15,8 / −11,9 | −20,7 / −15,2 | −23,7 / −17,5 |
| L5 | −12,4 / −11,6 | −14,6 / −12,8 | −15,8 / −14,2 | −17,9 / −14,9 | −20,8 / −17,2 | −24,2 / −18,2 |
| L11 | −10,1 / −8,8 | −12,9 / −10,2 | −15,7 / −12,8 | −17,8 / −14,1 | −21,9 / −17,7 | −24,1 / −20,9 |
| L1 prânz | −5,2 / −4,9 | −6,3 / −5,5 | −7,4 / −6,1 | −8,7 / −6,9 | −13,1 / −8,1 | −13,7 / −9,4 |

**`daganzo`, slack 0 s**

| Linie | ×0,5 | ×1 | ×1,5 | ×2 | ×3 | ×4 |
|---|---:|---:|---:|---:|---:|---:|
| L1 | −15,0 / −12,1 | −20,4 / −15,4 | −26,1 / −18,6 | −30,4 / −22,0 | −38,4 / −27,3 | −41,5 / −31,8 |
| L2 | −8,6 / −7,4 | −13,2 / −10,4 | −17,6 / −13,2 | −21,4 / −15,7 | −30,7 / −20,4 | −39,1 / −25,0 |
| L5 | −22,1 / −20,4 | −26,1 / −22,7 | −29,1 / −25,3 | −32,8 / −26,7 | −40,5 / −31,1 | −49,1 / −34,4 |
| L11 | −18,3 / −16,5 | −23,3 / −19,0 | −30,0 / −22,1 | −36,3 / −25,8 | −51,0 / −33,4 | −63,3 / −41,4 |
| L1 prânz | −12,9 / −11,9 | −15,6 / −13,4 | −18,9 / −14,9 | −22,3 / −17,0 | −26,6 / −20,4 | −35,8 / −23,2 |

Câștigul crește cu cererea, dar mult mai puțin abrupt decât fără întârzieri: aici neregularitatea vine de la plecare,
nu doar din urcări.

## 6. Zgomotul pe tronson (fără întârzieri la plecare, cerere ×1)

| Linie | `threshold`, cv 0,2 | cv 0,35 | cv 0,5 |
|---|---:|---:|---:|
| L1 | −1,3 | −4,2 | −7,0 |
| L2 | −4,6 | −6,4 | −8,1 |
| L5 | −0,8 | −4,4 | −9,6 |
| L11 | −1,9 | −5,2 | −9,1 |
| L1 prânz | −1,4 | −5,4 | −7,9 |

## 7. Ce se poate susține în lucrare

- Fără plecări neregulate, un simulator de acest tip **subestimează mult** bunching-ul și beneficiul controlului.
- Cu întârzieri de la plecare calibrate pe date reale, holding-ul cu prag reduce așteptarea cu câteva procente, fără
  s-o crească în vreun caz testat, iar controlul doar pe traseu păstrează cea mai mare parte din efect.
- Un slack mare în controlul Daganzo se plătește în timp de cursă.
- **Nu** se poate susține o cifră anume pentru Sibiu: calibrarea vine dintr-o singură seară, scenariile sunt de
  dimineață, iar între plecările moderate și cele măsurate efectul cu `threshold` rămâne același pe linia 1 la prânz și
  crește de șase ori pe linia 5.

## 8. Limitări

- Întârzierea la plecare măsurată conține și erori de potrivire (curse atribuite greșit), deci coada ei poate fi
  supraestimată. De aici varianta moderată.
- Aceeași distribuție pentru toate liniile; întârzierea nu depinde de cât a întârziat vehiculul în cursa anterioară.
- Autobuzele nu pleacă niciodată în avans, deși în date unele o fac.
- `σ` a fost ales pe mediana și P90 ale plecărilor din aceeași seară pe care s-a făcut validarea. Regularitatea și
  episoadele nu au fost folosite la alegere.
- Cererea și staționarea fixă nu pot fi separate din poziții. Sunt necesare numărători de pasageri.
- Politicile folosesc intervalele exacte din simulare. Controlul live (4C) le estimează din poziții, deci ar obține
  probabil mai puțin.
- Nu există întârzieri corelate de trafic, capacitate a vehiculului sau mai multe zile de orar.
- Cazurile folosesc aceleași semințe, deci nu sunt independente; nu s-a corectat pentru comparații multiple.
