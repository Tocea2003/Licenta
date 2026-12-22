# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## What this is

TURSIB Tracker: real-time bus tracking and trip planning for Sibiu public transport, built on the real Tursib GTFS feed. Originally a bachelor thesis; now being extended as a master's "Advanced System Engineering" project (event-driven platform, digital twin, bus-bunching control). UI copy is Romanian first, with English and German translations.

Deployables plus tests:

- `TursibBackend/` – ASP.NET Core 9 REST API (EF Core, JWT auth, GTFS import, routing).
- `TursibFrontend/Frontend/` – Vue 3 + TypeScript + Vite PWA (Leaflet map, Pinia, Capacitor for Android/iOS).
- `BusSimulator/` – .NET console app that simulates buses along GTFS shapes and publishes positions to Firebase and/or MQTT (`PUBLISH_TARGETS`).
- `TursibIngestion/` – .NET worker: MQTT → validation → Kafka (Redpanda). Local only.
- `Tursib.Contracts/` – shared `VehiclePosition` record, topic names and JSON options (simulator, ingestion, backend).
- `Tursib.Transit/` – pure library (no EF/IO): the GTFS network of one service day, shape geometry and projection (digital twin core).
- `TursibBackend.Tests/`, `TursibIngestion.Tests/`, `Tursib.Transit.Tests/` – xUnit tests.
- `docs/` – ADRs (`docs/adr`) and architecture notes.

The root `.gitignore` is a **whitelist** (`*` then `!folder/**`). A new top-level file or folder is ignored until it is added there.

## Commands

The machine may only have the .NET 10 runtime while projects target net9.0; prefix `dotnet` commands with `DOTNET_ROLL_FORWARD=Major` if you get "framework not found".

Backend:

```bash
docker compose --profile events up -d mosquitto redpanda redpanda-init redpanda-console ingestion  # event pipeline (Console: http://localhost:8081)
docker compose --profile events --profile observability up -d   # adds Prometheus :9090 and Grafana :3000 (they scrape the API on host port 5022)
cd TursibBackend && dotnet run                     # API on http://localhost:5022
cd TursibBackend.Tests && dotnet test              # all backend tests
dotnet test Tursib.Transit.Tests                   # transit core + simulation engine (pure, no DB)
SIM_MODE=schedule SIM_ROUTES=12 dotnet run --project BusSimulator  # schedule simulation (needs the API running)
dotnet test TursibBackend.Tests --filter "FullyQualifiedName~RouteCalculatorServiceTests"
dotnet test TursibBackend.Tests --filter "FullyQualifiedName~CorsTests.Preflight_RejectsUnknownOrigins"
```

The API needs `JWT_KEY` (env) or `Jwt:Key` in config. An admin account is bootstrapped at startup from `ADMIN_USERNAME` / `ADMIN_PASSWORD` only when no admin exists; public registration and Google login always create role `User`.

Frontend (run inside `TursibFrontend/Frontend`):

```bash
npm ci
npm run dev                                        # Vite on :5173 (strictPort); API from VITE_API_URL, default http://localhost:5022/api
npx vitest run                                     # all unit tests
npx vitest run src/utils/lineColors.test.ts        # one file
npx vitest run -t "normalizes color and routeColor" # by test name
npx vue-tsc --build                                # type-check
npx oxlint . -D correctness --ignore-path .gitignore
npx eslint .
npx vite build
```

CI (`.github/workflows/ci.yml`) runs backend tests, the simulator build, frontend lint/type-check/tests/build and Docker image builds on PRs and pushes to `main`. Lint must have 0 errors; `no-explicit-any` is only a warning until `MapView.vue` is fully typed.

## Backend architecture

