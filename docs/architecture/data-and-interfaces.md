# Date și interfețe

Catalog al interfețelor sistemului: MQTT, Kafka, SignalR, REST, GTFS-Realtime, tabelele GTFS și tabelele
PostgreSQL relevante pentru twin. Starea descrisă este `main` la 2026-12-22 (plus controlul live, 23 dec.). Containerele sunt în [c4.md](c4.md), cerințele în
[../requirements.md](../requirements.md).

## 1. Parcursul unei poziții

```mermaid
sequenceDiagram
  autonumber
  participant S as BusSimulator
  participant M as Mosquitto
  participant I as TursibIngestion
  participant K as Kafka (Redpanda)
  participant C as VehiclePositionConsumer
  participant L as LiveVehicleState
  participant T as TwinQueue / TwinService
  participant H as VehiclesHub (SignalR)
  participant R as GTFS-RT controller
  participant F as Frontend (store liveBuses)

  S->>M: PUBLISH tursib/vehicles/{route}/{vehicle}/position (QoS 1, JSON)
  M->>I: mesaj (abonare tursib/vehicles/+/+/position)
  I->>I: PositionValidator.Validate
  alt valid
    I->>K: vehicle-positions, cheie = vehicleId
  else invalid
    I->>K: vehicle-positions-dlq, headere reason și mqtt-topic
  end
  K->>C: Consume (grup tursib-backend)
  C->>L: Upsert (ignoră poziții mai vechi)
  opt poziția e nouă
    C->>T: TryEnqueue
    Note over T: la fiecare Twin:EvaluateEverySec (2 s):<br/>TripMatcher.Update, NetworkState
  end
  L-->>H: la fiecare 500 ms, mesajul positions (lot)
  T-->>H: mesajul twin, grup route-{id}, doar dacă clientul a apelat WatchRoute
  H-->>F: snapshot, positions, removed, twin
  F->>R: opțional, clienți GTFS-RT: GET /gtfs-rt/vehicle-positions
  R-->>F: protobuf sau JSON, cu trip_id dacă vehiculul e potrivit
```

În producție lanțul este scurt: simulatorul scrie în Firebase (`bus_locations/route_X_bus_Y`) și
browserul citește direct; nu există MQTT, Kafka, ingestie sau twin.

## 2. MQTT

| Element | Valoare |
|---|---|
| Broker | Mosquitto 2.0.20, port 1883, anonim, fără TLS (doar local; securizarea e planificată, REQ-N-11) |
| Topic de publicare | `tursib/vehicles/{routeId}/{vehicleId}/position` (`Topics.MqttPosition`) |
| Filtru de abonare | `tursib/vehicles/+/+/position` (`Topics.MqttPositionFilter`) |
| QoS | 1 (cel puțin o dată), sesiune curată, reconectare gestionată (client „managed”) |
| Publicator | `MqttPublisher` din `BusSimulator/Publishers.cs`; la căderea brokerului coada de 2 000 de mesaje elimină cele mai vechi |
| Consumator | `IngestionWorker` (`TursibIngestion/`) |

### Payload: `VehiclePosition` (`Tursib.Contracts/VehiclePosition.cs`)

JSON camelCase, câmpurile `null` sunt omise (`ContractJson.Options`). Schema are `SchemaVersion = 1`;
câmpurile necunoscute sunt ignorate la deserializare, deci consumatorii vechi rămân compatibili
(`ContractRoundTripTests.IgnoresUnknownFields_SoOlderConsumersKeepWorking`).

| Câmp | Tip | Obligatoriu | Semnificație și reguli de validare |
|---|---|---|---|
| `schemaVersion` | int | da (implicit 1) | Orice altă valoare ⇒ `unsupported_schema_version` |
| `vehicleId` | string | da | ex. `route_12_bus_0`; trebuie să coincidă cu segmentul din topic (`vehicle_id_mismatch`) |
| `routeId` | int | da | > 0 (`missing_route`) |
| `routeNumber`, `routeName` | string | nu | Etichete pentru interfață și GTFS-RT |
| `latitude`, `longitude` | double | da | În dreptunghiul 45,60–45,93 N, 23,87–24,41 E (`out_of_service_area`) |
| `timestamp` | long | da | Unix, secunde; nu mai vechi de 5 min (`stale_timestamp`), nu cu > 30 s în viitor (`future_timestamp`) |
| `speed` | double | da | km/h, 0–120 (`invalid_speed`) |
| `heading` | double | da | grade de la nord, 0–360 (`invalid_heading`) |
| `occupancy` | int? | nu | Procent 0–100 (`invalid_occupancy`) |
| `status` | string? | nu | `in_transit`, `approaching`, `at_station`, `departing` |
| `directionId` | int? | nu | Direcția GTFS |
| `tripId` | string? | nu | Cursa GTFS, dacă e cunoscută; ≤ 64 caractere (`invalid_trip_id`). Setat de modul `schedule`, nul în `legacy` |
| `nextStationId`, `nextStationName` | int?, string? | nu | Următoarea stație |
| `nextStationEta` | int? | nu | Secunde până la stație |

