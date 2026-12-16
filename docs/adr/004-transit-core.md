# ADR-004: Nucleu de transport (`Tursib.Transit`) ca bibliotecă pură, comună

- **Stare:** Acceptat
- **Data:** 2026-12-16

## Context
Etapa 3 construiește digital twin-ul: un motor care simulează cursele după orar, un trip
matcher care leagă pozițiile live de cursele planificate, apoi headway-uri, detecția bus
bunching și experimente de holding. Toate au nevoie de același model al rețelei pentru o zi
de serviciu: stații, geometria traseelor (shapes), succesiunea stațiilor și orele fiecărei
curse, plus o coordonată 1-D „metri de-a lungul traseului”, în care se calculează distanța
dintre autobuze și întârzierea față de orar.

Până acum logica GTFS stătea în `RouteCalculatorService` (backend, EF Core) și în simulator
(propria citire a datelor). Feed-ul Tursib:
- **nu are `shape_dist_traveled`** nici în `shapes.txt`, nici în `stop_times.txt`;
- are trasee circulare (prima stație = ultima) și shapes la care stația de capăt stă chiar
  pe segmentul de închidere;
- are ore peste 24:00:00 (curse după miezul nopții, până la ~24:21);
- `direction_id` poate lipsi (îl tratăm ca 0).

## Decizie
- O bibliotecă nouă, **`Tursib.Transit`** (net9.0, fără EF, fără IO, fără dependențe
  externe), cu testele ei (`Tursib.Transit.Tests`):
  - `ShapeGeometry`: polilinie cu distanțe cumulate (haversine), proiecția unui punct
    (`Project`) restrânsă la o fereastră `[fromM, toM]` de-a lungul traseului, toate minimele
    locale (`LocalMinima`), `PointAt`, `BearingAt`. Calculul pe segment se face într-o
    proiecție echirectangulară locală, în metri (eroare sub 1 m la lungimi de segment).
  - `TransitNetworkBuilder`: din rânduri GTFS brute (`GtfsSnapshot`) și serviciile active
    într-o zi construiește `TransitNetwork` (stații, shapes, `TripPattern`, `ScheduledTrip`).
  - `GtfsTime` (ore GTFS, inclusiv peste 24:00) și `ServiceClock` (Europe/Bucharest, cu
    decalaj opțional pentru simulare/replay).
  - `TransitNetworkDto`: formă JSON compactă cu `ToDto()` / `FromDto()`.
- Backend-ul doar **încarcă** datele: `TransitNetworkLoader` (LINQ, merge și cu InMemory)
  construiește rețeaua, `TransitNetworkProvider` o păstrează pentru ultimele 2 date (1 h,
  golită la `ReferenceDataCache.Invalidate()`), iar `GET /api/twin/network?date=yyyy-MM-dd`
  o expune. Simulatorul (etapa următoare) va reconstrui aceeași rețea din acest JSON, fără
  acces la baza de date. Calendarul activ e în `ServiceCalendarQuery`, folosit și de planner.
- **Distanțele se calculează din shapes.** Fiecare `TripPattern` (traseu + direcție + shape
  + succesiunea stațiilor) își proiectează stațiile o singură dată; cursele cu același
  pattern îl împart. Id-ul pattern-ului e un hash al shape-ului și al stațiilor, deci e
  același în fiecare zi în care pattern-ul circulă.
- **Fereastră înainte (forward window):** o stație nu poate fi plasată înaintea stației
  precedente, deci distanțele sunt nedescrescătoare, iar pe trasee dus-întors sau circulare o
  stație de pe întoarcere nu se lipește de segmentul de dus de pe partea cealaltă a străzii.
  Regula se aplică pe tot pattern-ul deodată: fiecare trecere a shape-ului pe lângă o stație
  (minim local al distanței) e un candidat, iar o programare dinamică alege câte un candidat
  per stație, cu distanțe nedescrescătoare și suma minimă a abaterilor. Varianta lacomă
  (fiecare stație proiectată după precedenta) rămâne doar ca rezervă: pe datele reale a
  plasat greșit două pattern-uri (liniile 18 și 118), pentru că o stație ambiguă a împins
  toate stațiile următoare spre capătul shape-ului.
- **Shapes sintetizate:** o cursă fără `shape_id`, sau cu un shape lipsă / cu mai puțin de
  2 puncte, primește o polilinie prin coordonatele stațiilor (`stops:{patternId}`), cu
  avertisment. Avertismente și pentru stații la peste 100 m de shape, ore descrescătoare
  (corectate) și curse cu mai puțin de 2 opriri valide (ignorate).

## Consecințe
- (+) Un singur model al rețelei pentru backend, simulator, matcher și analiză; testabil
  fără bază de date (51 de teste unitare rulează în sub o secundă).
- (+) Coordonata „metri de-a lungul shape-ului” e aceeași peste tot, deci headway-ul în
  spațiu și întârzierea față de orar (`ScheduledSecAt`) se pot compara între componente.
- (+) Rețeaua unei zile se construiește în ~0,3 s pe feed-ul complet (2 451 curse, 175
  pattern-uri în zi lucrătoare), fără avertismente pe datele actuale.
- (−) JSON-ul rețelei are ~3,4 MB necomprimat (coordonatele shapes); răspunsul e comprimat
  (Brotli/Gzip). Dacă devine o problemă, coordonatele se pot rotunji la 6 zecimale.
- (−) Shapes sintetizate din stații sunt linii drepte între stații; distanțele pe ele sunt
  mai scurte decât pe stradă. Apar doar unde feed-ul nu are geometrie.
- (−) Proiecția e liniară în numărul de segmente; pentru trip matcher la frecvență mare
  poate fi nevoie de un index spațial (de ex. grilă pe segmente).
