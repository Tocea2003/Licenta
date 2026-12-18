# Matrice de trasabilitate

Leagă fiecare cerință din [requirements.md](requirements.md) de decizia de arhitectură (ADR), de
componenta/fișierul care o implementează, de testele care o verifică și de starea ei reală. Scopul
este și să arate **onest** unde nu există test sau unde dovada e slabă.

Starea de bază: ramura `stage3d-twin-backend`. Cod existent doar pe branch-urile soră (etapele 4A și 4B,
PR în așteptare) este marcat **(pe branch)**; fișierele lor se citesc cu
`git show stage4a-headways-bunching:<cale>` / `git show stage4b-holding-experiments:<cale>`.

Legendă coloana „Teste”: `Clasă.Metodă` = test xUnit (`TursibBackend.Tests`, `Tursib.Transit.Tests`,
`TursibIngestion.Tests`); fișiere `*.test.ts` = Vitest (`TursibFrontend/Frontend/src`). „—” = niciun test
automat. Scenariile de calitate (`QS-nn`) sunt în [architecture/quality-scenarios.md](architecture/quality-scenarios.md).

## 1. Cerințe funcționale

| Cerință | ADR | Componente / fișiere | Teste | Stare | Lacune |
|---|---|---|---|---|---|
| REQ-F-01 Hartă live | 002 | `stores/liveBuses.ts`, `utils/liveBuses.ts`, `utils/liveSource.ts`, `components/MapView.vue` | `stores/liveBuses.test.ts` (Firebase imediat, comasare, comutare SignalR, repliere), `utils/liveBuses.test.ts` | implementat | `MapView.vue` (markeri, strat imperativ) nu are test; verificat manual |
| REQ-F-02 Linii, stații, orare, shapes | — | `Controllers/RoutesController.cs`, `StationsController.cs`, `ShapesController.cs`, `GTFSImporter.cs` | indirect: `AdminEditInvalidatesCacheTests.RouteColorChange_IsVisibleImmediately_OnCachedPublicEndpoint`; frontend `apiService.test.ts`, `lineColors.test.ts` | implementat | **Niciun test dedicat** pentru controllerele de rute/stații/shapes/orar |
| REQ-F-03 Planificator | — (CLAUDE.md) | `Services/RouteCalculatorService.cs`, `Controllers/RoutingController.cs`; client: `services/osrmService.ts`, `valhallaService.ts` | `RouteCalculatorServiceTests` (19 teste: direct, transfer, mers pe jos, orar real, arrive-by, rezervă la estimare, excepții de calendar); `PostgresIntegrationTests.SchedulePlanner_WorksOnPostgres` (doar cu `TEST_POSTGRES_CONNECTION`); `osrmService.test.ts`, `valhallaService.test.ts`, `geo.test.ts` | implementat | `RoutingController` nu are test HTTP; fără ADR dedicat |
| REQ-F-04 ETA / predicții | 008 | client: `utils/liveBuses.ts` (`computeStationEtas`); backend: `NetworkState.StopPredictions`, `TwinController.GetStopPredictions` | `utils/liveBuses.test.ts` (descriere `computeStationEtas`); `NetworkStateTests.StopPredictions_CoverStopsNotYetPassed` | parțial | Endpoint-ul `/api/twin/stops/{id}/predictions` nu are test HTTP; interfața nu consumă predicțiile twin |
| REQ-F-05 Conturi și autentificare | — | `Controllers/AuthController.cs`, `Services/JwtService.cs`, `services/adminService.ts`, `googleAuthService.ts` | `AuthControllerTests` (register/login, rol, fără admin), `JwtServiceTests` (11) | implementat | Calea Google nu are test |
| REQ-F-06 Favorite, notificări | — | `Controllers/FavoritesController.cs`, `composables/useFavorites.ts`, `useNotifications.ts`, `utils/favoriteIcons.ts` | `useFavorites.test.ts`, `useNotifications.test.ts`, `favoriteIcons.test.ts` | implementat | `FavoritesController` fără test backend |
| REQ-F-07 Bilete simulate | — | `Controllers/TicketsController.cs`, `Services/PaymentSimulatorService.cs`, `constants/ticketCatalog.ts` | `ticketsService.test.ts` (client) | implementat | **Niciun test backend** pentru `TicketsController` / `PaymentSimulatorService` (Luhn, refuzuri) |
| REQ-F-08 Administrare | — | `Controllers/AdminController.cs`, `Services/InvalidatesReferenceDataAttribute.cs`, `views/Admin*.vue` | `AdminEditInvalidatesCacheTests` (o singură acțiune) | implementat | Acoperire foarte slabă a `AdminController` |
| REQ-F-09 Import GTFS | — (CLAUDE.md) | `GTFSImporter.cs`, `Program.cs` (`POST /api/import-gtfs`, CLI `import-gtfs`), `Services/Gtfs/ServiceCalendarQuery.cs` | `TransitNetworkLoaderTests.ActiveServiceIds_FollowCalendarAndExceptions`; `RouteCalculatorServiceTests.ActiveServiceIds_*`; `PostgresIntegrationTests.ResetIdentitySequences_AllowsInsertAfterExplicitIds` | implementat | **`GTFSImporter` nu are teste**; calendarul de producție (Supabase) încă neimportat |
| REQ-F-10 Ingestie validată | 001, 006 | `TursibIngestion/PositionValidator.cs`, `IngestionWorker.cs`, `IngestionStats.cs`, `Program.cs`; `Tursib.Contracts/VehiclePosition.cs` | `PositionValidatorTests` (toate regulile), `ContractRoundTripTests`, `TopicsTests` | implementat | `IngestionWorker` (MQTT/Kafka/DLQ efectiv) fără test de integrare |
| REQ-F-11 Stare live și SignalR | 001, 002 | `Services/Events/VehiclePositionConsumer.cs`, `LiveVehicleState.cs`, `LiveBroadcastService.cs`, `Hubs/VehiclesHub.cs`, `EventPipelineExtensions.cs` | `LiveVehicleStateTests` (Upsert, DrainChanged, Prune), `VehiclesHubTests.NewClient_ReceivesSnapshot_ThenBatchedUpdates`; frontend: „applies batched updates and removals from the hub” | implementat | `VehiclePositionConsumer` (Kafka real) netestat; mesajul `removed` netestat pe backend |
| REQ-F-12 Istoric și replay | 003 | `HistorySampler.cs`, `HistoryQueue.cs`, `HistoryWriter.cs`, `Controllers/HistoryController.cs`, `Models/VehiclePositionRecord.cs`, migrarea `AddVehiclePositionHistory` | `HistorySamplerTests.RecordsAtMostOncePerIntervalPerVehicle`; `HistoryEndpointTests.RequiresAuthentication` | implementat | `HistoryWriter` (loturi, retenție) și validarea ferestrei (≤ 1 h) netestate; nu există UI de replay |
| REQ-F-13 GTFS-RT VehiclePositions | 001, 008 | `Services/Events/GtfsRealtimeFeedBuilder.cs`, `Controllers/GtfsRealtimeController.cs`, `Protos/gtfs-realtime.proto` | `GtfsRealtimeFeedBuilderTests` (`MapsAPositionToAVehicleEntity`, `MapsStatusToStopStatus`, `MatchedVehicleCarriesTripId_UnmatchedKeepsRouteOnly`, `FeedIsAFullDatasetThatRoundTripsThroughProtobuf`), `VehiclesHubTests.GtfsRealtimeEndpoint_ServesProtobufAndJson` | implementat | Nu e validat cu un validator extern GTFS-RT |
| REQ-F-14 GTFS-RT TripUpdates | 008 | `Services/Twin/TripUpdatesFeedBuilder.cs`, `GtfsRealtimeController.TripUpdates` | `TripUpdatesFeedBuilderTests.BuildsTripUpdates_WithTripStartDateAndDelay`, `EmptyFeed_WhenNoMatchesOrNoNetwork`; `TwinDisabledTests.TripUpdatesFeed_IsEmpty_WhenTwinIsOff` | implementat | Doar un `StopTimeUpdate` (următoarea stație) pe cursă; fără validator extern |
| REQ-F-15 Rețea per zi | 004 | `Tursib.Transit/Network/*` (`TransitNetworkBuilder`, `StopDistanceSolver`, `TransitNetworkDto`), `Geometry/ShapeGeometry.cs`, `Gtfs/*`; `Services/Twin/TransitNetworkLoader.cs`, `TransitNetworkProvider.cs`, `TwinController.GetNetwork` | `TransitNetworkBuilderTests` (15), `ShapeGeometryTests` (11), `GtfsTimeTests`, `ServiceClockTests`; `TransitNetworkLoaderTests`, `TransitNetworkProviderTests`, `TwinControllerTests.Network_Returns200/404/400`; `PostgresIntegrationTests.TransitNetworkLoader_WorksOnPostgres` | implementat | Corectitudinea pe feed-ul real e verificată manual (ADR-004), nu printr-un test pe feed real |
| REQ-F-16 Simulare determinist pe orar | 006 | `Tursib.Transit/Simulation/*` (`SimulationEngine`, `SimRandom`, `VehicleIdPool`, `SimulationModel`), `BusSimulator/ScheduleMode.cs`, `Publishers.cs` | `SimulationEngineTests` (10), `VehicleIdPoolTests` | implementat | `ScheduleMode`/publisherii nu au teste (CI doar construiește simulatorul) |
| REQ-F-17 Trip matching | 007 | `Tursib.Transit/Matching/TripMatcher.cs` | `TripMatcherTests` (9), `MatcherAccuracyTests.InfersTheRightTrip_AndTheDelay_FromNoisyPositions` | implementat | Acuratețea doar pe rețea sintetică |
| REQ-F-18 Twin live (stare, SignalR, REST) | 008 | `Services/Twin/TwinService.cs`, `TwinQueue.cs`, `NetworkState.cs`, `VehicleTwin.cs`, `TwinDtos.cs`, `TwinOptions.cs`, `Controllers/TwinController.cs`, `Hubs/VehiclesHub.cs` (`WatchRoute`) | `NetworkStateTests` (4), `TwinServiceTests.WatchRoute_ReceivesTwinStateOfThatRoute`, `TwinServiceTests.DeclaredTrip_FromTheQueue_IsMatchedEndToEnd`, `TwinRestTests.Vehicles_AndTrajectories_ReflectTheMatchedFleet`, `TwinDisabledTests.Vehicles_AreEmpty_WhenTwinIsOff` | implementat | Predicțiile REST fără test HTTP; ștergerea vehiculelor tăcute în `TwinService` testată doar la nivel `NetworkState.Prune`; frontend-ul nu consumă `twin` |
| REQ-F-19 Headway | 009 **(pe branch)** | `Tursib.Transit/Headways/` (`HeadwayCalculator`, `CanonicalMapper`, `HeadwayStats`, `HeadwayModel`, `PolylineTrajectory`), `Services/Twin/HeadwayEvaluator.cs`, `TwinController.GetHeadways` | `HeadwayCalculatorTests` (9), `HeadwayStatsTests` (3), `BunchingPipelineTests.TwoMatchedVehiclesCloseTogether_ProduceAPersistedEpisode_AMessage_AndAHeadwayRow`, `HeadwaysDisabledTests.Headways_AreEmpty_WhenTwinIsOff` | implementat pe branch | Neintegrat în baza de lucru; pragurile fixe de recalibrat cu date reale (ADR-009) |
| REQ-F-20 Detecție bunching | 009 **(pe branch)** | `Headways/BunchingDetector.cs`, `Services/Twin/BunchingRecorder.cs`, `Controllers/BunchingController.cs`, `Models/BunchingEvent.cs`, migrarea `AddBunchingEvents`, mesajul `bunching` | `BunchingDetectorTests` (8), `BunchingEventsEndpointTests` (5), `BunchingRecorderTests` (2), `BunchingPipelineTests` | implementat pe branch | Episod rămas deschis la oprirea backend-ului nu e curățat la pornire (ADR-009) |
| REQ-F-21 Holding și experimente | 010 **(pe branch)** | `Tursib.Transit/Control/` (`ThresholdHoldingPolicy`, `DaganzoHoldingPolicy`, `DefaultControlStopSelector`), `Experiments/` (`ExperimentRunner`, `MetricsCalculator`, `MeanCi`, `SyntheticNetwork`, `ExperimentReport`, `ScheduleReference`), `SimulationEngine.cs` (hold), `BusSimulator/ExperimentCommand.cs`; rezultate `docs/experiments/stage4-holding.md`, `stage4-holding-A.csv` | `HoldingPolicyTests`, `HoldingEngineTests` (10), `MetricsCalculatorTests` (8), `ExperimentRunnerTests` (11, între care `Holding_ReducesHeadwayVariationAndBunching_AtTheCostOfTripTime`) | implementat pe branch | Rezultate pe rețea sintetică și cerere presupusă; `ExperimentCommand` (CLI) fără test propriu |
| REQ-F-22 Consolă dispecer | — | planificat (etapa 4D); sursa de date: `GET /api/twin/routes/{id}/trajectories` | — | planificat | Nimic implementat în frontend |
| REQ-F-23 i18n, PWA, mod întunecat | — | `composables/useLanguage.ts`, `useDarkMode.ts`, `public/sw.js`, `vite.config.ts` | — (type-check: chei duplicate sparg `vue-tsc`) | implementat | Niciun test pentru dicționar/PWA |
| REQ-F-24 Adaptor Thoreb | 005 | — (nu există cod, intenționat) | — | planificat | Condiționat de acordul Tursib/Thoreb |
| REQ-F-25 Mobil (Capacitor) | — | `capacitor.config.ts`, `android/`, `ios/` | — | parțial | Fără demo pe dispozitiv |