Numele câmpurilor sunt cele pe care frontend-ul le citea deja din Firebase (`TopicsTests.SerializedJsonUsesTheFieldNamesTheFrontendReads`).

### Controlul live (ADR-013, doar cu `Control__Enabled=true`)

| Topic | Publicator → abonat | Payload (`Tursib.Contracts/HoldCommand.cs`) |
|---|---|---|
| `tursib/vehicles/{routeId}/{vehicleId}/command` | backend → simulator (modul `schedule`, `PUBLISH_TARGETS` cu `mqtt`) | `HoldCommand`: `schemaVersion`, `commandId`, `vehicleId`, `routeId`, `tripId`, `stopId`, `holdSeconds`, `issuedAt`, `expiresAt`, `policy` |
| `tursib/vehicles/{routeId}/{vehicleId}/command/ack` | simulator → backend | `HoldCommandAck`: `schemaVersion`, `commandId`, `vehicleId`, `status` (`applied`, `rejected`), `reason`, `timestamp` |

QoS 1, fără `retain`. Vehiculul ignoră redelivrările aceleiași comenzi și respinge comenzile expirate
sau cu reținere peste 600 s. Ingestia nu se abonează la aceste topicuri.

## 3. Kafka

| Topic | Partiții (în `docker-compose.yml`) | Cheie | Valoare | Producător | Consumator |
|---|---:|---|---|---|---|
| `vehicle-positions` | 6 | `vehicleId` | JSON `VehiclePosition` (exact payload-ul MQTT validat) | `IngestionWorker` (acks=all, idempotent, LZ4) | `VehiclePositionConsumer`, grupul `tursib-backend`, începe de la cel mai nou offset (`AutoOffsetReset.Latest`), `EnableAutoOffsetStore=false` + `StoreOffset` după procesare |
| `vehicle-positions-dlq` | 1 | `vehicleId` (sau topicul MQTT dacă mesajul nu s-a putut parsa) | Payload-ul original | `IngestionWorker` | nimeni (se inspectează în Redpanda Console, `:8081`) |

Header-e pe DLQ: `reason` (unul din motivele din §2) și `mqtt-topic`. Brokerul local: Redpanda v24.2.18,
adresa externă `localhost:19092`, internă `redpanda:9092`. Ingestia expune `GET /health` cu contoare
(`received`, `accepted`, `rejected`, `produceErrors`, `rejectReasons`); întoarce 503 cât timp MQTT nu e conectat.

## 4. SignalR — `/hubs/vehicles`

Hub-ul este mapat **doar** cu `Kafka:BootstrapServers` setat (altfel 404, de care frontend-ul depinde pentru
fallback). Politica CORS „AllowVueApp” se aplică; clientul se conectează fără credențiale. `/hubs` e exclus din
limitarea de rată.

| Direcție | Mesaj / metodă | Payload | Când |
|---|---|---|---|
| server → client | `snapshot` | listă `VehiclePosition` (toate vehiculele) | la conectare (`OnConnectedAsync`) |
| server → client | `positions` | listă `VehiclePosition` (doar cele schimbate) | lot la `Kafka:BroadcastIntervalMs` (500 ms), către toți clienții |
| server → client | `removed` | listă de `vehicleId` | vehicule fără raportare mai mult de `Kafka:StaleAfterSeconds` (120 s); verificare la 30 s |
| client → server | `WatchRoute(routeId)` / `UnwatchRoute(routeId)` | int | intră/iese din grupul `route-{routeId}` |
| server → client | `twin` | listă `TwinVehicleDto` | la fiecare `Twin:EvaluateEverySec` (2 s), doar vehiculele schimbate, doar către grupul liniei |
| server → client | `bunching` (ADR-009) | `BunchingMessageDto` (episod + `closed`) | la deschiderea/închiderea unui episod, către grupul liniei |
| server → client | `control` (ADR-013) | `HoldAdviceDto` (sfat și starea lui) | la trimitere, aplicare sau expirare, către grupul liniei; doar cu controlul pornit |

