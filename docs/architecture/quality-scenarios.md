# Scenarii de calitate

Scenarii de atribute de calitate în forma standard (Bass, Clements, Kazman): **sursă**, **stimul**,
**artefact**, **mediu**, **răspuns**, **măsură a răspunsului**. Fiecare scenariu indică ce îl susține
(ADR, componentă, test) și, onest, **cât de verificat este**:

| Etichetă | Sens |
|---|---|
| **MĂSURAT** | Există o măsurătoare reală (rulare sau test care asertează o valoare), cu sursa citată. |
| **TESTAT UNITAR** | Comportamentul e verificat de teste automate, dar valoarea numerică a măsurii nu a fost măsurată pe sistemul rulând. |
| **ȚINTĂ, NEMĂSURATĂ ÎNCĂ** | Există o valoare dorită; nimic nu a măsurat-o. |

Cerințele (`REQ-…`) sunt în [../requirements.md](../requirements.md); matricea completă este în
[../traceability.md](../traceability.md). Starea e cea din `main` la 2026-12-22, plus QS-16 (2026-12-30).

Rezumat:

| ID | Atribut | Cerință | Verificare |
|---|---|---|---|
| QS-01 | Latență | REQ-N-01 | MĂSURAT manual, până la clientul SignalR (rezoluție 1 s) |
| QS-02 | Disponibilitate (Firebase) | REQ-N-02, N-16 | TESTAT UNITAR |
| QS-03 | Disponibilitate (SignalR) | REQ-N-03 | TESTAT UNITAR |
| QS-04 | Integritate (validator + DLQ) | REQ-N-04 | TESTAT UNITAR (validator, contoare); calea Kafka doar manual |
| QS-05 | Ordine | REQ-N-05 | TESTAT UNITAR (Upsert); cheia Kafka netestată |
| QS-06 | Scalabilitate și contrapresiune | REQ-N-06, N-07, N-15 | MĂSURAT (calculul twin-ului); istoricul NEMĂSURAT |
| QS-07 | Securitate: forță brută | REQ-N-09, N-08 | TESTAT UNITAR |
| QS-08 | Securitate: origine străină | REQ-N-10 | TESTAT UNITAR |
| QS-09 | Securitate: acces neautorizat | REQ-N-08 | TESTAT UNITAR |
| QS-10 | Modificabilitate | REQ-N-14 | TESTAT UNITAR (parțial structural) |
| QS-11 | Testabilitate: simulare reproductibilă | REQ-N-13 | TESTAT UNITAR |
| QS-12 | Acuratețea potrivirii | REQ-N-20 | MĂSURAT (rețea sintetică) |
| QS-13 | Izolarea producției | REQ-N-16 | TESTAT UNITAR |
| QS-14 | Performanță: construirea rețelei | REQ-N-19 | MĂSURAT ad-hoc (fără test) |
| QS-15 | Testabilitate: experimente pereche | REQ-N-13 | TESTAT UNITAR; rezultate în `docs/experiments` |
| QS-16 | Reziliență: broker oprit 30 s | REQ-N-22 | MĂSURAT manual, o rulare |

---

## QS-01 — Latență de la poziție la hartă

| Element | Valoare |
|---|---|
| Sursă | Dispozitiv de bord (simulat) |
| Stimul | Publică o poziție pe MQTT |
| Artefact | Lanțul simulator → Mosquitto → ingestie → Kafka → `VehiclePositionConsumer` → `LiveVehicleState` → `LiveBroadcastService` → SignalR → store `liveBuses` |
| Mediu | Funcționare normală, local, flotă simulată |
| Răspuns | Markerul vehiculului se mută pe hartă |
| Măsură | **< 1,5 s** de la publicare până la mutare (țintă). Buget teoretic: lot de 500 ms (`Kafka:BroadcastIntervalMs`) + rețea; simulatorul publică la ~0,5 s. |

- **Susținere:** ADR-001 (decuplare), ADR-002 (lot de 500 ms); `LiveBroadcastService`; markerii animați din frontend.
- **Verificare:** **MĂSURAT**, manual, pe brokeri reali cu 87 de vehicule
  ([stage5-live-run.md](../experiments/stage5-live-run.md)): de la `timestamp`-ul poziției la primirea în clientul SignalR,
  p50 0,63 s și maxim 1,13 s (n = 4 002), sub țintă. Limite: `timestamp` are rezoluție de 1 s, deci cifrele sunt o
  limită superioară; mutarea markerului (animația din browser) nu e inclusă; nu există test automat.
