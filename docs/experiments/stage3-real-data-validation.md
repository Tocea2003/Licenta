# Validarea twin-ului pe poziții reale (etapa 3, continuare)

Prima comparație a twin-ului cu trafic real: o singură înregistrare de o seară, redată prin `TripMatcher`
([ADR-007](../adr/007-trip-matching.md)) și prin calculul de headway/bunching
([ADR-009](../adr/009-headways-and-bunching.md)), pusă lângă o simulare a acelorași linii și ore trecută prin
**același cod**. Aici apar numai agregate: rândurile brute, coordonatele și identificatorii de vehicul nu sunt în git.

**Pe scurt**

- 91,4% din poziții se pot lega de o cursă, la o abatere mediană de 3,2 m față de traseu. Asta e **acoperire, nu
  acuratețe**: cursa reală a fiecărui autobuz nu e cunoscută.
- Simulatorul cu parametrii impliciți (cei din experimentele de holding) nu seamănă cu seara măsurată: cursele lui
  durează de 1,51 ori timpul din orar, cele reale de 1,10 ori (mediane).
- Cu cerere ×0,35 și dwell de bază 3 s, durata, staționarea și întârzierea se apropie de real, inclusiv pe jumătatea
  de seară nefolosită la reglare. Parametrii nu sunt însă bine determinați (§6).
- Pe liniile 1 și 2, pe toată seara, CV-ul real al headway-ului e de 1,6–2,4 ori cel simulat (în a doua jumătate
  diferența e mai mică). Apare și într-un calcul care nu folosește matcher-ul. Din model lipsesc, între altele,
  abaterile la plecarea de la capăt.
- **Alertele de bunching pe date reale nu sunt de încredere**: 33,5 episoade pe oră, iar 46% dintre ele se deschid cu
  urmăritorul pe o cursă care încă nu trebuia să plece.

## 1. Datele

| | |
|---|---|
| Sursă | JSON-ul de vehicule republicat de aplicația de referință a coordonatorului ([ADR-005](../adr/005-external-live-source-thoreb.md)); API nedocumentat, al unui terț |
| Interval | marți, 22 dec. 2026, 17:49:28–19:38:44 (1 h 49 min), un răspuns la ~5 s (1252 răspunsuri) |
| Volum | 111 385 de rânduri, din care 1 341 „moarte” (vechi de peste 120 s); 108 381 de poziții noi |
| Vehicule | 98 identificatori, ~89 pe răspuns; 97 pe linii din orar (linia 100 nu are curse în rețea) |
| Câmpuri folosite | vehicul, linie, poziție, vechimea poziției, numele stației raportate |
| Rețea | GTFS Tursib pentru 22 dec. 2026, ca `TransitNetworkDto` (SHA-256 `052ece2c5bdac720e0b3c5962f038189fc380a6d8b4bbc8798256a101ae75150`) |
| Înregistrare | SHA-256 `a24857b627aa02936480cd720c660abba8d4574ed34cc0a44024e63aed5b1985`, locală, ignorată de git |

Sursa dă și viteză (la 66% din rânduri) și direcție (98%). Nu le folosim: atât la real, cât și la simulat, viteza și
direcția se deduc din poziții succesive, ca diferențele să vină din date, nu din cod.

## 2. Metoda: ce se compară cu ce

Comanda `validate` din `BusSimulator` (codul în `Tursib.Transit/Validation/`) rulează offline:

1. **Real**: pozițiile înregistrate, în ordinea timpului, prin `TripMatcher` (fără id de cursă și fără sens declarat),
   apoi prin `HeadwayCalculator` și `BunchingDetector`, la fiecare 10 s, ca twin-ul din backend.
2. **Orar exact**: simulare fără zgomot și fără pasageri, cu 10 s de staționare. Arată ce citesc măsurătorile când nu
   există nicio abatere.
3. **Simulator implicit** și **calibrat**: câte 10 semințe, aceleași linii și ore, citite la momentele exacte ale
   răspunsurilor reale, cu poziții vechi de 1–3 s. Matcher-ul nu vede cursa adevărată.

Măsurătorile de stație (staționare, întârziere, headway) vin din momentul în care traiectoria potrivită trece de o
zonă de ±40 m în jurul stației. Sunt aceleași formule pentru toate coloanele. **KS** e distanța
Kolmogorov–Smirnov față de real (0 identic, 1 disjunct); e folosită ca mărime a diferenței, nu ca test statistic,
pentru că pozițiile dintr-o seară nu sunt independente.

