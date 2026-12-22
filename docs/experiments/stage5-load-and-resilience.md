# Încărcare și toleranță la defecte (etapa 5B)

Măsurători locale din 2026-12-22, făcute cu testele din `TursibBackend.Tests/Perf/` și
`TursibIngestion.Tests/Perf/`. Cifrele vin din rulări, inclusiv din cele proaste; CSV-urile brute sunt în
[`stage5-load/`](stage5-load/). Decizia de metodă e în [ADR-012](../adr/012-load-and-resilience-testing.md).

## 1. Răspunsurile pe scurt

- **Câte vehicule încap într-un ciclu de 2 s?** Cel puțin **5 000**, cât am măsurat. La 5 000 de vehicule, în cazul
  cel mai scump (fără id de cursă, 4 poziții per vehicul), un ciclu de calcul durează în medie **298 ms** (15% din 2 s),
  p99 **446 ms**, iar cel mai lent din 200 de cicluri a durat **580 ms**. La 2 000, același caz: medie
  **107 ms**, p99 **212 ms**, maxim **435 ms**. Cel mai lent ciclu din toate măsurătorile (855 ms, la 2 000, cu id declarat)
  încape și el. Mașina era ocupată cu alte programe în timpul acestor rulări.
- **Care e primul blocaj?** În configurația actuală, **capacitatea cozii, nu procesorul**: `TwinQueue` ține 20 000 de
  poziții, iar simulatorul trimite cam 4 poziții per vehicul la fiecare 2 s, deci peste **~5 000 de vehicule** coada
  aruncă poziții oricât de rapid ar fi calculul (plafon dedus din parametri; aruncarea la depășire e testată), fără rezervă pentru un tick
  întârziat. În producție se vede în `tursib_twin_queue_dropped_total` (ADR-011). În
  interiorul calculului, pe primul loc e **potrivirea prin inferență** la ritmul simulatorului (71 din 107 ms la
  2 000 de vehicule) și **calculul headway-urilor** când vine o singură poziție per vehicul (30 din 47 ms).
- **Față de rețeaua reală?** Simulatorul în modul vechi rulează 171 de autobuze (parametru al lui, ADR-003, nu
  mărimea flotei Tursib). Rândul de 250 de vehicule, peste acest număr, are p99 de cel mult 9 ms și maximul 25 ms.
  **Concurența maximă din orarul GTFS nu e măsurată**: feed-ul nu e în depozit. ADR-004 dă 2 451 de curse și 175 de
  pattern-uri într-o zi lucrătoare, dar fără duratele curselor nu rezultă câte circulă simultan.

Toate acestea privesc **calculul din proces**. Latența cap-coadă, brokerii, fan-out-ul SignalR și PostgreSQL nu au
fost măsurate (§7).

## 2. Configurația

| | |
|---|---|
| Mașina | Apple M5, 10 nuclee, 16 GB (`sysctl -n machdep.cpu.brand_string hw.ncpu hw.memsize`) |
| Sistem | macOS (Darwin 25.6.0) |
| .NET | SDK 10.0.400, runtime 10.0.11, cod `net9.0` rulat cu `DOTNET_ROLL_FORWARD=Major` |
| Build | Release, GC *workstation* (procesul de test; backend-ul web folosește implicit GC *server*, nemăsurat) |

**Rețeaua (sintetică).** Linii identice, în două sensuri, 25 de stații la 400 m, traseu șerpuit de 9,6 km cu un punct
la 50 m, curse de la 05:00 la 23:00. Flota crește **prin adăugarea de linii**, cu 10 autobuze pe linie (200 de linii și
64 000 de curse la 2 000 de vehicule, mult peste cele 2 451 de curse din ADR-004). Densitatea punctelor pe shape e o
alegere a noastră, nu o proprietate măsurată a feed-ului Tursib.

**Pozițiile** vin din `SimulationEngine` (sămânța 5), cu zgomot GPS gaussian de 8 m. Un autobuz care termină cursa preia
alta de pe linia lui, deci flota raportează fără pauze. Pasul simulatorului nu intră în cronometru.