- **Notă:** `TwinService` adaugă un buffer de `Twin:EvaluateEverySec` (2 s implicit) doar pentru starea twin;
  harta nu depinde de el.

## QS-02 — Disponibilitate: căderea backend-ului sau a Kafka (Firebase ca rezervă)

| Element | Valoare |
|---|---|
| Sursă | Defecțiune de infrastructură (broker, backend, hub) sau mediul de producție fără Kafka |
| Stimul | Hub-ul SignalR nu răspunde (404/eșec de conectare) sau se închide |
| Artefact | Store-ul `stores/liveBuses.ts`; `utils/liveSource.ts`; hub-ul mapat doar cu Kafka |
| Mediu | Producție (Render + Vercel) sau local cu brokerii opriți |
| Răspuns | Harta rămâne pe Firebase; la primele date de pe hub trece pe SignalR; dacă hub-ul se închide, revine pe Firebase |
| Măsură | Fără ecran gol: Firebase pornește **imediat** la abonare, în paralel cu încercarea SignalR. Timp de revenire: determinat de evenimentele Firebase, nemăsurat. |

- **Susținere:** ADR-002; `VITE_LIVE_SOURCE=firebase` dezactivează încercarea SignalR.
- **Teste:** `liveBuses.test.ts` (frontend): „shows Firebase data immediately”, „stays on Firebase when the hub
  cannot connect (e.g. 404 on Render)”, „falls back to Firebase when the hub closes for good”, „uses Firebase
  while the hub is reconnecting and returns to SignalR on the new snapshot”; backend: `EventPipelineDisabledTests`
  (`WithoutKafka_HubIsNotMapped_AndFeedIsEmpty`, 404 la negociere).
- **Verificare:** **TESTAT UNITAR.** Comportamentul e testat cu SDK-urile simulate; nu s-a măsurat un timp real de
  comutare în browser. Căderea brokerilor e măsurată separat, în QS-16.

## QS-03 — Disponibilitate: reconectarea SignalR

| Element | Valoare |
|---|---|
| Sursă | Rețea mobilă instabilă / restart backend |
| Stimul | Conexiunea WebSocket se pierde |
| Artefact | `HubConnectionBuilder.withAutomaticReconnect([0, 2000, 5000, 10000, 30000])`, `scheduleSignalRRetry` |
| Mediu | Client deschis, backend cu pipeline pornit |
| Răspuns | Clientul se reconectează; la reconectare primește un nou `snapshot`; între timp Firebase acoperă; după o închidere definitivă, hub-ul e reîncercat cu backoff |
| Măsură | Reconectare la 0, 2, 5, 10, 30 s; reîncercare la 60 s, dublată până la 5 min (constante `SIGNALR_RETRY_INITIAL_MS`, `SIGNALR_RETRY_MAX_MS`). |

- **Susținere:** ADR-002; `VehiclesHub.OnConnectedAsync` trimite snapshot-ul.
- **Teste:** `liveBuses.test.ts`: „retries the hub with backoff after a failed start”, „caps the retry backoff at
  5 minutes”, „retries the hub after it closes”, „stops retrying after the last unsubscribe”;
  backend: `VehiclesHubTests.NewClient_ReceivesSnapshot_ThenBatchedUpdates`.
- **Verificare:** **TESTAT UNITAR** (calendarul de reconectare e configurație asertată, nu o măsurătoare).

## QS-04 — Integritate: validare la intrare și DLQ

| Element | Valoare |
|---|---|
| Sursă | Dispozitiv defect sau mesaj corupt |
| Stimul | Un mesaj MQTT cu JSON malformat, în afara zonei, viteză imposibilă, timestamp vechi/viitor, id nepotrivit cu topicul sau `TripId` prea lung |
| Artefact | `PositionValidator`, `IngestionWorker`, topicul `vehicle-positions-dlq`, contoarele `/health` |
| Mediu | Pipeline local pornit |
| Răspuns | Mesajul nu ajunge pe `vehicle-positions`; e scris în DLQ cu header-ele `reason` și `mqtt-topic`; contorul de respingeri pe motiv crește |
| Măsură | **0** mesaje invalide pe topicul principal (prin construcție); fiecare respingere are un motiv dintr-o listă fixă (`unexpected_topic`, `malformed_json`, `unsupported_schema_version`, `vehicle_id_mismatch`, `missing_route`, `out_of_service_area`, `invalid_speed`, `invalid_heading`, `stale_timestamp`, `future_timestamp`, `invalid_occupancy`, `invalid_trip_id`). |