- `Program.cs` wires everything: DbContext, JWT bearer auth, rate limiting per client IP (global 300/min except `/hubs`, `auth` policy 10/min on `AuthController`; configurable under `RateLimiting`, client IP from `X-Forwarded-For` via `UseForwardedHeaders`), an **exact-origin** CORS allow-list (production frontend, Capacitor origins, localhost ports only in Development, extra origins via `CORS_ALLOWED_ORIGINS`), migrations on startup (only for relational providers, so InMemory tests work), and the admin-only `POST /api/import-gtfs`.
- GTFS data (`Routes`, `Stations`, `RouteStations`, `Trips`, `StopTimes`, `Shapes`, `ServiceCalendars`) is loaded by `GTFSImporter`. `RouteStations` is derived: for each route the importer picks a representative trip (most frequent stop count, then earliest departure) and stores its stops in order.
- `Services/RouteCalculatorService.cs` is the routing core and has two planners:
  1. **Schedule-based** (tried first): builds a per-day index of real trips from `StopTimes`, filtered by `ServiceCalendars` and `ServiceCalendarDates` exceptions for that date, and runs a time-dependent earliest-arrival search with walking links between stops within 500 m. Supports depart-at and arrive-by, and enumerates successive real departures.
  2. **Estimated Dijkstra** (fallback when there is no calendar/schedule for that date): graph of consecutive stops per route plus walking edges, travel time from average speed.
  Both are cached in `IMemoryCache` (5 min). All reference-data cache entries (routes, stations, shapes, schedules, routing graphs) are created with `ReferenceDataCache.EntryOptions`, and admin actions marked `[InvalidatesReferenceData]` plus the GTFS import evict them at once. Tests in `RouteCalculatorServiceTests` cover both paths; a result starting exactly at the requested time means the estimated fallback ran.