**Un ciclu** = ce calculează un tick `TwinService`, într-un singur fir:
1. *potrivire*: `TripMatcher.Update` + eșantionul de traiectorie + `NetworkState.Update`, pentru fiecare poziție;
2. *headway-uri*: `HeadwayEvaluator.Compute` (traiectoriile canonice, apoi `HeadwayCalculator.Compute`);
3. *detector*: `BunchingDetector.Evaluate`.

În producție pașii 2–3 rulează o dată la 10 s, nu la 2 s; aici rulează în fiecare ciclu, deci totalul e **cel mai greu
tick**, nu cel mediu. Nu sunt incluse trimiterea SignalR și salvarea episoadelor.

**Încălzire:** 2 h simulate (1 440 de pași, care umplu și traiectoriile), apoi 60 de cicluri nemăsurate înaintea
fiecărei faze. **Percentile:** rangul cel mai apropiat, fără eliminarea valorilor extreme.

## 3. Două serii și de ce

| Serie | Cod | Rulări × cicluri | Condiții |
|---|---|---|---|
| **A. Codul actual** | după PR #33 (`8b445ee`) | 3 × 200 (la 5 000: 2 × 100) | **mașină ocupată**: load average 4,4–8,4 (un joc, o mașină virtuală), 17:53–18:16 |
| **B. Traiectorii pline** | `6254c8a`, cu istoric de 2 h per vehicul | 4 × 500 | mașină liniștită: load average 1,5–3,1, 16:44–17:32 |

Seria B a fost măsurată prima. Atunci `TwinService` avea un bug (§6): nu înregistra nicio traiectorie, deci benchmark-ul
a modelat comportamentul *intenționat*, cu inele de ~1 400 de eșantioane care treceau de la o cursă la alta.
PR #33 a reparat bug-ul și golește inelul la fiecare cursă nouă, deci rămân ~185 de eșantioane. Seria B e acum o
**limită superioară** pentru costul headway-urilor și singura măsurată în condiții liniștite. Se reia cu
`PERF_KEEP_HISTORY=1`.

A cincea rulare din seria B a fost oprită și **lăsată deoparte**: mașina devenise ocupată (la 1 000 de vehicule, 134 ms
în loc de ~35 ms), iar spre final a pornit din greșeală, pentru câteva secunde, un al doilea benchmark. În timpul primei
rulări din seria B au rulat și câteva build-uri și teste ale noastre.

## 4. Durata ciclului

Milisecunde. „Medie”, p95 și p99 sunt mediana valorilor pe rulări; în paranteză, minimul și maximul mediei între
rulări; „Maxim” e cel mai lent ciclu din toate rulările.

### Seria A: codul actual (mașină ocupată)

**O poziție per vehicul, cu id de cursă declarat**

| Vehicule | Medie ciclu | p95 | p99 | Maxim | Potrivire | Headway-uri | Detector | Poziții potrivite/s |
|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| 100 | 0,8 (0,7–0,8) | 1,4 | 1,6 | 3,0 | 0,14 | 0,6 | 0,07 | 727 mii |
| 250 | 2,1 (1,1–3,1) | 2,8 | 3,3 | 15,6 | 0,39 | 1,7 | 0,03 | 643 mii |
| 500 | 6,8 (2,8–7,1) | 11,7 | 16,4 | 21,0 | 1,23 | 5,5 | 0,10 | 406 mii |
| 1000 | 13,4 (7,1–20,2) | 25,7 | 30,4 | 59,5 | 2,24 | 11,0 | 0,19 | 446 mii |
| 2000 | 30,8 (30,7–47,9) | 71,9 | 91,0 | 137,1 | 4,76 | 25,9 | 0,33 | 420 mii |
| 5000 | 99,2 (91,2–107,3) | 169,7 | 187,8 | 217,2 | 18,36 | 80,0 | 0,88 | 274 mii |

**O poziție per vehicul, fără id de cursă (inferență)**