- **Susținere:** ADR-001; ADR-006 (de ce simularea accelerată nu trece prin Kafka).
- **Teste:** `PositionValidatorTests` (toate regulile, inclusiv `RejectsStaleAndFutureTimestamps`,
  `ToleratesSmallClockSkew`, `RejectsAnOverlongTripId`), `ContractRoundTripTests`, `TopicsTests`.
- **Verificare:** **TESTAT UNITAR** pentru validator (funcție pură, inclusiv `PositionValidatorEdgeCaseTests`) și pentru
  contoarele pe motiv (`IngestionMetricsTests`). Scrierea efectivă în DLQ nu are test automat; calea cu Mosquitto și
  Redpanda a fost verificată manual, inclusiv respingerile `future_timestamp` când ceasul mașinii virtuale rămăsese în urmă.

## QS-05 — Ordine: poziții per vehicul

| Element | Valoare |
|---|---|
| Sursă | Redelivery Kafka, mesaje întârziate |
| Stimul | Sosesc două poziții ale aceluiași vehicul în ordine inversă |
| Artefact | Cheia Kafka = `vehicleId` (ingestie), `LiveVehicleState.Upsert`, `TwinQueue` |
| Mediu | Pipeline pornit |
| Răspuns | Ordinea per vehicul e păstrată în partiție; o poziție cu timestamp mai mic decât cea stocată este ignorată și nu ajunge nici la matcher |
| Măsură | Starea păstrează mereu timestamp-ul maxim per vehicul; o poziție mai veche nu produce actualizare (`Upsert` întoarce `false`). Cu timestamp egal se acceptă (`>=`). |

- **Susținere:** ADR-001 (cheie = vehicul), stage2-event-pipeline.md.
- **Teste:** `LiveVehicleStateTests.Upsert_KeepsTheNewestPositionPerVehicle`, `DrainChanged_ReturnsEachChangedVehicleOnce`.
- **Verificare:** **TESTAT UNITAR** (partea de aplicație). Garanția de ordine din broker (aceeași cheie ⇒ aceeași
  partiție) este o proprietate Kafka, **netestată** în proiect.

## QS-06 — Scalabilitate și contrapresiune

| Element | Valoare |
|---|---|
| Sursă | Flotă simulată mare; bază de date lentă |
| Stimul | ~171 autobuze × ~2 poziții/s (~340 poziții/s) ; scriere lentă în PostgreSQL sau twin lent |
| Artefact | Partiții Kafka (6), `HistorySampler`, `HistoryQueue`/`TwinQueue` (20 000, `DropOldest`), lotul SignalR de 500 ms |
| Mediu | Local, o singură instanță de backend |
| Răspuns | Istoricul scrie ≤ 1 rând/vehicul/5 s; cozile mărginite elimină cele mai vechi elemente în loc să crească memoria; harta primește ≤ ~2 mesaje/s per client |
| Măsură | ~35 rânduri/s în istoric (în loc de ~340); ~3 milioane rânduri/zi; retenție 3 zile; coadă ≤ 20 000 elemente. **Valorile sunt calculate din parametri (ADR-003), nu măsurate.** |

- **Susținere:** ADR-003, ADR-002, ADR-008 (limita: o singură instanță, fără backplane SignalR).
- **Teste:** `HistorySamplerTests.RecordsAtMostOncePerIntervalPerVehicle`; `TwinResilienceTests.OverCapacity_DropsTheOldest_AndNeverBlocksOrRefusesTheProducer`,
  `WhenEpisodesCannotBeSaved_TheyAreStillPushed_AndTheLoopGoesOn`.
- **Verificare:** **MĂSURAT** pentru calculul twin-ului, în proces ([ADR-012](../adr/012-load-and-resilience-testing.md),
  [stage5-load-and-resilience.md](../experiments/stage5-load-and-resilience.md)): la 5 000 de vehicule un ciclu durează în
  medie 298 ms, p99 446 ms, maxim 580 ms, din 2 s disponibile. Prima limită e coada de 20 000 de poziții, atinsă pe la
  5 000 de vehicule (dedus din parametri). Pe brokeri reali s-au rulat doar 87 de vehicule, fără pierderi.
  **NEMĂSURATE:** scrierea istoricului, fan-out-ul SignalR către mulți clienți, o bază de date lentă. Scalarea orizontală a
  backend-ului nu este suportată (asumat).

