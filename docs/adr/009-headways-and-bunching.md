# ADR-009: Headway-uri și detecția bus bunching

- **Stare:** Acceptat
- **Data:** 2026-12-18

## Context
Etapa 4 vrea să *controleze* bus bunching-ul (autobuze care circulă în convoi pe aceeași linie).
Înainte de orice control (holding, ADR-010+) trebuie să *măsurăm* fenomenul: cât de departe, în
distanță și în timp, e fiecare autobuz de cel din fața lui, cât ar fi trebuit să fie după orar și
când o pereche devine un „incident” de bunching. Aceleași cifre alimentează consola dispecerului
(etapa 4D) și, mai târziu, evaluarea experimentelor de holding.

Avem deja tot ce trebuie: `TripMatcher` (ADR-007) dă fiecărui vehicul o cursă și o distanță pe
shape, iar twin-ul (ADR-008) păstrează pentru fiecare vehicul un inel de traiectorie (timp,
distanță). Lipsesc: o definiție precisă a headway-ului, o regulă de pereche, un detector cu
histereză (un singur eșantion prost nu trebuie să genereze alarmă) și un loc unde să rămână
incidentele.

Constrângeri: logica rămâne în biblioteca pură `Tursib.Transit` (ADR-004, fără EF/IO), producția
(fără Kafka) nu se schimbă, iar un dispecer nu poate fi spamat de alarme care se deschid și se
închid la fiecare 2 secunde.

## Decizie
### Definiții (`Tursib.Transit/Headways/`)
- **Perechi.** Vehiculele *potrivite* (cu `TripMatch`) ale aceleiași perechi (linie, sens) se
  ordonează după distanța pe **pattern-ul canonic** al liniei/sensului (`CanonicalPattern`); fiecare
  vehicul formează o pereche cu cel din fața lui (*leader*; *follower* = cel din spate). Sensurile
  opuse și vehiculele nepotrivite nu se împerechează. Sunt „în serviciu” doar vehiculele aflate cu
  cel puțin 20 m după prima și cu cel puțin 20 m înaintea ultimei stații canonice: două autobuze care
  așteaptă în capăt (layover) nu sunt bunching.
- **Hartă pe pattern-ul canonic.** O linie are uneori mai multe pattern-uri (variante, curse scurte).
  Distanța fiecărui vehicul se transformă în distanță canonică (`PatternMap`): ancorăm pe stațiile
  comune ale celor două pattern-uri, în ordine (căutare greedy înainte, deci bucle și stații repetate
  rămân monotone), interpolăm liniar între ancore și păstrăm decalajul constant al ultimei ancore în
  afara lor. Dacă pattern-urile nu au nicio stație comună, vehiculul nu se împerechează (alegerea
  conservatoare: nu inventăm o corespondență). Pentru vehiculele de pe pattern-ul canonic harta e
  identitatea.
- **Headway în distanță** = `d_leader − d_follower` (metri, pe axa canonică).
- **Headway în timp (observat)** = `now − t`, unde `t` e momentul în care *leader-ul* a fost la
  distanța curentă a follower-ului, citit din traiectoria lui (`ITrajectory`, interpolare liniară; la
  distanțe repetate se ia prima trecere). `null` când traiectoria nu acoperă acea distanță (istoric
  prea scurt, leader-ul nu a ajuns încă).
- **Headway planificat** = diferența `ScheduledSecAt` a celor două curse în punctul în care se află
  follower-ul (distanța canonică, readusă pe pattern-ul fiecărei curse); dacă orarul nu se poate
  evalua, diferența orelor de plecare.
- **Raport** = headway în timp / headway planificat; `null` dacă oricare lipsește sau headway-ul
  planificat e < 1 s (curse inversate în orar).
- **Statistici** (`HeadwayStats`): `CV` (abatere standard populațională / medie) și **timpul mediu de
  așteptare** al unui pasager care ajunge aleator `E[H²]/(2E[H]) = (E[H]/2)(1 + CV²)`. Headway-uri
  egale dau `H/2`; `[2, 18]` min dau 8,2 min în loc de 5: costul pasagerului al bunching-ului.

### Severitate și prag-uri (`BunchingOptions`)
| Severitate | Condiție |
|---|---|
| `Bunched` | raport < 0,25 **sau** distanță < 150 m (ambele vehicule în serviciu) |
| `Warning` | raport < 0,5 |
| `None` | altfel |

*Completare, 2026-12-30:* două curse programate la mai puțin de un minut una de alta (plecare dublată) nu sunt niciodată
`Bunched`, la fel ca în metricile experimentelor (ADR-010). Până atunci, regula de 150 m le semnala greșit.

Valorile sunt implicite și configurabile în secțiunea `Twin` (`BunchingWarningRatio`,
`BunchingBunchedRatio`, `BunchingAbsoluteDistanceM`, `BunchingOpenAfter`, `BunchingCloseRatio`,
`BunchingCloseAfter`).