- **Transit core** (`Tursib.Transit`, ADR-004): `TransitNetworkBuilder` turns GTFS rows + the day's active services into a `TransitNetwork` (stops, `ShapeGeometry`, `TripPattern` with stop distances in metres along the shape, `ScheduledTrip` with seconds since service-day start, may pass 86 400). The feed has no `shape_dist_traveled`, so stop distances come from projecting stops onto the shape; a DP over every pass of the shape keeps them non-decreasing (loops, out-and-back). Missing shapes are synthesized from stop coordinates (`stops:{patternId}`); problems go to a warnings list, not exceptions. Backend side: `Services/Gtfs/ServiceCalendarQuery` (active service ids, also used by the planner), `Services/Twin/TransitNetworkLoader` (EF → `GtfsSnapshot`), `TransitNetworkProvider` (singleton, last 2 dates, dropped on `ReferenceDataCache.Invalidate()` via its `ChangeToken`), and public `GET /api/twin/network?date=yyyy-MM-dd` (default today in Europe/Bucharest, 404 without service) returning `TransitNetworkDto` (`TransitNetwork.FromDto` rebuilds it).
- **Trip matcher** (`Tursib.Transit/Matching/TripMatcher`, ADR-007): pure, keyed by vehicle id. `Update(VehicleObservation, TransitNetwork, serviceSec)` maps a live position to a GTFS trip and distance along its shape (deterministic score + hysteresis, OneBusAway-style): trusts a declared trip id only if its geometry fits, else infers from schedule/heading/position; keeps the held trip through GPS jitter and drops it only when lost. The backend twin service (stage 3D, see "Digital twin" above) runs it over the Kafka live feed. Accuracy evaluation in `Tursib.Transit.Tests/MatcherAccuracyTests`.
- **Headways and bunching** (ADR-009, stage 4A): `Tursib.Transit/Headways/` is pure. `HeadwayCalculator.Compute` pairs consecutive matched vehicles of the same route/direction on the canonical pattern (`PatternMap` anchors on shared stops) and returns `HeadwaySample`s: distance headway, observed time headway (from the leader's `ITrajectory`), scheduled headway (`ScheduledSecAt`), ratio. `BunchingDetector` classifies (Bunched: ratio < 0.25 or < 150 m; Warning: ratio < 0.5) and turns samples into `BunchingEpisode`s with hysteresis (open after 2 bad evaluations, close after 2 above ratio 0.6; one unordered pair = one episode). `HeadwayStats` gives CV and mean wait E[H²]/(2E[H]). Backend: `TwinService` evaluates every `Twin:BunchingEvaluateEverySec` (10), `BunchingRecorder` persists to `BunchingEvents` (migration `AddBunchingEvents`; DB errors are swallowed), SignalR message `bunching` (+ `closed`) goes to group `route-{id}` (null fields are omitted, so a missing `endedAt` means open). REST: public `GET /api/twin/routes/{id}/headways?directionId=` (empty when the twin is off), Admin `GET /api/bunching/events?from=&to=&routeId=` (unix or ISO, window <= 7 days, default last 24 h, newest first) and `GET /api/bunching/summary?date=`. Off without Kafka. Equal distances pair deterministically by vehicle id. A vehicle silent for more than `Twin:HeadwayMaxAgeSec` (60) leaves headways while `/api/twin/vehicles` still lists it until the 120 s prune, so compare timestamps before calling a missing pair a bug. `BunchingReconciliationService` closes episodes a previous run left open (last history sample of either vehicle, else `StartedAt`; capped at 10 s) and `TwinService.StopAsync` closes the open ones on a graceful shutdown. The observed time headway (and so the ratio rule) comes from the trajectory ring in `TwinService`: one sample per `Twin:TrajectorySampleSeconds` (5), restarted when the vehicle begins a new run (another pattern, or a new trip more than 150 m further back).
- **Observability** (ADR-011, stage 5A): `GET /metrics` (Prometheus, OpenTelemetry) on the backend and on ingestion, meter `Tursib`. Backend instruments live in `Services/Observability/TursibMetrics` (always registered, zeros when the pipeline is off); ingestion's `IngestionMetrics` observes `IngestionStats`. `/metrics` is public and not rate limited: labels must come from a fixed set, never vehicle ids, users, IPs or URLs. `ObservabilityExtensions.SelectStream` is an allow-list, so an instrument on another meter is dropped until added there. Health: `/health/live` (no checks) and `/health/ready` (503 without the database; `consumer` is `degraded` but still 200 while Kafka has no partitions). Render still probes `/api/routes`. Keep OpenTelemetry at 1.20.x while on net9.0.
- Ticket purchase uses `PaymentSimulatorService` (Luhn check, special test card numbers trigger declines); no real payment provider.
- Database: PostgreSQL hosted on Supabase (Npgsql provider). All data access is LINQ (no raw SQL), so the InMemory provider works in unit tests. Migrations run on startup. Locally, put the connection string in user-secrets (`dotnet user-secrets set "ConnectionStrings:DefaultConnection" "..." --project TursibBackend`, Development only) or use a local Postgres (`appsettings.Development.json` points at `Host=localhost;Database=tursib_dev`); production reads `ConnectionStrings__DefaultConnection` on Render. Use the Supabase **Session pooler** host (IPv4); the direct host is IPv6-only.
- Maintenance CLI (runs after migrations, then exits): `dotnet run -- copy-from-sqlite <TursibDb.db>` copies the old SQLite database into an empty target; `dotnet run -- import-gtfs <folder>` re-imports a GTFS feed in one transaction. Both reset Postgres identity sequences after inserting explicit ids.
- Postgres integration tests (`PostgresIntegrationTests`) run only when `TEST_POSTGRES_CONNECTION` is set; CI provides a Postgres service.
- The official feed is at https://tursib.ro/trasee/gtfs (redirects to the current `tursib.gtfs_*.zip`). Active services for a date = `calendar.txt` weekdays in range, minus `calendar_dates.txt` removals, plus additions (`RouteCalculatorService.GetActiveServiceIdsAsync`; in Development `GET /api/debug/services?date=yyyy-MM-dd` shows them). Production (Supabase) has no calendar yet, so it still falls back to estimates until the feed is imported there.
- When importing locally, override `ConnectionStrings__DefaultConnection`: the Development user-secrets point at Supabase production.

## Live bus data flow

Two paths, chosen per environment (see `docs/architecture/stage2-event-pipeline.md` and ADR-001/002):

- **Event pipeline (local, `docker compose --profile events`)**: `BusSimulator` with `PUBLISH_TARGETS=mqtt` publishes each bus on `tursib/vehicles/{routeId}/{vehicleId}/position` to Mosquitto. `TursibIngestion` validates and writes to Kafka topic `vehicle-positions` (key = vehicle id; rejects go to `vehicle-positions-dlq`). The backend consumes it only when `Kafka__BootstrapServers` is set (local: `localhost:19092`). It keeps `LiveVehicleState`, pushes batches over SignalR `/hubs/vehicles` (`snapshot`/`positions`/`removed`), samples history into `VehiclePositionHistory` (1 row/vehicle/5 s, 3-day retention) and serves GTFS-RT at `/gtfs-rt/vehicle-positions` (`?format=json`).
- **Firebase (production on Render/Vercel)**: the simulator `PUT`s every ~0.5 s to `bus_locations/route_{routeId}_bus_{index}`. Entries not starting with `route_` are legacy and ignored. Without Kafka config the hub is not mapped (404).

- **Digital twin (backend, stage 3D, ADR-008)**: when Kafka is configured, `VehiclePositionConsumer` also feeds each fresh position into `TwinQueue` (bounded, DropOldest). `TwinService` (`Services/Twin/`) is the single reader: every `Twin:EvaluateEverySec` (default 2) it loads the day's `TransitNetwork`, runs one shared `TripMatcher` (so the non-thread-safe matcher is only touched there), and keeps `NetworkState` (a `VehicleTwin` per vehicle = position + `TripMatch?` + trajectory ring). It pushes changed vehicles to per-route SignalR groups (`route-{id}`, message `twin`; clients call `WatchRoute`/`UnwatchRoute`) and prunes stale vehicles. `NetworkState` is registered **always** (like `LiveVehicleState`), the queue/service only when the pipeline is on and `Twin:Enabled` (default true), so production (no Kafka) is unaffected: REST returns empty, the hub is 404, as today. It enriches GTFS-RT (`trip_id` + `start_date` on `/gtfs-rt/vehicle-positions`, a `TripUpdates` feed at `/gtfs-rt/trip-updates`) and serves read-only REST: `GET /api/twin/vehicles?routeId=`, `/api/twin/stops/{stopId}/predictions`, `/api/twin/routes/{routeId}/trajectories` (time–distance data for the stage-4D Marey chart). `Twin:ClockOffsetMinutes` shifts the shared `ServiceClock` (same meaning as the simulator's `SIM_CLOCK_OFFSET_MIN`). See `docs/architecture/stage3-digital-twin.md`.

