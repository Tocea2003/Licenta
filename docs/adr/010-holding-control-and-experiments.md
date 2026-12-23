# ADR-010: Politici de holding și experimente offline cu numere aleatoare comune

- **Stare:** Acceptat
- **Data:** 2026-12-18

## Context
Etapa 4 răspunde la întrebarea centrală a lucrării: *cât reduc politicile de holding (reținerea
autobuzelor la stații de control) bus bunching-ul și așteptarea pasagerilor, și cât costă în
timp de parcurs?* Motorul de simulare (ADR-006) face deja ca bunching-ul să apară de la sine și
are un cârlig de control (`IHoldingPolicy`, `IControlStopSelector`), dar acesta era folosit doar
cu `NoControlPolicy`. Constrângeri:

- Compararea „cu și fără control" trebuie să vină din politică, nu din noroc diferit.
- O singură rulare e o observație; o concluzie are nevoie de replicări și de intervale de încredere.
- Validatorul de ingestie respinge timestamp-uri nefresh, deci o zi simulată accelerată nu poate
  trece prin Kafka (ADR-006).
- Nu avem numărători reale de pasageri, deci metricile trebuie definite din ce produce simularea:
  evenimentele de stație (`StopEvent`).
- Etapa 4A (în paralel) își construiește propriile calcule de headway pentru backend; experimentele
  nu trebuie să depindă de ele.

## Decizie
- **Două politici simple în `Tursib.Transit/Control/`.** `ThresholdHoldingPolicy(alpha=0,8,
  maxHold=120 s)`: `hold = clamp(α·H − h_față, 0, max)`, adică reține un autobuz până e cel puțin
  `α·H` în urma celui din față. `DaganzoHoldingPolicy(slack=60 s, α=0,6, max=180 s)`, în spiritul
  lui Daganzo (2009): `hold = clamp(slack + α·(H − h_față), 0, max)`. Nicio politică nu reține
  fără interval în față (primul autobuz) sau fără interval programat. `DefaultControlStopSelector`
  alege prima stație și stațiile cele mai apropiate de 1/3 și 2/3 din lungimea traseului: puține
  stații bine distribuite, ca să reseteze intervalul de câteva ori pe cursă fără să se plătească
  reținere peste tot.
- **Holding decis de motor cu intervalele sale exacte.** Când un autobuz termină îmbarcarea la o stație
  de control, `SimulationEngine` construiește `HoldingContext` din propria stare: interval înainte
  (timpul de la plecarea planificată a autobuzului precedent din aceeași stație), interval înapoi
  (decalajul urmăritorului la stația anterioară, dacă se știe), intervalul programat (diferența de
  orar față de cursa precedentă) și întârzierea. Reținerea se adaugă plecării (status `holding`,
  `StopEvent.HoldSec`, `HoldRecord`). Pasagerii care sosesc în timpul reținerii se urcă în timpul ei, fără
  dwell suplimentar, ca să nu se piardă pasageri. O politică se transmite per rulare. La prima stație,
  reținerea întârzie dispecerizarea (o întârziere injectată la indexul 0 se aplică acum; înainte nu
  avea efect).
- **Numere aleatoare comune.** Fiecare tragere e cheiată de `(sămânță, cursă, stație, fel)` (ADR-006) și nu
  depinde de politică sau de ordinea evenimentelor: pentru aceeași sămânță, timpul de mers pe fiecare
  segment e identic sub orice politică (verificat în test). Diferența dintre politici pe o sămânță e
  deci pereche, iar intervalele de încredere ale diferențelor sunt mult mai înguste decât cu replicări
  independente. Tragerile de pasageri au aceleași fluxuri uniforme, dar media Poisson depinde de interval,
  așa că numărul de pasageri diferă acolo unde diferă intervalele (e dorit).
- **Metrici din `StopEvent` (`Tursib.Transit/Experiments/MetricsCalculator`).** CV al intervalelor de
  plecare (mediat peste stații, fără prima și ultima), așteptare medie `E[H²]/(2·E[H])`, așteptare în exces
  față de orar, episoade de bunching (interval < 0,25 × programat; stații consecutive ale aceleiași perechi =
  un episod), hold mediu pe cursă și timp mediu de cursă. Definițiile exacte sunt în codul sursă și în
  `docs/experiments/stage4-holding.md`. Metricile nu depind de tipurile 4A (`Headways/`, `HeadwayStats`).