## 3. Modificările de matcher

Pe înregistrare au apărut două comportamente greșite, corectate în `TripMatcher` și acoperite de teste care pică fără
corecție:

| Regulă nouă | Test |
|---|---|
| Fără sens declarat, un autobuz care stă în mijlocul traseului nu trece pe cursa din sensul opus (la mai puțin de 200 m de capăt, poate) | `ABusStandingMidRoute_IsNotTurnedRound` |
| Un vehicul care își schimbă linia pierde cursa veche imediat | `AVehicleThatChangesLine_LeavesTheOldLinesTrip` |

Efectul pe aceeași înregistrare (matcher-ul din `main` față de cel nou):

| Indicator | Vechi | Nou |
|---|---:|---:|
| Schimbări de sens înainte de 90% din traseu, pe oră-vehicul | 1,77 | 1,18 |
| Stația raportată e doar pe sensul opus | 2,8% | 2,2% |
| Stația raportată e pe traseul cursei | 97,0% | 97,6% |
| Stația raportată la cel mult o stație distanță | 96,1% | 96,7% |
| Episoade de bunching pe oră | 43,4 | 33,5 |
| Schimbări de cursă în mers, pe oră-vehicul | 0,70 | 0,74 |
| Poziții pe o cursă ținută și de alt vehicul | 1,7% | 2,3% |
| Curse programate observate | 95,4% | 94,2% |
| Cursa corectă pe simulare (implicit, medie [min–max]) | 81,2 [77,3–83,9]% | 80,7 [78,8–82,5]% |

- Tot efectul vine din prima regulă. A doua **nu schimbă nimic pe această seară**; rămâne ca protecție, justificată
  doar de testul ei.
- Ultimele patru rânduri nu se îmbunătățesc, iar două se înrăutățesc puțin.
- Regulile au fost găsite și evaluate pe aceeași înregistrare, deci câștigul e optimist.

## 4. Potrivirea pe date reale

| Indicator | Real | Sim. implicit | Sim. calibrat |
|---|---:|---:|---:|
| Poziții potrivite | 91,4% | 98,0% | 99,7% |
| Nepotrivite: peste 60 m de traseu | 4,6% | 0,6% | 0,1% |
| Nepotrivite: în afara orarului | 2,4% | 0,4% | 0,0% |
| Nepotrivite: linie necunoscută | 1,1% | – | – |
| Abatere de la traseu, mediană / P90 (m) | 3,2 / 11,2 | 0 / 0 | 0 / 0 |
| Stația raportată = următoarea sau tocmai trecută | 96,0% | 94,1% | 98,8% |
| Curse programate complet în interval, observate (din 173) | 94,2% | 96,5% | 99,5% |
| **Cursa corectă** (adevărul există doar în simulare) | **necunoscut** | 80,7% | 98,6% |

Stația raportată de sursă e singura verificare externă. Ea confirmă poziția de-a lungul liniei și sensul, **nu cursa**:
două curse ale aceleiași linii au aceleași stații. Semnificația câmpului („stația următoare”) e presupusă de noi.

Acuratețea pe simulare scade cu întârzierea (98,6% când autobuzele întârzie puțin, 80,7% când întârzie mult) și cu
zgomotul GPS (97,4% în varianta calibrată cu 5 m pe axă). Nu e o estimare a acurateței reale.

## 5. Real față de simulare

Fiecare celulă: P10 / **mediană** / P90. Ultima coloană e distanța KS a variantei calibrate pe jumătatea de seară
nefolosită la reglare (18:44–19:38).