`TwinVehicleDto`: `vehicleId`, `tripId`, `routeId`, `directionId`, `lat`, `lon`, `distanceAlongM`, `progress`,
`delaySec`, `nextStopId`, `status`, `timestamp`. Câmpurile de cursă sunt `null` cât vehiculul nu e potrivit.

Harta consumă `snapshot`, `positions` și `removed` (`stores/liveBuses.ts`). Consola dispecerului deschide o conexiune
proprie (`composables/useRouteTwin.ts`), urmărește linia selectată și consumă `twin` și `bunching`, suprapuse peste ultimul
răspuns REST (`utils/dispatchLive.ts`).

## 5. REST

Prefixul este `/api`. „Public” = fără token; „JWT” = identitate verificată din antetul `Authorization`
(în `FavoritesController` și `TicketsController`, prin cod propriu); „Admin” = `[Authorize(Roles = "Admin")]`.
Limita globală: 300 cereri/min/IP (10/min pe `AuthController`).

### 5.1 Date publice

| Metodă și cale | Acces | Rol |
|---|---|---|
| `GET /api/routes`, `/api/routes/{id}`, `/api/routes/{id}/stations` | public | linii și stațiile lor |
| `GET /api/stations`, `/{id}`, `/{id}/routes`, `/{id}/schedule` | public | stații, liniile lor, orar |
| `GET /api/shapes/{shapeId}`, `/route/{routeId}`, `/route/{routeId}/segment` | public | geometria traseelor |
| `POST /api/routing/calculate`, `/alternatives` | public | planificator (orar real; estimare ca rezervă) |
| `GET /api/buses`, `/{id}` | public | autobuze din baza de date |
| `POST /api/auth/login`, `/register`, `/google` | public, limitat 10/min | autentificare |
| `GET/POST/PUT/DELETE /api/favorites…` | JWT | favorite |
| `POST /api/tickets/purchase`, `GET /api/tickets`, `/{id}` | JWT | bilete (plată simulată) |

### 5.2 Digital twin (public, doar citire)

| Metodă și cale | Rol | Fără twin |
|---|---|---|
| `GET /api/twin/network?date=yyyy-MM-dd` | `TransitNetworkDto` al zilei (implicit azi, Europe/Bucharest) | 404 dacă nu circulă servicii; 400 la dată greșită |
| `GET /api/twin/vehicles?routeId=` | vehiculele potrivite (`TwinVehicleDto`) | listă goală |
| `GET /api/twin/stops/{stopId}/predictions` | sosiri prezise la stație: orar + întârziere, cu `etaSec` | listă goală |
| `GET /api/twin/routes/{routeId}/trajectories?directionId=&minutes=` | date timp–distanță pentru graficul Marey: stațiile canonice cu distanțe, traiectoriile reale, liniile orarului | obiect gol |
| `GET /api/twin/routes/{routeId}/headways?directionId=` (ADR-009) | headway curent între perechi consecutive + statistici (interval mediu, așteptare medie, CV de la două intervale în sus) | gol |

`TransitNetworkDto`: `schemaVersion`, `serviceDate`, `stops[]` (`id`, `name`, `lat`, `lon`), `shapes[]` (`id`,
`coords`), `patterns[]` (`id`, `routeId`, `directionId`, `shapeId`, `stopIds`, `stopDistM`), `trips[]` (`id`,
`routeId`, `directionId`, `serviceId`, `patternId`, `arr`, `dep`; secunde de la începutul zilei de serviciu,
pot depăși 86 400). Răspunsul e comprimat (Brotli/Gzip); ~3,4 MB necomprimat (ADR-004).

### 5.3 Administrare

| Metodă și cale | Acces | Rol |
|---|---|---|
| `/api/admin/routes`, `/stations`, `/routes/{id}/stations…`, `/buses`, `/users`, `/tickets`, `/statistics` (GET/POST/PUT/PATCH/DELETE) | Admin | administrarea datelor; acțiunile marcate `[InvalidatesReferenceData]` golesc cache-ul |
| `POST /api/import-gtfs` | Admin | importă feed-ul din `GTFS_PATH`, apoi invalidează cache-urile |
| `GET /api/history/positions?from=&to=&routeId=&vehicleId=` | Admin | replay: fereastră ≤ 1 h, ≤ 50 000 rânduri |
| `GET /api/bunching/events?from=&to=&routeId=` | Admin | episoade de bunching (fereastră ≤ 7 zile, altfel 400) |
| `GET /api/bunching/summary?date=yyyy-MM-dd` | Admin | episoade per linie în ziua locală, cu cele încă deschise |
| `GET /api/control/advice?routeId=&limit=` | Admin | `enabled`, politica și sfaturile de reținere, cele mai noi primele (ADR-013) |
| `GET /api/debug/*` | doar în Development | diagnostic (`/api/debug/services` este public în Development) |