## QS-07 — Securitate: forța brută pe autentificare

| Element | Valoare |
|---|---|
| Sursă | Atacator extern |
| Stimul | Cereri repetate la login/register/google de la același IP |
| Artefact | Politica `auth` (10/min) pe `AuthController`, limita globală (300/min), `UseForwardedHeaders` |
| Mediu | Producție în spatele proxy-ului Render |
| Răspuns | După limită, 429; punctele publice nu sunt afectate de politica `auth`; IP-ul real din `X-Forwarded-For` |
| Măsură | 10 cereri/minut/IP pe autentificare; 300/minut/IP pe API (fără `/hubs`) |

- **Teste:** `RateLimitTests.Login_Returns429_AfterAuthLimit_PerClientIp`, `PublicEndpoints_AreNotLimitedByTheAuthPolicy`.
- **Verificare:** **TESTAT UNITAR** (cu limită strictă în fabrica de test). Limita globală de 300/min se aplică și
  endpoint-urilor GTFS-RT și twin; un client GTFS-RT care sondează des ar trebui să respecte limita.
- **Limită cunoscută:** SignalR e exclus din limitare (`/hubs`).

## QS-08 — Securitate: origine străină (CORS)

| Element | Valoare |
|---|---|
| Sursă | Pagină web a unui terț |
| Stimul | Cerere preflight dintr-o origine necunoscută sau care imită una cunoscută (`https://localhost.evil.com`) |
| Artefact | Politica CORS „AllowVueApp”, listă de origini exacte |
| Mediu | Producție |
| Răspuns | Originea nu primește antete CORS |
| Măsură | 100% din originile din afara listei sunt respinse; potrivire exactă, fără wildcard/subșir |

- **Teste:** `CorsTests.Preflight_AllowsKnownOrigins`, `CorsTests.Preflight_RejectsUnknownOrigins`.
- **Verificare:** **TESTAT UNITAR.** Clientul SignalR se conectează fără credențiale, deci aceeași politică se aplică hub-ului (ADR-002).

## QS-09 — Securitate: acces neautorizat la operații privilegiate

| Element | Valoare |
|---|---|
| Sursă | Utilizator anonim sau cu rol `User` |
| Stimul | Apel la `/api/admin/*`, `/api/history/positions`, `POST /api/import-gtfs` |
| Artefact | JWT Bearer, `[Authorize(Roles = "Admin")]`, bootstrap de admin din mediu |
| Mediu | Producție și local |
| Răspuns | 401/403; înregistrarea publică nu produce niciodată `Admin` |
| Măsură | 0 endpoint-uri de administrare accesibile fără token de administrator; token valabil 7 zile |

- **Teste:** `HistoryEndpointTests.RequiresAuthentication`, `AuthControllerTests.Register_NeverGrantsAdminRole`,
  `JwtServiceTests` (`ValidateToken_ReturnsNullForTokenSignedWithDifferentKey`, expirare la ~7 zile),
  `AdminEditInvalidatesCacheTests.RouteColorChange_IsVisibleImmediately_OnCachedPublicEndpoint` (folosește token de admin).
- **Verificare:** **TESTAT UNITAR**; acoperire neuniformă: nu toate rutele `/api/admin/*` au teste de autorizare dedicate.
- **Limite cunoscute:** `FavoritesController` și `TicketsController` identifică utilizatorul din antetul
  `Authorization` prin cod propriu, nu prin `[Authorize]`; JWT-ul e păstrat în `localStorage` în frontend.

## QS-10 — Modificabilitate: logică de transport în bibliotecă pură

| Element | Valoare |
|---|---|
| Sursă | Dezvoltator |
| Stimul | Adaugă o politică de holding, o sursă nouă de poziții sau un alt consumator al rețelei |
| Artefact | `Tursib.Transit` (fără EF/IO), `Tursib.Contracts`, `IPositionPublisher`, `IHoldingPolicy`, ADR-uri |
| Mediu | Dezvoltare |
| Răspuns | Modificarea rămâne în bibliotecă sau într-un adaptor mic; backend-ul, simulatorul și matcher-ul folosesc același `TransitNetwork` |
| Măsură | Componentele puse în joc se limitează la: o implementare `IHoldingPolicy` (fără a atinge infrastructura) sau un publisher nou (`IPositionPublisher`). Măsură cantitativă (fișiere atinse) nedefinită. |