| | Real | Sim. implicit (KS) | Sim. calibrat (KS) | KS pe jumătatea nefolosită |
|---|---:|---:|---:|---:|
| Viteza între stații (km/h) | 15,2 / **25,4** / 38,4 | 13,4 / **24,9** / 42,4 (0,07) | 13,4 / **25,3** / 43,5 (0,08) | 0,09 |
| CV al timpului de mers pe tronson | 0,07 / **0,15** / 0,32 | 0,06 / **0,12** / 0,18 (0,26) | 0,08 / **0,16** / 0,24 (0,15) | 0,19 |
| Staționare în stație (s) | 0 / **15** / 29 | 19 / **54** / 125 (0,68) | 4 / **18** / 45 (0,22) | 0,21 |
| Treceri fără oprire măsurabilă | 22,5% | 0,4% | 6,2% | |
| Durată reală / programată | 0,92 / **1,10** / 1,33 | 1,16 / **1,51** / 2,25 (0,60) | 0,99 / **1,14** / 1,41 (0,16) | 0,22 |
| Întârziere, stații intermediare (s) | −402 / **106** / 418 | 9 / **286** / 1083 (0,31) | −6 / **100** / 405 (0,17) | 0,13 |
| Aceeași, 36 de linii la ≥ 20 min (s) | −56 / **140** / 452 | −503 / **434** / 1341 (0,40) | 27 / **169** / 515 (0,11) | 0,13 |
| Plecare de la capăt, aceleași linii (s) | −1 / **40** / 366 | 4 / **7** / 2406 (0,65) | 4 / **6** / 10 (0,80) | 0,81 |
| Headway (s) | 379 / **1184** / 2190 | 453 / **1157** / 2387 (0,06) | 492 / **1210** / 2327 (0,07) | 0,09 |
| Headway / headway programat | 0,54 / **0,96** / 1,39 | 0,66 / **1,00** / 1,38 (0,12) | 0,77 / **1,00** / 1,24 (0,14) | 0,17 |
| Timp staționat în afara stațiilor | 17,5% | 3,1% | 0,5% | |

- **Se potrivesc:** viteza între stații și distribuția headway-ului la nivel de rețea (dominată de orar).
- **Lipsesc din simulator:** abaterea la plecarea de la capăt (simulatorul pleacă la secundă), staționarea în afara
  stațiilor (semafoare, trafic) și trecerile fără oprire (cu dwell de bază, simulatorul oprește aproape peste tot).
- **Întârzierile negative mari** din real (P10 −402 s) apar mult mai slab pe liniile rare (−56 s), unde cursa e greu
  de confundat. Cele de pe liniile dese sunt probabil în parte curse atribuite greșit.
- Viteza „în mers” dedusă din poziții (mediană 24,7 km/h) e peste cea simulată (21,5). Câmpul de viteză al sursei,
  necitit de comandă, are mediana 22 km/h peste 5 km/h, deci diferența poate fi în parte efectul metodei.

### Regularitatea pe liniile cu cele mai multe observații

CV al headway-ului, medie pe stații. „Stația raportată” e calculat fără matcher, din momentul în care sursa schimbă
numele stației.

| Linia | Headway-uri reale | Orar | Real (matcher) | Real (stația raportată) | Sim. implicit | Sim. calibrat |
|---:|---:|---:|---:|---:|---:|---:|
| 2 | 316 | 0,19 | 0,68 | 0,69 | 0,42 | 0,31 |
| 1 | 381 | 0,13 | 0,48 | 0,49 | 0,25 | 0,20 |
| 11 | 235 | 0,11 | 0,38 | 0,42 | 0,46 | 0,21 |
| 5 | 139 | 0,29 | 0,27 | 0,24 | 0,40 | 0,32 |
| 10 | 147 | 0,08 | 0,19 | 0,18 | 0,25 | 0,16 |
| 14 | 141 | 0,07 | 0,16 | 0,17 | 0,17 | 0,13 |
| 17 | 101 | 0,18 | 0,18 | 0,19 | 0,28 | 0,23 |
| 3 | 125 | 0,00 | 0,16 | 0,13 | 0,08 | 0,07 |
| 16 | 116 | 0,00 | 0,07 | 0,08 | 0,06 | 0,04 |
| 19 | 104 | 0,00 | 0,06 | 0,12 | 0,04 | 0,03 |

Cele două calcule reale concordă pe liniile 1, 2 și 11, deci neregularitatea de acolo nu e produsă de matcher. În a
doua jumătate a serii e mai mică (linia 2: 0,32; linia 1: 0,35), dar tot peste varianta calibrată (0,23; 0,15).
Headway-urile fiind din aceleași poziții, un vehicul lipsă din sursă ar dubla un interval în ambele calcule.

### Episoadele de bunching

| | Real | Sim. implicit | Sim. calibrat | Sim. calibrat, zgomot 5 m |
|---|---:|---:|---:|---:|
| Episoade pe oră | 33,5 | 69,3 | 2,4 | 10,1 |
| Durata mediană (s) | 180 | 80 | 120 | 40 |
| Autobuzele ajung la < 150 m | 48% | 31% | 36% | 24% |
| Urmăritorul pe o cursă încă neîncepută | 46% | 69% | 18% | 65% |
| Headway sub 0,25 din cel programat | 2,6% | 2,6% | 0,5% | 0,7% |