### Episoade cu histereză (`BunchingDetector`)
- Un episod se **deschide** după `OpenAfter = 2` evaluări consecutive cel puțin `Warning`; `StartedAt`
  e momentul primei evaluări proaste. Un singur eșantion prost nu deschide nimic.
- Se **închide** după `CloseAfter = 2` evaluări consecutive „recuperate”: raport > `CloseRatio = 0,6`
  (mai sus decât `WarningRatio`, deci o bandă moartă 0,5–0,6 evită clipirea) și distanță ≥ 150 m;
  când raportul lipsește contează doar distanța. O pereche care dispare (un vehicul a plecat, ordinea
  s-a schimbat) se socotește recuperată.
- **O pereche = un episod.** Cheia e perechea *neordonată* (linie, sens, {a, b}), deci un depășire
  (leader și follower își schimbă locurile) nu deschide un al doilea episod. Se rețin minimul raportului,
  minimul distanței și severitatea maximă. `MinRatio = 1` înseamnă că episodul a pornit doar din
  regula de distanță (nu s-a observat niciun raport).
- `Evaluate` întoarce doar episoadele *deschise sau închise* de evaluarea respectivă.

### Backend
- `TwinService` evaluează headway-urile la fiecare `Twin:BunchingEvaluateEverySec` secunde (implicit
  10, rotunjit la un tick de `EvaluateEverySec`); un episod se deschide deci după ~20 s și se închide
  după ~20 s, nu după 4 s. Sunt luate doar vehicule potrivite, cu ultima poziție mai nouă de
  `Twin:HeadwayMaxAgeSec` (60 s). Traiectoriile se construiesc din inelul `VehicleTwin` (distanțe pe
  pattern-ul vehiculului, mapate canonic) plus punctul curent.
- **Persistență:** tabelul `BunchingEvents` (`Id` Guid, `RouteId`, `DirectionId`, vehiculele,
  `StartedAt`/`EndedAt` UTC, `MinRatio`, `MinDistanceM`, `MaxSeverity` `warning|bunched`), index pe
  `(RouteId, StartedAt)`, migrarea `AddBunchingEvents`. Episoadele sunt rare, deci `BunchingRecorder`
  face insert la deschidere și update (același rând) la închidere, printr-un `DbContext` scoped; o
  eroare de bază de date e logată și înghițită, bucla twin-ului nu se oprește. Nu se persistă
  eșantioanele de headway (sunt recalculabile din istoricul de poziții, ADR-003).
- **SignalR:** la deschidere și la închidere, mesajul `bunching` (un episod + `closed`) merge în
  grupul `route-{id}` al liniei (același `WatchRoute` ca mesajul `twin`).
- **REST:** `GET /api/twin/routes/{routeId}/headways?directionId=` (public, doar citire, gol când
  twin-ul e oprit), `GET /api/bunching/events?from=&to=&routeId=` (Admin; unix sau ISO; fereastră ≤ 7
  zile, altfel 400; episoadele care se suprapun ferestrei, cele mai noi primele) și
  `GET /api/bunching/summary?date=yyyy-MM-dd` (Admin; episoade pornite în ziua locală
  Europe/Bucharest, per linie, cu câte sunt încă deschise).
- Totul rămâne **oprit fără Kafka**, ca twin-ul (ADR-008): `BunchingRecorder` se înregistrează odată cu
  `TwinService`, iar endpoint-ul de headway-uri răspunde gol.

## Consecințe
- Avem o măsură obiectivă, reproductibilă și testată (CV, timp de așteptare, episoade) a bunching-ului,
  pe care etapa 4B o poate compara înainte/după holding folosind aceleași funcții pure.
- Raportul depinde de calitatea traiectoriei: la început (inel gol) sau după o lipsă de date, headway-ul
  în timp e `null`; atunci doar regula de 150 m poate semnala. Inelul are sărituri mici înapoi (GPS),
  iar „prima trecere” le absoarbe cu o eroare de câteva secunde.
- Traiectoria folosește pattern-ul curent al vehiculului pentru tot inelul; la schimbarea cursei
  (capăt de linie) inelul amestecă două pattern-uri câteva minute. Efect mic: vehiculele de la capăt
  sunt oricum excluse din împerechere.
- Pragurile fixe (0,25 / 0,5 / 150 m) sunt un punct de plecare; pe linii cu frecvență mică (headway
  planificat de 30+ min) regula de 150 m e rar relevantă, iar pe linii foarte dese (2 min) 0,5 e deja
  o diferență de un minut — de recalibrat cu date reale.
- Un episod deschis când backend-ul se oprește rămâne cu `EndedAt = null` în baza de date (nu există
  încă o „curățare la pornire”); rezumatul îl numără ca deschis.