- **Susținere:** ADR-004, ADR-006 (`IHoldingPolicy` gol în baza actuală), ADR-005 (adaptor Thoreb → MQTT fără a schimba restul).
- **Teste:** `Tursib.Transit.Tests` rulează fără bază de date și fără broker; `SimulationEngineTests` rulează motorul cu politica implicită.
- **Verificare:** **TESTAT UNITAR** pentru independența bibliotecii (testele ei nu cer infrastructură); proprietatea
  de „modificare locală” e arhitecturală și argumentată prin ADR, nu măsurată. **(Pe branch)** ADR-010 este o confirmare
  practică: două politici (`ThresholdHoldingPolicy`, `DaganzoHoldingPolicy`) adăugate în `Tursib.Transit/Control/`
  fără modificări de infrastructură.

## QS-11 — Testabilitate: simulare reproductibilă

| Element | Valoare |
|---|---|
| Sursă | Cercetător / evaluator |
| Stimul | Rulează de două ori aceeași simulare cu aceeași sămânță |
| Artefact | `SimulationEngine`, `SimRandom` (cheie `(sămânță, cursă, stație, fel)`) |
| Mediu | În proces, fără broker |
| Răspuns | Evenimentele de stație sunt identice; o altă sămânță schimbă rularea |
| Măsură | Egalitate exactă a `StopEvent`-urilor pentru aceeași sămânță |

- **Susținere:** ADR-006.
- **Teste:** `SimulationEngineTests.SameSeed_ProducesIdenticalStopEvents`, `DifferentSeed_ChangesTheRun`,
  `Positions_LieOnTheShape_AndSpeedStaysBelowTheValidatorLimit`,
  `DelayInjection_WithNoControl_MakesTheFollowerBunchWithTheLeader`.
- **Verificare:** **TESTAT UNITAR.**

## QS-12 — Acuratețea potrivirii cursă–vehicul

| Element | Valoare |
|---|---|
| Sursă | Vehicul cu poziție zgomotoasă, fără `TripId` |
| Stimul | Observații GPS cu zgomot gaussian de ~10 m, câte una la 5 s |
| Artefact | `TripMatcher` (scor determinist + histereză) |
| Mediu | Zi simulată de 2,5 h, două rute, rețea sintetică |
| Răspuns | Matcher-ul infereză cursa și întârzierea |
| Măsură | Prag asertat: **≥ 95%** curse corecte și **MAE întârziere < 30 s**. Valori obținute (ADR-007): **100,00%** (7705/7705) și **2,97 s**. |

- **Teste:** `MatcherAccuracyTests.InfersTheRightTrip_AndTheDelay_FromNoisyPositions`; comportament:
  `TripMatcherTests` (`GpsJitter_DoesNotFlipTheMatchedTrip`, `TwoDirectionsOnTheSameStreet_AreToldApartByHeading`,
  `TwoVehicles_NeverHoldTheSameTrip`, `OffRoute_ReturnsNull_AndTheVehicleIsLostAfterTheMissBudget`, …).
- **Verificare:** **MĂSURAT**, dar doar pe **rețea sintetică** cu pattern-uri clare; ADR-007 avertizează că pe
  traseele reale suprapuse acuratețea va fi mai mică. Nemăsurat pe date reale.

## QS-13 — Izolarea producției

| Element | Valoare |
|---|---|
| Sursă | Deploy în producție (fără Kafka) |
| Stimul | Backend pornit fără `Kafka:BootstrapServers`; clienți apelează `/api/twin/*`, `/gtfs-rt/*`, `/hubs/vehicles` |
| Artefact | `AddEventPipeline` (returnează `false`), `NetworkState` mereu înregistrat |
| Mediu | Render |
| Răspuns | Niciun consumator/twin nu pornește; endpoint-urile twin și feed-urile GTFS-RT răspund gol; hub-ul răspunde 404 |
| Măsură | 0 erori 500 din calea twin; hub 404 (necesar pentru fallback-ul frontend-ului) |

- **Teste:** `EventPipelineDisabledTests.WithoutKafka_HubIsNotMapped_AndFeedIsEmpty`,
  `TwinDisabledTests.Vehicles_AreEmpty_WhenTwinIsOff`, `TwinDisabledTests.TripUpdatesFeed_IsEmpty_WhenTwinIsOff`.