The frontend store `stores/liveBuses.ts` starts on Firebase immediately and switches to SignalR as soon as the hub sends data (falls back if the hub closes). `VITE_LIVE_SOURCE=firebase` disables the SignalR attempt. The .NET Dockerfiles build from the **repo root** (they share `Tursib.Contracts`; the backend and the simulator also `Tursib.Transit`); Render's Docker context must be `.`.

### Simulation (schedule mode)

`BusSimulator` has two modes (`SIM_MODE`, default `legacy`). **Legacy** is the old waypoint walk straight to Firebase (unchanged, so Render keeps working). **`SIM_MODE=schedule`** drives the deterministic engine in `Tursib.Transit/Simulation/` (`SimulationEngine`): it loads the twin network (`GET {BACKEND_URL}/api/twin/network?date=`, or a local `NETWORK_FILE` JSON), runs one vehicle per real GTFS trip, and publishes `VehiclePosition`s carrying `TripId`, direction, next stop and km/h through the same `IPositionPublisher` list (`PUBLISH_TARGETS`). This is both a realistic live feed and the ground truth for the stage-3C trip matcher. Env: `SIM_ROUTES` (comma-separated ids, default all), `SIM_SEND_TRIP_ID` (default true), `SIM_CLOCK_OFFSET_MIN` (int, shifts the sim clock — for night demos; the backend twin reads the same value as `Twin:ClockOffsetMinutes`), `SIM_SEED`. The engine is pure and deterministic: every random draw is keyed by (seed, tripId, stopIndex, kind) so runs are reproducible and stage-4 holding experiments are paired (common random numbers). Dwell is headway-dependent, so bus bunching emerges; no holding is applied unless an `IHoldingPolicy` (stage 4, `Tursib.Transit/Control/`) is passed. Accelerated/experiment runs stay in-process (`SimulationEngine.RunToEnd` → `SimulationResult`), never through Kafka — the ingestion validator rejects non-fresh timestamps. See `docs/adr/006-simulation-engine.md`. `VehiclePosition.TripId` is optional (schema v1, ignored by older consumers); the validator rejects a `TripId` over 64 chars (`invalid_trip_id`).

### Holding control and experiments (stage 4B, ADR-010)