Comenzi de întreținere (rulează după migrări și se opresc): `dotnet run -- copy-from-sqlite <fișier>` și
`dotnet run -- import-gtfs <folder>`.

### 5.4 Observabilitate (ADR-011)

Pe backend și pe ingestie, publice și fără limită de rată; etichetele metricilor vin doar din mulțimi fixe.

| Cale | Rol |
|---|---|
| `GET /metrics` | metrici Prometheus (contorul `Tursib`), cu valori 0 când pipeline-ul e oprit |
| `GET /health/live` | procesul răspunde; nu verifică dependențe |
| `GET /health/ready` | backend: 503 fără baza de date sau cu migrările neaplicate; consumatorul Kafka fără partiții apare `degraded`, dar cu 200 |

Cât timp baza de date nu e disponibilă, rutele `/api` răspund **503** cu
`{ "error": "database_unavailable", "message": "…" }` și antetul `Retry-After`.

## 6. GTFS-Realtime

Controller: `GtfsRealtimeController`, ruta `/gtfs-rt`. Format binar protobuf (`application/x-protobuf`) sau,
cu `?format=json`, JSON. Antet `Cache-Control: no-cache`. Feed-urile sunt `FULL_DATASET`, versiunea `2.0`.

| Cale | Conținut | Detalii |
|---|---|---|
| `/gtfs-rt/vehicle-positions` (și `.pb`) | `VehiclePosition` per vehicul din `LiveVehicleState` | `route_id`, `direction_id`; dacă twin-ul a potrivit vehiculul: `trip_id`, `start_date`, `ScheduleRelationship=SCHEDULED`. Viteza e convertită în m/s; `current_status` din `status`; `stop_id` din `nextStationId`; `occupancy_percentage` din `occupancy` |
| `/gtfs-rt/trip-updates` (și `.pb`) | `TripUpdate` per vehicul potrivit | `trip_id`, `route_id`, `direction_id`, `start_date`, vehicul, `delay`, un `StopTimeUpdate` pentru următoarea stație |

Fără Kafka sau fără twin, feed-urile sunt valide, dar fără entități. Schema este în `TursibBackend/Protos/gtfs-realtime.proto`.

## 7. Tabele GTFS (feed-ul Tursib)

Fișiere importate de `GTFSImporter`: `routes.txt`, `stops.txt`, `shapes.txt`, `trips.txt`, `stop_times.txt`,
`calendar.txt`, `calendar_dates.txt` (ultimele două sunt opționale; lipsa lor lasă planificatorul pe estimare).
Particularități ale feed-ului (ADR-004): fără `shape_dist_traveled`, trasee circulare, ore peste 24:00,
`direction_id` uneori lipsă (tratat ca 0). Servicii active într-o zi = `calendar.txt` pe zile din interval,
minus excepțiile de tip „eliminat”, plus cele „adăugat”.

## 8. Tabele PostgreSQL

Provider Npgsql, migrări la pornire (`InitialPostgres`, `AddServiceCalendarDates`, `AddVehiclePositionHistory`;
`AddBunchingEvents`). Acces numai prin LINQ.