- **Verificare:** **TESTAT UNITAR** (WebApplicationFactory cu InMemory).

## QS-14 — Performanță: construirea rețelei unei zile

| Element | Valoare |
|---|---|
| Sursă | Schimbarea zilei sau un import GTFS |
| Stimul | `TransitNetworkProvider.GetAsync` pentru o dată nouă |
| Artefact | `TransitNetworkLoader`, `TransitNetworkBuilder`, `StopDistanceSolver` |
| Mediu | Feed-ul complet Tursib, zi lucrătoare |
| Răspuns | Rețeaua e construită o singură dată (apeluri concurente partajează construirea), apoi servită din cache (2 date, TTL 1 h) |
| Măsură | **~0,3 s**, 2 451 curse, 175 pattern-uri, fără avertismente (ADR-004). Răspunsul JSON are ~3,4 MB necomprimat. |

- **Teste:** `TransitNetworkProviderTests.CachesPerDate_AndInvalidateDropsTheNetworks`, `KeepsOnlyTheLastTwoDates`;
  `TransitNetworkBuilderTests` (corectitudinea, nu durata).
- **Verificare:** **MĂSURAT ad-hoc** de autor (cifra e în ADR-004); **nu există test automat al duratei**, deci
  valoarea nu e protejată împotriva regresiilor.

## QS-15 — Testabilitate: experimente pereche cu numere aleatoare comune

| Element | Valoare |
|---|---|
| Sursă | Cercetător |
| Stimul | Compară „fără control” cu o politică de holding pe aceeași zi simulată, 30 de semințe |
| Artefact | `ExperimentRunner`, `MetricsCalculator`, `MeanCi`, `ThresholdHoldingPolicy`, `DaganzoHoldingPolicy`; `BusSimulator experiment` |
| Mediu | În proces |
| Răspuns | Raport cu medie ± IC 95% și diferențe pereche față de baza „fără control”, CSV pe sămânță |
| Măsură | Aceeași sămânță ⇒ aceleași trageri de timp de mers sub orice politică; 30 de replicări; IC 95% pe diferențe |

- **Susținere:** ADR-006 (cheia tragerilor), ADR-010.
- **Teste:** `HoldingEngineTests.TheSameSeed_GivesTheSameRandomDraws_RegardlessOfPolicy`,
  `ExperimentRunnerTests.Run_IsDeterministic`, `Run_PairsSeeds_SoTheSamePolicyTwiceHasZeroDifference`,
  `Holding_ReducesHeadwayVariationAndBunching_AtTheCostOfTripTime`.
- **Verificare:** **TESTAT UNITAR.** Rezultatele numerice sunt în [stage4-holding.md](../experiments/stage4-holding.md):
  pe linia sintetică de 12 stații, cerere ×1,5 și patru întârzieri de 240 s, `threshold` reduce CV-ul intervalelor
  cu 23% pentru +4% timp de cursă, iar `daganzo` cu 56% pentru +28%. Pe orarul real
  ([stage4-holding-real-lines.md](../experiments/stage4-holding-real-lines.md)) câștigul e mai mic și depinde de cererea
  presupusă. Sunt rezultate de **simulare pe model presupus**, nu măsurători pe flota reală.

## QS-16 — Reziliență: un broker cade și revine

| Element | Valoare |
|---|---|
| Sursă | Defecțiune de infrastructură |
| Stimul | Redpanda sau Mosquitto se oprește ~30 s, apoi repornește |
| Artefact | Producătorul din `IngestionWorker`, clienții MQTT din simulator și ingestie, `VehiclePositionConsumer` |
| Mediu | Local, 144 de vehicule simulate |
| Răspuns | API-ul răspunde în continuare; lanțul se reface singur, fără repornirea altui serviciu |
| Măsură | Poziții din nou sub 5 s vechime la cel mult 10 s după repornire; nicio pierdere când cade Kafka |

- **Susținere:** ADR-001 (decuplare prin broker), ADR-012.
- **Verificare:** **MĂSURAT** manual, o singură rulare ([stage5-broker-outage.md](../experiments/stage5-broker-outage.md)): revenire
  în 5,2 s (Kafka) și 5,3 s (MQTT); 0 poziții pierdute la căderea Kafka, ~7 600 aruncate intenționat la căderea MQTT.