`Tursib.Transit/Control/` has `ThresholdHoldingPolicy(alpha=0.8,max=120)`, `DaganzoHoldingPolicy(slack=60,alpha=0.6,max=180)` and `DefaultControlStopSelector` (first stop + the stops nearest 1/3 and 2/3 of the pattern). `SimulationEngine(net, sc, opt, policy, selector)` decides a hold when boarding ends at a control stop (also at the first stop, which delays the dispatch) from its own exact headways (`HoldingContext`: forward/backward/scheduled headway, delay) and records it in `StopEvent.HoldSec`/`HoldRecord`. All random draws stay keyed by (seed, trip, stop, kind), so policies are compared on identical draws (common random numbers); `DelayInjection` at stop index 0 now has an effect. `Tursib.Transit/Experiments/` holds `MetricsCalculator` (headway CV, E[H²]/2E[H] wait, excess wait, bunching episodes = departure headway < 0.25× scheduled with consecutive stops of one pair counted once, hold, trip time), `MeanCi` (t quantiles below n=30, 1.96 from 30), `ExperimentRunner.Run` (per-policy summaries over seeds, paired differences to the first policy), `ExperimentReport` (Markdown/CSV) and `SyntheticNetwork.Line`. CLI (branches in `Main` before the health server and publishers): `dotnet run --project BusSimulator -- experiment --network <file|http base|synthetic[:stops[:headwaySec]]> --route N --from 07:00 --to 10:00 --seeds 30 [--perturb delay:<tripId>@<stopIdx>:180] [--demand 1.5] [--policies none,threshold,daganzo] [--out f.md] [--csv f.csv]`. Only `--network synthetic` has been exercised. Results: `docs/experiments/stage4-holding.md`.

## Frontend architecture

- `views/HomeView.vue` hosts `components/Sidebar.vue` (planner, schedule board, routes list) and `components/MapView.vue` (the map and everything drawn on it). Sidebar emits `routeSelected` / `planSelected`; MapView receives `stations`, `selectedRouteId`, `tripPlan` props and exposes `centerMap`, `invalidateSize`, etc. via `defineExpose`.
- `MapView.vue` is very large and is being split up incrementally. Pure logic already extracted, with tests:
  - `utils/geo.ts` (haversine, bearing, nearest station, trimming a GTFS shape between two stops)
  - `services/osrmService.ts` (public OSRM for walking routes and road fallback) and `services/tripGeometry.ts` (bus segment = GTFS shape trimmed between stops, OSRM fallback)
  - `utils/liveBuses.ts` (parse live data, choose visible buses, station ETAs) and `stores/liveBuses.ts` (one shared, ref-counted subscription: Firebase, upgraded to SignalR when available). MapView, AdminBuses and AdminAnalytics all read from it; never call Firebase `off()` on `bus_locations`, it removes every listener including the map's.
  - `services/valhallaService.ts` (walking directions: Valhalla pedestrian profile, localized instructions, straight-line fallback).