| Tabel | Conținut | Folosit de twin |
|---|---|---|
| `Routes`, `Stations`, `RouteStations` | linii, stații (id GTFS), ordinea stațiilor pe linie (derivată de importer dintr-o cursă reprezentativă) | stațiile și numele lor |
| `Trips`, `StopTimes` | curse (`TripId`, `RouteId`, `ServiceId`, `DirectionId`, `ShapeId`) și orele la stații (`ArrivalTime`, `DepartureTime` ca text GTFS, `StopSequence`) | sursa rețelei zilei (prin `TransitNetworkLoader`) |
| `Shapes` (entitatea `ShapePoint`) | puncte ale traseelor (`ShapeId`, `Sequence`, lat, lon) | geometria |
| `ServiceCalendars`, `ServiceCalendarDates` | calendarul și excepțiile | serviciile active (`ServiceCalendarQuery`) |
| `VehiclePositionHistory` | un rând/vehicul/5 s: `VehicleId`, `RouteId`, lat, lon, `Speed`, `Heading`, `Occupancy`, `RecordedAt` (UTC); indecși `(VehicleId, RecordedAt)`, `(RouteId, RecordedAt)`, `RecordedAt`; retenție 3 zile | nu (analiză și replay; nu are `TripId`) |
| `BunchingEvents` | episoade: `Id` (Guid), `RouteId`, `DirectionId`, vehiculele, `StartedAt`/`EndedAt` (UTC), `MinRatio`, `MinDistanceM`, `MaxSeverity`; index `(RouteId, StartedAt)` | scris de `BunchingRecorder` |
| `Users`, `Tickets`, `Payments`, `Buses` | conturi (cu `PasswordHash` BCrypt, rol, e-mail Google, favorite ca JSON), bilete, plăți simulate, autobuze administrative | nu |

Starea twin-ului în sine (`NetworkState`, `LiveVehicleState`, rețeaua zilei) este **în memorie**, nu în baza de
date: se pierde la repornire și se reconstruiește din Kafka (de la offset-ul cel mai nou) și din GTFS.

## 9. Configurare relevantă (variabile de mediu)

| Variabilă / secțiune | Efect |
|---|---|
| `Kafka__BootstrapServers` | pornește consumatorul, hub-ul, istoricul și (implicit) twin-ul; gol = pipeline oprit |
| `Kafka__GroupId`, `HistorySampleSeconds`, `HistoryRetentionDays`, `StaleAfterSeconds`, `BroadcastIntervalMs` | parametrii pipeline-ului (implicit `tursib-backend`, 5, 3, 120, 500) |
| `Twin__Enabled`, `EvaluateEverySec`, `ClockOffsetMinutes`, `TrajectoryMinutes`, `TrajectorySampleSeconds` | twin (implicit true, 2, 0, 120, 5) |
| `Control__Enabled`, `Policy`, `Alpha`, `SlackSec`, `MaxHoldSec`, `AllStops`, `DecisionDistanceM`, `AtStopToleranceM`, `MinHoldSec`, `CommandTtlSec`, `MqttHost`, `MqttPort` | control live (implicit false, `threshold`, parametrii politicii, false, 200, 30, 5, 180, `localhost`, 1883) |
| `SIM_ACCEPT_COMMANDS` | simulator: `false` ignoră comenzile de reținere |
| `PUBLISH_TARGETS`, `MQTT_HOST`, `MQTT_PORT`, `FIREBASE_URL`, `TURSIB_API_URL` | simulator |
| `SIM_MODE`, `SIM_ROUTES`, `SIM_SEED`, `SIM_SEND_TRIP_ID`, `SIM_CLOCK_OFFSET_MIN`, `NETWORK_FILE` | simulator în modul `schedule` |
| `MQTT_HOST`, `MQTT_PORT`, `KAFKA_BOOTSTRAP_SERVERS` | ingestie |
| `VITE_API_URL`, `VITE_LIVE_SOURCE` | frontend (`firebase` dezactivează încercarea SignalR) |
| `JWT_KEY`, `ConnectionStrings__DefaultConnection`, `CORS_ALLOWED_ORIGINS`, `ADMIN_USERNAME`/`ADMIN_PASSWORD`, `GTFS_PATH`, `GOOGLE_CLIENT_ID` | backend |

Tot în secțiunea `Twin` (ADR-009): `BunchingEvaluateEverySec` (10), `HeadwayMaxAgeSec` (60),
`BunchingWarningRatio` (0,5), `BunchingBunchedRatio` (0,25), `BunchingAbsoluteDistanceM` (150),
`BunchingOpenAfter` (2), `BunchingCloseRatio` (0,6), `BunchingCloseAfter` (2).

## 10. Linie de comandă: experimente (ADR-010)

`dotnet run --project BusSimulator -- experiment --network <fișier.json | URL backend | synthetic[:stații[:interval]]> --from 07:00 --to 10:00 [--route N] [--dir 0] [--seeds 30] [--seed 1] [--demand 1.5] [--policies none,threshold[:alpha:max],daganzo[:slack:alpha:max]] [--perturb delay:<tripId>@<stopIdx>:<sec>] [--out raport.md] [--csv serii.csv]`.
Rulează în proces, fără MQTT/Kafka; produce tabele Markdown și un CSV pe sămânță.