Simulatorul nu pleacă niciodată mai devreme, deci acolo un urmăritor pe o cursă încă neîncepută e **sigur** atribuit
greșit. Pe date reale nu se poate deosebi de o plecare în avans, dar face îndoielnic headway-ul programat din spatele
a aproape jumătate dintre episoade. Nici numărul episoadelor nu e robust: decalarea cu până la 5 s a momentelor de
evaluare l-a schimbat cu ~10% (55 față de 61).

## 6. Calibrarea

- Grilă pe prima jumătate (17:49–18:44): `cv` ∈ {0,15; 0,2; 0,3}, `pax` ∈ {0,1; 0,2; 0,35; 0,5} pasageri/min/stație,
  `base` ∈ {3; 8; 15} s, cu `board` = 2,5 s și `max` = 14 m/s, 3 semințe.
- Criteriu: media KS pentru viteza între stații, CV pe tronson, staționare, întârziere intermediară, durată
  reală/programată și headway/programat.
- Ales: `cv=0.2, pax=0.35, base=3` (KS mediu 0,163). Următoarea variantă, `pax=0.2, base=8`, are 0,178: cererea și
  dwell-ul de bază se compensează și **nu pot fi separate** din aceste date.
- Cu zgomot gaussian de 5 m pe axă, aceiași parametri citesc 10 s de staționare în loc de 18 (real: 15). Parametrii
  de dwell depind deci de zgomotul presupus. Zona de ±60 m în loc de ±40 m schimbă puțin rezultatele reale
  (staționare medie 17 s în loc de 15).
- Legătura dwell–headway (mecanismul care produce bunching în simulator): pe real −0,0008 ± 0,0014 s/s pe toată
  seara, dar 0,006 ± 0,003 și 0,005 ± 0,002 pe cele două jumătăți (calibrat: 0,011; implicit: 0,024). Semnalul e slab
  și depinde de fereastră. Nu putem spune nici că există, nici că lipsește.

## 7. Ce înseamnă pentru etapa 4

- Cererea implicită (×1,0) nu e compatibilă cu seara măsurată. Concluziile de la ×1,0 din
  [stage4-holding-real-lines.md](stage4-holding-real-lines.md) nu trebuie prezentate ca valabile pentru Sibiu.
- Nici concluzia „la cerere mică holding-ul nu are ce corecta” (§6 acolo) nu se transferă: pe liniile 1 și 2 există
  neregularitate pe care modelul cu cerere mică nu o produce.
- **Făcut 2026-12-23:** întârzierea la plecarea de la capăt e acum în simulator și apropie mult regularitatea de cea
  reală (episoade pe oră 2,4 → 25,5, real 33,5; CV pe linia 1 0,20 → 0,48, real 0,48). Experimentele de holding au fost
  reluate: [stage4-holding-calibrated.md](stage4-holding-calibrated.md).
- Rămân de modelat întârzierile corelate de trafic și staționarea în afara stațiilor.

## 8. Ce nu se poate concluziona

- **O singură seară de 109 minute**, într-o zi cu trei zile înainte de Crăciun, de la vârf spre seară. Nimic despre
  dimineață, weekend, altă lună sau variația de la o zi la alta.
- **Fără adevăr de referință**: cursa, întârzierea, headway-ul programat și episoadele depind toate de matcher.
- **Sursă terță nedocumentată**: nu știm ce filtrează sau netezește, dacă lipsesc vehicule și ce înseamnă exact
  câmpurile.
- **Fără numărători de pasageri**: cererea ×0,35 este o valoare care reproduce câteva distribuții, nu o măsurătoare.
- **Calibrare și matcher reglate pe aceeași seară** pe care sunt evaluate; jumătatea „nefolosită” e din aceeași seară.
- Comportamentul twin-ului live (Kafka, întârzieri de transport) nu a fost testat cu aceste date; redarea e offline.

## 9. Reproducere

Necesită înregistrarea (locală) și rețeaua zilei (`GET /api/twin/network?date=2026-12-22` pe un backend local).

```bash
dotnet run -c Release --project BusSimulator -- validate \
  --network local-data/network/network-2026-12-22.json \
  --recording local-data/real-positions/positions-2026-12-22.jsonl.gz \
  --seeds 10 --calibrated cv=0.2,pax=0.35,base=3,board=2.5,max=14
# jumătatea nefolosită la reglare: --from 18:44 ; reglarea: --to 18:44
# sensibilități: --noise 5 ; --zone 60
```

Comparația „matcher vechi” din §3 s-a făcut rulând aceeași comandă cu `TripMatcher.cs` din `main` (commit `9f421c5`).