- **30 de replicări, IC 95%.** `ExperimentRunner.Run` rulează semințele `Seed..Seed+n−1` pentru fiecare
  politică, rezumă fiecare metrică ca medie ± IC 95% (cuantila Student pentru n < 30, normală 1,96 de la
  n ≥ 30) și calculează diferența pereche față de prima politică (baza). `ToMarkdown`/`ToCsv` produc
  tabelele din documentul de experimente.
- **Holding evaluat offline, în proces.** Experimentele rulează `SimulationEngine.RunToEnd(false)` (fără
  traiectorii: aceleași evenimente, mult mai rapid), nu prin MQTT/Kafka, din motive de timp
  (timestamp-urile nefresh sunt respinse) și de reproductibilitate (90 de rulări pe o secundă). Control
  aplicat unei flote reale (comenzi către șoferi) rămâne în afara scopului lucrării.
- **CLI.** `dotnet run --project BusSimulator -- experiment ...` se ramifică în `Main` înaintea serverului
  de health și a publisherilor; încarcă rețeaua dintr-un JSON (`TransitNetworkDto`), de la backend
  (`/api/twin/network`) sau o linie `synthetic`. Modurile `SIM_MODE` `legacy`/`schedule` rămân neschimbate.

## Consecințe
- (+) Rezultate reproductibile (același cod, aceleași semințe, aceleași tabele) și comparații pereche
  riguroase; efectul e și un test automat (`Holding_ReducesHeadwayVariationAndBunching_AtTheCostOfTripTime`).
- (+) Costul de timp apare explicit lângă câștig: pe linia sintetică de 12 stații (cerere ×1,5, patru
  întârzieri de 240 s), `threshold` reduce CV al intervalelor cu 23% pentru +4% timp de cursă, iar
  `daganzo` cu 56% pentru +28% (slack-ul se plătește la fiecare stație de control; reținerea converge la
  `slack/(1−α)` = 150 s). Nu există politică gratuită.
- (+) Aceleași politici pot fi reutilizate de o consolă de dispecer (etapa 4D) dacă interfața rămâne `HoldSeconds(ctx)`.
- (−) Rezultatele depind de un model de cerere presupus (Poisson constant, fără numărători reale) și de o
  rețea sintetică; sunt ordine de mărime și direcții, nu predicții pentru Sibiu.
- (−) **Completare 2026-12-22, linii reale** (`docs/experiments/stage4-holding-real-lines.md`): pe orarul Tursib,
  la cerere ×1,0, `threshold` scade așteptarea cu 18,6 ± 1,6 s pe linia 2 și 10,3 ± 1,5 s pe linia 1 la vârf
  (+35 și +20 s pe cursă), dar numai cu 1,6 ± 0,9 s pe linia 5. `daganzo` cu slack de 60 s costă 2,5–6 minute
  pe cursă și crește așteptarea pe liniile regulate; cu slack 0 scade așteptarea cel puțin la fel de mult, la
  58–67 s pe cursă. La o cerere compatibilă cu duratele din orar (×0,15) bunching-ul aproape dispare, iar
  holding-ul nu mai aduce un câștig practic. Concluzia depinde deci de calibrarea cererii. Intervalul programat
  transmis politicilor este acum cel față de plecarea precedentă din aceeași stație, indiferent de tipar, iar
  plecările dublate nu sunt reținute.
- (−) **Completare 2026-12-23, model calibrat** (`docs/experiments/stage4-holding-calibrated.md`): cu parametrii
  calibrați pe o seară de poziții reale și cu întârzieri la plecarea de la capăt, `threshold` câștigă 6–15 s
  (1,7–3% din așteptare), din care 9–13 s și fără reținere la capăt. Fără acele întârzieri câștigul era sub 5 s,
  iar cu întârzieri moderate e 2–8 s: rezultatul depinde de neregularitatea plecărilor.
- (−) Așteptarea măsurată e doar la stație; timpul în plus al pasagerilor deja îmbarcați nu e inclus.
- (−) Motorul nu modelează depășirea sau capacitatea vehiculului; politica Daganzo are un tranzient de
  pornire (reținerea crește de la 0 la regimul stabil) care influențează puțin media pe o fereastră de 3 ore.
- (−) Intervalele folosesc cuantila normală la n = 30 (cu ~4% mai înguste decât `t`); se poate trece la `t`
  dacă un evaluator o cere.