- Live bus markers are **imperative Leaflet markers** in a layer group (not vue-leaflet components) so they can animate with a CSS transform transition; the icon is only rebuilt when its visual signature changes. Route casing (white outline) lives in a custom `casingPane` below the overlay pane, because vue-leaflet does not guarantee layer order.
- Map tiles are OpenStreetMap muted with a CSS filter (`.map-tiles`, inverted in dark mode). CARTO basemaps now require an API key, so they are not used.
- `services/apiService.ts` is the public API client. Its response interceptor runs `normalizeLineColorsDeep` (`utils/lineColors.ts`), which rewrites every `color`/`routeColor` hex to a same-hue variant with ≥4.5:1 contrast against white. The admin client (`services/adminService.ts`, which also holds `authService` and the JWT in localStorage) is deliberately not normalized. Cached color/route lists in localStorage use versioned keys (`routeColors.v2`, `routesList.v2`); bump the key if the cached shape or normalization changes.
- **Dispatcher console** (stage 4D, `/admin/dispatcher`, admin only): `views/AdminDispatcher.vue` with `components/dispatch/{MareyChart,HeadwayTable,BunchingEventsList}.vue`. The Marey chart is plain SVG; its geometry is pure in `utils/marey.ts` (scales, service-day start in Europe/Bucharest, gap splitting, bunched-interval highlighting). Data from `services/dispatchService.ts` (shares the admin axios client and JWT through the exported `adminApi`), polled by `composables/usePolling.ts` (pauses on a hidden tab, never two fetches at once; the interval may be reactive): every 5 s, or every 15 s while the hub is live. `composables/useRouteTwin.ts` opens its own `/hubs/vehicles` connection (separate from `stores/liveBuses.ts`), watches the selected route, watches again after a reconnect and drops messages of another route. It starts only after REST has shown a running twin, so production never requests the hub; without the hub the console just polls and retries after 60 s, doubling to 5 min. REST stays the source of full state: `utils/dispatchLive.ts` (pure) overlays `twin` and `bunching` messages on the last REST answer; a closed episode never reopens. `bunching` is sent only when an episode opens or closes, and headways are not pushed. It reads `/api/twin/routes/{id}/trajectories`, `/headways` and `/api/bunching/events`; a 404 or empty answer shows the "Twin-ul nu rulează" panel, so it is empty in production (no Kafka). `?clockOffsetMin=` aligns the time axis with a `Twin:ClockOffsetMinutes` demo. Checked in the browser against the live local pipeline on 2026-12-22 (all lines, light and dark, phone to desktop width, backend restart).
- Router guards (`router/index.ts`) use `meta.requiresAuth` / `meta.requiresAdmin`; admin routes are lazy-loaded under `/admin`.
- i18n is a hand-rolled dictionary in `composables/useLanguage.ts`: `{ key: { ro, en } }` plus a separate `germanOverrides` map. `t(key, fallback = key, params)` returns the **key itself** when it is missing, so `t('x') || 'default'` never falls back; add the key to the dictionary (and to `germanOverrides`) instead. Duplicate keys break the type-check.
- Dark mode is a `.dark` class on the document (`composables/useDarkMode.ts`), not `prefers-color-scheme`; style dark variants with `.dark`.

## Design system ("Semnal")

The UI is being redesigned to the "Semnal" design (Claude Design canvas: https://claude.ai/artifact/JyzxXR7tRtmG66N9icBptv). Tokens are in `src/assets/main.css` (light + `.dark`): warm paper background, ink text, one cobalt accent (`--accent-primary`), amber `--live`/`--live-soft`/`--live-ink` reserved for live data, Archivo (`--font-display`) for headings, times and line numbers, Public Sans for text, tabular numbers. Old `--gradient-*` tokens resolve to flat colors on purpose.

Conventions used in redesigned components: use the global `.line-pill` (line number on its line color) and `.live-badge` classes; Lucide icons (`lucide-vue-next`) instead of emoji (import Lucide's `Map` as `MapIcon` so it does not shadow the global `Map`); real `<button>`s with `aria-label` for icon-only controls; 44 px minimum touch targets; shared stylesheets for repeated layouts (`assets/trip-panel.css` for trip detail panels, `assets/auth.css` for login/sign-up/admin login). Ticket types and prices live in `constants/ticketCatalog.ts` and must match `TicketsController`. Favorite icons are stored as keys and legacy emoji values are mapped in `utils/favoriteIcons.ts`. Admin table row actions use the shared `assets/admin-actions.css`.

Secondary routes (tickets, settings, favorites, station, …) render inside the `panel-sheet` in `App.vue` over the always-mounted map; `/login`, `/signup`, `/loginadmin` and `/admin/*` are full-page. Some SFCs in this repo put `<script>` before `<template>`; check block order before splicing a file by markers.

## Gotchas

- `vite-plugin-vue-devtools` adds a floating "V" pill at the bottom of the page in dev; it is not part of the app.
- After a Vite hot reload of `MapView.vue` the imperative bus layer can show 0 markers; reload the page before concluding markers are broken.
- On Render's free plan the simulator sleeps, so Firebase positions can be days old; check `bus_locations/<id>/timestamp` before debugging "frozen" buses.
- With podman, the VM clock falls behind after the Mac sleeps, and the containerized ingestion then rejects every position as `future_timestamp` (read the `reason` header in `vehicle-positions-dlq`). Resync with `podman machine ssh "sudo date -u -s @$(date +%s)"` or run `TursibIngestion` on the host.
- `TursibBackend/TursibDb.db` is the old SQLite database (source for `copy-from-sqlite`) and contains real user accounts; it is no longer used by production and should be removed from git.