| Vehicule | Medie ciclu | p95 | p99 | Maxim | Potrivire | Headway-uri | Detector | Poziții potrivite/s |
|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| 100 | 1,3 (1,1–1,6) | 2,3 | 3,1 | 6,0 | 0,73 | 0,6 | 0,05 | 137 mii |
| 250 | 3,9 (1,6–4,8) | 5,9 | 7,1 | 9,7 | 1,74 | 2,1 | 0,05 | 144 mii |
| 500 | 7,1 (3,9–12,2) | 10,9 | 13,4 | 44,8 | 2,95 | 4,0 | 0,07 | 169 mii |
| 1000 | 16,4 (8,7–23,6) | 29,8 | 32,9 | 57,7 | 6,54 | 9,7 | 0,16 | 153 mii |
| 2000 | 47,5 (30,3–47,8) | 72,8 | 102,3 | 147,8 | 17,36 | 29,6 | 0,43 | 115 mii |
| 5000 | 129,3 (118,3–140,3) | 199,3 | 211,4 | 244,8 | 46,00 | 82,4 | 0,92 | 109 mii |

**Patru poziții per vehicul, cu id de cursă declarat**

| Vehicule | Medie ciclu | p95 | p99 | Maxim | Potrivire | Headway-uri | Detector | Poziții potrivite/s |
|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| 100 | 1,0 (0,7–1,1) | 1,7 | 2,3 | 3,2 | 0,47 | 0,6 | 0,01 | 840 mii |
| 250 | 3,1 (1,6–3,2) | 3,9 | 7,5 | 10,7 | 1,29 | 1,7 | 0,04 | 775 mii |
| 500 | 6,5 (3,7–11,9) | 10,9 | 16,0 | 29,4 | 2,54 | 3,9 | 0,07 | 785 mii |
| 1000 | 15,7 (9,6–26,4) | 29,2 | 32,4 | 114,0 | 6,48 | 9,1 | 0,17 | 617 mii |
| 2000 | 50,0 (47,6–72,3) | 145,8 | 197,8 | 854,8 | 18,72 | 32,3 | 0,45 | 427 mii |
| 5000 | 144,9 (135,4–154,4) | 210,8 | 224,7 | 233,7 | 60,73 | 83,2 | 1,00 | 330 mii |

**Patru poziții per vehicul, fără id de cursă (inferență)**

| Vehicule | Medie ciclu | p95 | p99 | Maxim | Potrivire | Headway-uri | Detector | Poziții potrivite/s |
|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| 100 | 2,3 (1,3–2,5) | 3,0 | 3,3 | 5,2 | 1,68 | 0,6 | 0,01 | 237 mii |
| 250 | 6,5 (3,6–10,0) | 8,0 | 9,0 | 25,1 | 4,63 | 1,9 | 0,04 | 216 mii |
| 500 | 17,1 (8,4–22,5) | 26,4 | 35,1 | 42,1 | 11,76 | 5,2 | 0,10 | 170 mii |
| 1000 | 34,2 (19,8–64,9) | 44,5 | 63,3 | 182,5 | 24,68 | 9,3 | 0,23 | 162 mii |
| 2000 | 106,8 (103,5–124,1) | 179,5 | 211,5 | 434,7 | 71,00 | 35,6 | 0,47 | 113 mii |
| 5000 | 298,1 (293,8–302,5) | 395,5 | 445,6 | 579,8 | 203,66 | 93,3 | 1,21 | 98 mii |

### Seria B: inele pline, limită superioară (mașină liniștită)

**O poziție per vehicul, cu id de cursă declarat**

| Vehicule | Medie ciclu | p95 | p99 | Maxim | Potrivire | Headway-uri | Detector | Poziții potrivite/s |
|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| 100 | 3,0 (2,5–3,1) | 5,2 | 5,6 | 5,9 | 0,19 | 2,8 | 0,00 | 522 mii |
| 250 | 8,0 (7,9–8,1) | 10,2 | 10,5 | 22,8 | 0,42 | 7,5 | 0,01 | 593 mii |
| 500 | 17,1 (15,9–17,8) | 21,2 | 24,2 | 31,7 | 1,35 | 15,8 | 0,04 | 371 mii |
| 1000 | 33,2 (31,0–34,4) | 41,0 | 43,3 | 51,2 | 2,53 | 30,7 | 0,08 | 395 mii |
| 2000 | 68,5 (66,1–71,6) | 89,4 | 98,0 | 170,6 | 7,28 | 61,0 | 0,17 | 274 mii |

