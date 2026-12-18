# Stage 3: Digital twin (backend)

The digital twin runs **inside the backend** and consumes the local Kafka live feed. It maps each
live position to a scheduled GTFS trip, keeps a live `NetworkState` and serves it over SignalR,
GTFS-RT and REST. It only runs when the event pipeline (Kafka) is configured, so production on
Render (Firebase, no Kafka) is unaffected. See ADR-004 (transit core), ADR-006 (simulation),
ADR-007 (trip matching) and ADR-008 (this service).

```mermaid
flowchart LR
    SIM[BusSimulator<br/>SIM_MODE=schedule] -->|MQTT| ING[TursibIngestion]
    ING -->|Kafka: vehicle-positions| CONS[VehiclePositionConsumer]
    CONS --> LVS[LiveVehicleState<br/>map/GTFS-RT]
    CONS -->|TryEnqueue| TQ[(TwinQueue<br/>bounded, DropOldest)]
    TQ -->|single reader| TS[TwinService<br/>BackgroundService]
    PROV[TransitNetworkProvider<br/>network per day] --> TS
    TS -->|TripMatcher.Update| TS
    TS --> NS[NetworkState<br/>VehicleTwin per vehicle]
    NS -->|twin message, route-{id} groups| HUB[VehiclesHub / SignalR]
    NS --> RT[/gtfs-rt/trip-updates<br/>+ trip ids on vehicle-positions/]
    NS --> REST[/api/twin/vehicles<br/>/stops/{id}/predictions<br/>/routes/{id}/trajectories/]
```

## Flow

1. `VehiclePositionConsumer` reads validated positions from Kafka. After updating `LiveVehicleState`
   (the map / GTFS-RT vehicle feed) it also enqueues each fresh position into `TwinQueue` when the
   twin is registered.
2. `TwinService` is the **single reader** of `TwinQueue` (so the non-thread-safe `TripMatcher` is only
   touched here). Every `Twin:EvaluateEverySec` it loads the day's `TransitNetwork`, drains the queue,
   runs the shared `TripMatcher` and stores a `VehicleTwin` (position + match + trajectory ring) in
   `NetworkState`.
3. Every tick it pushes the vehicles that changed to their route's SignalR group (`route-{id}`,
   message `"twin"`), and prunes vehicles that stopped reporting (dropping them from the matcher too).
4. `NetworkState` feeds the read surfaces: SignalR per-route twin state, GTFS-RT (`trip_id` +
   `start_date` on `vehicle-positions`, a full `TripUpdates` feed on `/gtfs-rt/trip-updates`) and the
   public REST endpoints.

## Off in production

`NetworkState` is always registered, so `/api/twin/*` and `/gtfs-rt/trip-updates` return empty rather
than failing. `TwinQueue` and `TwinService` are registered only by `AddEventPipeline`, i.e. only when
`Kafka:BootstrapServers` is set and `Twin:Enabled` is true. Without Kafka: no consumer, no twin, the
hub is not mapped (404), and every twin read is empty — production keeps running on Firebase.