## 2. Cerințe nefuncționale

| Cerință | Scenariu | ADR | Componente / fișiere | Teste | Stare | Lacune |
|---|---|---|---|---|---|---|
| REQ-N-01 Latență < 1,5 s | QS-01 | 001, 002 | lanț complet; `LiveBroadcastService` | — | țintă, nemăsurată | **Niciun test sau instrument de măsură**; planificat etapa 5 |
| REQ-N-02 Fallback Firebase | QS-02 | 002 | `stores/liveBuses.ts`, `utils/liveSource.ts` | `liveBuses.test.ts` („stays on Firebase when the hub cannot connect”, „falls back to Firebase when the hub closes for good”, …); `EventPipelineDisabledTests.WithoutKafka_HubIsNotMapped_AndFeedIsEmpty` | implementat | Fără test cu infrastructură reală căzută |
| REQ-N-03 Reconectare SignalR | QS-03 | 002 | `stores/liveBuses.ts` | `liveBuses.test.ts` („retries the hub with backoff after a failed start”, „caps the retry backoff at 5 minutes”, „retries the hub after it closes”) | implementat | — |
| REQ-N-04 Integritate la intrare | QS-04 | 001 | `PositionValidator.cs`, `IngestionWorker.Handle` | `PositionValidatorTests`, `ContractRoundTripTests` | implementat | Calea DLQ cu brokere reale netestată |
| REQ-N-05 Ordine per vehicul | QS-05 | 001 | `IngestionWorker.Produce` (cheie), `LiveVehicleState.Upsert` | `LiveVehicleStateTests.Upsert_KeepsTheNewestPositionPerVehicle` | implementat | **Cheia Kafka nu e verificată de niciun test** |
| REQ-N-06 Contrapresiune | QS-06 | 003, 008 | `HistoryQueue.cs`, `TwinQueue.cs` (`DropOldest`, 20 000) | — | implementat | **Fără teste** de depășire a cozii |
| REQ-N-07 Scalabilitate | QS-06 | 003, 008 | partiții în `docker-compose.yml`, lot de 500 ms | `HistorySamplerTests` (doar eșantionarea) | parțial | Fără test de încărcare; o singură instanță (asumat) |
| REQ-N-08 Autentificare și autorizare | QS-09 | — | `Program.cs` (JWT Bearer), `JwtService.cs`, `[Authorize(Roles = "Admin")]` pe `AdminController` și `HistoryController` | `JwtServiceTests`, `AuthControllerTests.Register_NeverGrantsAdminRole`, `HistoryEndpointTests.RequiresAuthentication` | implementat | `Favorites`/`Tickets` verifică tokenul prin cod propriu, fără teste; JWT în `localStorage` |
| REQ-N-09 Rate limiting | QS-07 | — | `Program.cs` (`AddRateLimiter`), `Services/RateLimitSettings.cs` | `RateLimitTests.Login_Returns429_AfterAuthLimit_PerClientIp`, `PublicEndpoints_AreNotLimitedByTheAuthPolicy` | implementat | Limita globală de 300/min netestată |
| REQ-N-10 CORS | QS-08 | 002 | `Program.cs` (politica `AllowVueApp`) | `CorsTests.Preflight_AllowsKnownOrigins`, `Preflight_RejectsUnknownOrigins` | implementat | — |
| REQ-N-11 MQTT TLS/auth | — | 001 (datorie) | `infra/mosquitto/mosquitto.conf` (anonim) | — | planificat | Declarat ca datorie tehnică |
| REQ-N-12 Confidențialitate | — | — | `Models/User.cs` (hash BCrypt), `Program.cs` | `AuthControllerTests.Register_ReturnsUserDetails_WithoutPasswordHash` | parțial | Fără analiză GDPR; JWT în `localStorage` |
| REQ-N-13 Testabilitate / reproductibilitate | QS-11, QS-15 | 006, 010 **(pe branch)** | `SimRandom.cs`, `SimulationEngine.cs`; **(pe branch)** `ExperimentRunner.cs` | `SimulationEngineTests.SameSeed_ProducesIdenticalStopEvents`, `DifferentSeed_ChangesTheRun`; **(pe branch)** `HoldingEngineTests.TheSameSeed_GivesTheSameRandomDraws_RegardlessOfPolicy`, `ExperimentRunnerTests.Run_IsDeterministic`, `Run_PairsSeeds_SoTheSamePolicyTwiceHasZeroDifference` | implementat (3B); experimente pe branch | — |
| REQ-N-14 Modificabilitate | QS-10 | 004, 005, 006 | `Tursib.Transit` (fără EF/IO), `Tursib.Contracts`, `IPositionPublisher`, `IHoldingPolicy` | întreg `Tursib.Transit.Tests` (rulează fără DB și fără broker) | implementat | Proprietate arhitecturală, nemăsurată cantitativ |
| REQ-N-15 Volum istoric | QS-06 | 003 | `HistorySampler.cs`, `HistoryWriter.cs` (curățare zilnică) | `HistorySamplerTests.RecordsAtMostOncePerIntervalPerVehicle` | implementat | Volumul real și retenția netestate |
| REQ-N-16 Izolarea producției | QS-13 | 002, 008 | `EventPipelineExtensions.AddEventPipeline`, `Program.cs` (`NetworkState` mereu) | `EventPipelineDisabledTests`, `TwinDisabledTests` (2) | implementat | — |
| REQ-N-17 Standarde | — | 001, 008 | GTFS, GTFS-RT, MQTT, Kafka, SignalR | `GtfsRealtimeFeedBuilderTests`, `TripUpdatesFeedBuilderTests` | implementat | Fără validare externă a feed-urilor |
| REQ-N-18 Observabilitate | — | — | doar `TursibIngestion` `/health` și jurnale | — | planificat | Etapa 5 |
| REQ-N-19 Construirea rețelei | QS-14 | 004 | `TransitNetworkProvider.cs` | `TransitNetworkProviderTests` (cache, nu durată) | măsurat ad-hoc (~0,3 s, ADR-004) | **Durata nu e protejată de test** |
| REQ-N-20 Acuratețea matcher-ului | QS-12 | 007 | `TripMatcher.cs` | `MatcherAccuracyTests.InfersTheRightTrip_AndTheDelay_FromNoisyPositions` | măsurat pe date sintetice | Nemăsurat pe traseele reale |
| REQ-N-21 Portabilitate și CI | — | 001 | `docker-compose.yml`, `.github/workflows/ci.yml`, `render.yaml`, Dockerfile-urile | CI rulează `TursibBackend.Tests`, `TursibIngestion.Tests`, `Tursib.Transit.Tests`, build simulator, frontend, imagini Docker | implementat | Simulatorul doar se construiește în CI (fără teste) |
| REQ-N-22 Toleranță la defecte, încărcare | — | — | — | — | planificat | Etapa 5 |
| REQ-N-23 Utilizabilitate / accesibilitate | — | — | `utils/lineColors.ts`, `assets/main.css` | `lineColors.test.ts` (contrast/nuanță) | implementat | Țintele de 44 px și `aria-label` nu au teste automate |
| REQ-N-24 Consistența cache-ului | — | 004 | `Services/ReferenceDataCache.cs`, `InvalidatesReferenceDataAttribute.cs`, `TransitNetworkProvider` (`ChangeToken`) | `ReferenceDataCacheTests.Invalidate_EvictsEntriesCreatedBefore_ButNotAfter`, `AdminEditInvalidatesCacheTests`, `TransitNetworkProviderTests.CachesPerDate_AndInvalidateDropsTheNetworks` | implementat | — |