**O poziție per vehicul, fără id de cursă (inferență)**

| Vehicule | Medie ciclu | p95 | p99 | Maxim | Potrivire | Headway-uri | Detector | Poziții potrivite/s |
|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| 100 | 3,1 (2,7–3,2) | 5,3 | 5,4 | 5,9 | 0,33 | 2,8 | 0,01 | 306 mii |
| 250 | 8,5 (8,4–8,6) | 11,0 | 11,7 | 16,0 | 0,86 | 7,6 | 0,02 | 290 mii |
| 500 | 18,9 (18,6–19,2) | 22,7 | 24,6 | 116,0 | 2,48 | 16,3 | 0,06 | 202 mii |
| 1000 | 35,3 (30,9–35,9) | 41,0 | 43,3 | 51,7 | 4,39 | 30,8 | 0,08 | 228 mii |
| 2000 | 76,6 (74,1–78,9) | 95,8 | 100,5 | 225,6 | 11,62 | 64,3 | 0,17 | 172 mii |

**Patru poziții per vehicul, cu id de cursă declarat**

| Vehicule | Medie ciclu | p95 | p99 | Maxim | Potrivire | Headway-uri | Detector | Poziții potrivite/s |
|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| 100 | 3,1 (2,7–3,2) | 5,3 | 5,4 | 5,7 | 0,38 | 2,7 | 0,00 | 1041 mii |
| 250 | 8,6 (8,4–8,9) | 11,8 | 12,2 | 12,9 | 0,85 | 7,8 | 0,01 | 1173 mii |
| 500 | 18,8 (16,5–20,9) | 21,4 | 23,0 | 33,6 | 2,36 | 16,5 | 0,04 | 848 mii |
| 1000 | 34,9 (32,9–44,9) | 41,0 | 50,5 | 525,3 | 4,44 | 30,6 | 0,10 | 902 mii |
| 2000 | 76,6 (74,3–79,6) | 94,6 | 100,6 | 845,3 | 12,09 | 63,4 | 0,16 | 667 mii |

**Patru poziții per vehicul, fără id de cursă (inferență)**

| Vehicule | Medie ciclu | p95 | p99 | Maxim | Potrivire | Headway-uri | Detector | Poziții potrivite/s |
|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| 100 | 3,7 (3,4–3,8) | 5,9 | 5,9 | 6,5 | 0,94 | 2,8 | 0,00 | 424 mii |
| 250 | 9,9 (9,5–10,1) | 12,2 | 12,9 | 17,9 | 2,44 | 7,5 | 0,02 | 410 mii |
| 500 | 22,3 (20,1–22,8) | 24,7 | 27,9 | 50,5 | 5,67 | 16,6 | 0,04 | 353 mii |
| 1000 | 44,7 (42,8–51,8) | 55,2 | 61,2 | 309,2 | 12,10 | 32,5 | 0,10 | 331 mii |
| 2000 | 94,2 (89,1–97,6) | 110,0 | 115,3 | 196,7 | 28,62 | 65,4 | 0,17 | 280 mii |

Citire:

- În seria B costul crește aproape liniar cu flota (de 20 de ori mai multe vehicule, de 23–25 de ori mai mult timp). În
  seria A crește mai repede între 100 și 2 000 (de ~40 de ori); nu știm cât din asta e zgomotul mașinii.
- Fără id de cursă, potrivirea e de ~1,6–5 ori mai scumpă.
- **Împrăștierea seriei A e mare**: la 1 000 de vehicule, media aceleiași faze variază de peste 3 ori între rulări.
  Cifrele ei arată că există rezervă și pe o mașină ocupată, nu o valoare precisă. Diferențe mici între rânduri nu
  înseamnă nimic.
- Memoria alocată per ciclu la 2 000 de vehicule a scăzut de la ~260 MB (B) la ~40 MB (A). În seria B, colectările de
  memorie contribuie probabil la vârfuri (maximul de 845 ms); nu am separat efectul lor.

### Densitatea pe linie (seria B, 1 000 de vehicule, 1 poziție per ciclu)

