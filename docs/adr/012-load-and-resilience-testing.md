# ADR-012: Teste de încărcare și de toleranță la defecte

- **Stare:** Acceptat
- **Data:** 2026-12-22

## Context
Documentele de arhitectură dau ținte de debit și de latență (REQ-N-01, REQ-N-07, QS-01, QS-06), dar
până acum niciuna nu era măsurată: dimensionarea venea din calcule cu parametrii simulatorului. La fel,
contrapresiunea (REQ-N-06) și comportamentul la date proaste erau implementate, dar netestate.

Vrem numere reale, cu metoda la vedere, și teste care arată ce se întâmplă când ceva merge prost.
Constrângeri:
- rularea implicită a testelor și CI-ul trebuie să rămână rapide și să nu pice pe o mașină lentă, deci
  un prag de timp nu are ce căuta într-un test obișnuit;
- codul de producție nu se schimbă pentru a fi măsurat;
- lanțul complet (Mosquitto, Redpanda, SignalR, PostgreSQL) cere o altă instalație de măsură decât
  calculul din proces, iar amestecul lor ar ascunde de unde vine timpul.

## Decizie
- **Două feluri de teste, separate.**
  - *Benchmark-uri* (`TwinLoadBenchmark`, `ValidatorBenchmark`, în `*/Perf/`): sărite implicit, pornite
    cu `RUN_PERF=1`. Scriu CSV, nu au praguri și nu pot pica din cauza vitezei.
  - *Teste de defecte* (`TwinResilienceTests`, `MatcherRobustnessTests`, `PositionValidatorEdgeCaseTests`):
    rulează mereu, inclusiv în CI, și asertează comportament, nu timp.
- **Benchmark-ul stă în proiectele de test, nu în `BusSimulator`.** Codul de măsurat e în backend
  (`HeadwayEvaluator`, `NetworkState`, constructorii GTFS-RT) și în ingestie (`PositionValidator`). Proiectele
  de test le referă deja; o comandă `bench` în simulator ar fi legat imaginea lui Docker de ASP.NET, EF și Kafka.
- **Ce se măsoară:** calculul unui ciclu al twin-ului, cu aceleași tipuri ca în producție: `TripMatcher.Update` +
  eșantionarea traiectoriei + `NetworkState.Update`, apoi `HeadwayEvaluator.Compute` (care apelează
  `HeadwayCalculator.Compute`), apoi `BunchingDetector.Evaluate`. Separat: validatorul și serializarea.
  Partea privată din `TwinService` (`Process`, `SampleTrajectory`, `PruneStale`) e oglindită în benchmark.
- **Încărcarea** vine din `SimulationEngine` pe o rețea sintetică cu mai multe linii, cu zgomot GPS; pasul
  simulatorului e în afara cronometrului. Flota crește prin adăugarea de linii; densitatea pe linie e o serie
  separată, fiindcă ea, nu mărimea flotei, crește costul potrivirii prin inferență.
- **Două ore simulate înainte de măsurare**, ca traiectoriile să aibă lungimea dintr-un twin pornit de mult. Cu
  `PERF_KEEP_HISTORY=1` inelele nu se golesc la schimbarea cursei: o limită superioară a costului.
- **Se raportează** media, p95, p99 (rangul cel mai apropiat, fără netezire) și maximul, din mai multe
  procese separate, pornite pe rând, cu împrăștierea dintre ele și cu încărcarea mașinii. CSV-urile brute sunt în depozit.
- **Defectele se injectează în bucla reală**, printr-o gazdă de test cu ticuri de 1 s: poziții imposibile prin
  `TwinQueue`, un interceptor EF care face să eșueze doar scrierea episoadelor, un jurnal care prinde avertismentele.
- **Un bug găsit devine întâi un test sărit** cu motivul `BUG: …`; corectura vine separat, iar testul se activează odată
  cu ea. Așa s-a întâmplat cu cele cinci bug-uri de mai jos (PR #33); acum niciun test de defecte nu e sărit.

## Ce rămâne nemăsurat
- **Latența cap-coadă** (publicare MQTT → marker pe hartă, REQ-N-01): niciun broker real nu a rulat aici.
- **Fan-out-ul SignalR**: am măsurat doar codarea JSON a stării twin, nu trimiterea către N clienți.
- **Scrierea în PostgreSQL** (istoric și episoade) și efectul unei baze lente asupra buclei: `BunchingRecorder` e
  așteptat în buclă, deci o bază lentă (nu doar una căzută) prelungește ciclul.
- **Debitul consumatorului Kafka** și al clientului MQTT.
- **Mașina de producție**: cifrele sunt de pe un laptop; planul gratuit Render are mult mai puțin procesor.
- **Rețeaua reală**: feed-ul GTFS nu e în depozit, deci nici costul pe el, nici concurența maximă din orar nu sunt calculate.

## Consecințe
- (+) QS-06 și REQ-N-07 au acum o măsurătoare pentru partea de calcul, iar REQ-N-06 are test pentru coada twin-ului.
- (+) Benchmark-ul se reia cu o comandă, deci o optimizare sau o regresie se poate arăta cu cifre.
- (+) Testele de defecte au găsit cinci bug-uri, reparate în PR #33; cel mai grav oprea complet înregistrarea
  traiectoriilor, deci headway-ul în timp lipsea (vezi `docs/experiments/stage5-load-and-resilience.md`).
- (+) În calculul din proces încap cel puțin 5 000 de vehicule într-un ciclu de 2 s pe mașina de test (cel mai lent
  ciclu la 5 000: 580 ms). La ritmul simulatorului, tot pe acolo e și plafonul cozii `TwinQueue` (20 000 de poziții).
- (−) Oglinda din benchmark trebuie ținută în pas cu `TwinService`; o schimbare acolo nu o modifică singură.
- (−) Fără prag automat, o regresie de performanță se vede doar când cineva reia benchmark-ul.
- (−) Testele buclei pornesc câte o gazdă și așteaptă ticuri de 1 s, deci adaugă câteva secunde la suita backend.
- (−) Seria pe codul actual a fost măsurată pe o mașină ocupată, deci e zgomotoasă; de reluat pe una liberă.