## 3. Trasabilitate inversă: ADR → cerințe

| ADR | Titlu scurt | Cerințe susținute |
|---|---|---|
| 001 | MQTT + Kafka | REQ-F-10, F-11, F-13; REQ-N-01, N-04, N-05, N-11, N-17, N-21 |
| 002 | SignalR + Firebase | REQ-F-01, F-11; REQ-N-01, N-02, N-03, N-10, N-16 |
| 003 | Istoric eșantionat | REQ-F-12; REQ-N-06, N-07, N-15 |
| 004 | Nucleu de transport | REQ-F-15; REQ-N-14, N-19, N-24 |
| 005 | Thoreb ca referință | REQ-F-24; REQ-N-14 |
| 006 | Motor de simulare | REQ-F-16; REQ-N-13, N-14 |
| 007 | Trip matching | REQ-F-17; REQ-N-20 |
| 008 | Serviciul twin | REQ-F-04, F-14, F-18; REQ-N-06, N-07, N-16 |
| 009 **(pe branch)** | Headway și bunching | REQ-F-19, F-20 |
| 010 **(pe branch)** | Holding și experimente | REQ-F-21; REQ-N-13 |

Cerințe **fără ADR**: REQ-F-02, F-03, F-05…F-09, F-23, F-25, REQ-N-08, N-09, N-12, N-18, N-22, N-23.
Majoritatea sunt moștenite din lucrarea de licență; pentru cele din partea de master (observabilitate,
securizarea MQTT, toleranță la defecte) un ADR va apărea în etapa 5.