| Autobuze/linie | Potrivire, id declarat | Potrivire, prin inferență | p99 inferență |
|---:|---:|---:|---:|
| 10 | 2,70 (2,45–4,94) | 4,48 (4,29–6,39) | 10,5 |
| 25 | 2,59 (2,34–3,29) | 7,32 (7,03–9,88) | 13,9 |
| 50 | 2,47 (2,26–3,18) | 10,88 (10,57–11,94) | 17,5 |
| 100 | 2,41 (2,31–2,60) | 18,16 (17,71–19,50) | 24,8 |

Cu id declarat, densitatea nu contează. Prin inferență, fiecare autobuz e comparat cu toate cursele active ale liniei,
deci aceeași flotă pe linii de 10 ori mai dese costă de ~4 ori mai mult.

### Memorie

Starea twin-ului reținută per vehicul (matcher, traiectorie, `NetworkState`), după o colectare completă: **~12,3 KB** cu
codul actual, **~55,5 KB** cu inele pline; aceeași valoare (±1%) pentru toate mărimile de flotă. Adică ~61 MB la 5 000 de vehicule.
Nu include rețeaua, coada sau `LiveVehicleState`.

## 5. Validare și serializare

`PositionValidator`, un fir, inclusiv parsarea JSON (200 de loturi × 5 000 de mesaje, după un milion de mesaje de
încălzire; 100 000 la JSON malformat):

| Rezultat | Mesaj | µs/mesaj, mașină liniștită (4 rulări) | µs/mesaj, codul actual, mașină ocupată (3 rulări) |
|---|---:|---:|---:|
| valid | 338 B | 0,66 (0,59–0,89) | 1,83 (1,36–2,51) |
| `out_of_service_area` | 336 B | 0,64 (0,58–0,85) | 1,86 (1,31–1,97) |
| `invalid_trip_id` (ultima verificare) | 386 B | 0,65 (0,59–0,87) | 1,45 (1,41–2,06) |
| `malformed_json` | 43 B | 4,71 (4,38–5,62) | 11,23 (9,31–13,93) |
| `unexpected_topic` (fără parsare) | 338 B | 0,03 (0,03–0,03) | 0,05 (0,05–0,05) |

Un mesaj valid costă sub o microsecundă pe mașina liniștită, adică ~1,5 milioane/s pe un nucleu. JSON-ul malformat e de
~7 ori mai scump, pentru că trece printr-o excepție. Validatorul nu e un blocaj; restul ingestiei (MQTT, Kafka) nu e măsurat.

Construire + codare, doar procesor (seria B, mașină liniștită, 4 × 500 de iterații), la 2 000 de vehicule:

| Conținut | Mărime | Medie (ms) | p99 (ms) | Maxim (ms) |
|---|---:|---:|---:|---:|
| GTFS-RT `vehicle-positions` | 212 kB | 0,66 (0,65–0,76) | 2,90 | 15,0 |
| GTFS-RT `trip-updates` | 211 kB | 0,78 (0,77–0,89) | 2,36 | 15,8 |
| Starea twin ca JSON, pe linii (mesajul SignalR `twin`) | 586 kB | 0,97 (0,97–1,07) | 1,27 | 1,4 |

## 6. Toleranța la defecte

Teste mereu active, care asertează comportament, nu timp:

| Defect | Rezultat | Test |
|---|---|---|
| 25 000 de poziții într-o coadă de 20 000, fără cititor | producătorul nu e blocat și nu e refuzat; rămân exact cele mai noi 20 000, în ordine | `TwinQueueResilienceTests` |
| Coordonate imposibile, NaN sau infinite, viteză absurdă, timestamp 0 sau în afara calendarului | bucla continuă; următoarea poziție validă a fiecărui vehicul e potrivită corect | `TwinLoopResilienceTests` |
| Timestamp-uri repetate sau înapoi în timp | cursa se păstrează, traiectoria rămâne ordonată; în lanțul real, `LiveVehicleState.Upsert` oprește pozițiile mai vechi | `TwinLoopResilienceTests`, `VehicleReturnTests` |
| Vehicul care dispare și revine | e uitat, cursa lui se eliberează, la revenire e potrivit din nou (la nivel de componente, fără a aștepta curățarea de 30 s din buclă) | `VehicleReturnTests` |
| Salvarea episoadelor de bunching eșuează | episodul ajunge totuși la clienți, bucla continuă | `TwinLoopResilienceTests` |
| Niciun client SignalR conectat | trimiterea nu are efect și nu produce erori | `TwinLoopResilienceTests` |
| Mesaje trunchiate, tipuri greșite, `1e999`, limite exacte | motivul exact din listă | `PositionValidatorEdgeCaseTests` |

### Bug-uri găsite de aceste teste, reparate în PR #33

1. **Traiectoriile nu se înregistrau deloc.** Ultimul eșantion pornea de la `long.MinValue`, iar scăderea depășea
   domeniul, deci condiția de eșantionare era mereu falsă. Headway-ul în timp era mereu necunoscut, iar bunching-ul se
   detecta doar după distanță.
2. **Traiectoria nu se golea la schimbarea cursei** (ascuns de primul): timpul de trecere se lua de la cursa anterioară,
   1 141 s în loc de 60 s în test.
3. **O poziție NaN sau infinită era potrivită la distanța 0** cu abatere 0, iar următoarea poziție validă ieșea la 2 000 m
   în loc de 5 040 m.
4. **O poziție NaN în `NetworkState` făcea ca `GET /api/twin/vehicles` să răspundă 500** pentru toate vehiculele.
5. **Validatorul arunca o excepție** la un timestamp în afara calendarului (de exemplu în milisecunde), deci mesajul nu
   era nici respins, nici trimis în DLQ.

Cazurile 3 și 4 nu se puteau produce prin ingestie, care respinge coordonatele nefinite. Testele au fost
scrise pe codul cu bug-uri, unde picau, și trec pe codul din PR #33.

## 7. Limitări și ce nu e măsurat

- **Latența cap-coadă** (MQTT → marker), **brokerii reali**, **fan-out-ul SignalR** și **scrierea în PostgreSQL**. Salvarea unui
  episod e așteptată în buclă, deci o bază *lentă* prelungește ciclul; am testat doar o bază care *eșuează*.
- **Mașina de producție** și GC-ul *server*. Cifrele de pe un Apple M5 nu se transferă pe planul gratuit Render.
- **Rețeaua reală**: geometrie, suprapuneri între linii, variante de traseu. Rețeaua sintetică are un singur pattern pe sens.
- Codul privat din `TwinService` (eșantionare, curățare) e **copiat** în benchmark, fără metrici și fără buclă.
- `matched_pct` din CSV (≥ 99,9%) e procentul de poziții potrivite cu *o* cursă, nu cu cea corectă; acuratețea e în ADR-007.
- Seria A e zgomotoasă; pentru o comparație fină trebuie reluată pe o mașină liberă.

## 8. Cum se reia

```bash
export DOTNET_ROLL_FORWARD=Major RUN_PERF=1 PERF_OUT=/tmp/perf
dotnet build TursibBackend.Tests -c Release && dotnet build TursibIngestion.Tests -c Release

# Seria A (de 3 ori, cu PERF_RUN=1, 2, 3)
PERF_RUN=1 dotnet test TursibIngestion.Tests -c Release --no-build --filter "FullyQualifiedName~ValidatorBenchmark"
PERF_RUN=1 PERF_CYCLES=200 dotnet test TursibBackend.Tests -c Release --no-build --filter "FullyQualifiedName~TwinLoadBenchmark.CycleTime_ByFleetSize"
PERF_RUN=1 PERF_CYCLES=100 PERF_N=5000 dotnet test TursibBackend.Tests -c Release --no-build --filter "FullyQualifiedName~TwinLoadBenchmark.CycleTime_ByFleetSize"

# Seria B (500 de cicluri, toate cele trei benchmark-uri ale twin-ului)
PERF_KEEP_HISTORY=1 dotnet test TursibBackend.Tests -c Release --no-build --filter "FullyQualifiedName~TwinLoadBenchmark"
```

Fără `RUN_PERF=1`, benchmark-urile sunt sărite. CSV-urile se scriu prin adăugare, deci `PERF_OUT` trebuie să fie gol la început.