## 4. Lacune pe scurt (în ordinea importanței pentru lucrare)

1. **Latența cap-coadă (REQ-N-01) nu a fost măsurată.** Este cerința de calitate centrală a unui sistem „live”.
2. **Fără teste de încărcare / de defect real** (REQ-N-07, N-22): scalabilitatea și contrapresiunea sunt argumentate,
   nu demonstrate. Cozile `DropOldest` nu au test.
3. **Calea cu brokere reale** (Mosquitto → ingestie → Kafka → backend, DLQ, cheia de partiționare) nu are test de
   integrare; este verificată doar prin părți (validator, `LiveVehicleState`) și manual.
4. **`GTFSImporter` fără teste** (REQ-F-09), deși toate planurile de orar și twin-ul depind de el.
5. **Backend-ul pentru bilete, favorite, administrare și rute/stații** este în mare parte netestat (REQ-F-02, F-06…F-08).
6. **Twin-ul nu are consumator în interfață** (REQ-F-04, F-18) până la consola din etapa 4D; mesajele `twin` și `bunching`
   nu sunt citite de frontend.
7. **Acuratețea matcher-ului** este măsurată doar pe rețea sintetică (REQ-N-20).
8. **Etapele 4A și 4B** există pe branch-uri și nu sunt integrate încă în baza acestui document.
9. **Rezultatele experimentelor** (REQ-F-21) sunt pe un model presupus, nu pe date reale de pasageri.
