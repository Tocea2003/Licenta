# ADR-008: Serviciul de digital twin în backend

- **Stare:** Acceptat
- **Data:** 2026-12-17

## Context
Etapa 3D are nevoie de un *digital twin* care să rănească în timp real: să asculte feed-ul live de
poziții (Kafka, etapa 2), să lege fiecare poziție de o cursă din orar cu `TripMatcher` (ADR-007),
să țină o stare vie a rețelei (vehicule cu cursa potrivită, progresul pe traseu, întârzierea și
predicții per stație) și să o pună la dispoziția hărții, a feed-ului GTFS-RT și a uneltelor de
analiză (graficul Marey din etapa 4D).

Constrângeri:
- **Producția (Render + Vercel) nu are Kafka** și rulează pe Firebase (ADR-002). Twin-ul nu are
  voie să o afecteze: fără Kafka nu trebuie să pornească nimic nou, iar endpoint-urile lui trebuie
  să răspundă gol, nu cu eroare.
- `TripMatcher` **nu e thread-safe** (ține stare per vehicul în dicționare obișnuite). Trebuie
  scris dintr-un singur fir.
- `TransitNetwork` se construiește per zi de serviciu și se reîncarcă la schimbarea zilei sau la
  un import GTFS (ADR-004, `TransitNetworkProvider`).

## Decizie
- **Twin-ul rulează în interiorul backend-ului, nu ca microserviciu nou.** Reîntrebuințează
  `TransitNetworkProvider`, `ServiceClock`, hub-ul SignalR și pipeline-ul Kafka deja existente.
- **Un singur cititor: `TwinQueue` → `TwinService` → `NetworkState`** — același tipar ca istoricul
  de poziții (ADR-003, `HistoryQueue`/`HistoryWriter`). `VehiclePositionConsumer` scrie fiecare
  poziție proaspătă și în `TwinQueue` (canal mărginit, `DropOldest`). `TwinService`
  (`BackgroundService`) e singurul cititor: la fiecare `Twin:EvaluateEverySec` secunde golește
  coada, rulează un `TripMatcher` comun față de rețeaua zilei, actualizează `NetworkState`, trimite
  pe SignalR vehiculele schimbate și curăță vehiculele tăcute. Fiind într-un singur fir, matcher-ul
  e atins doar aici.
- **Grupuri SignalR per linie.** Clientul apelează `WatchRoute(routeId)` / `UnwatchRoute(routeId)`
  pe `VehiclesHub` și primește mesajul `"twin"` cu starea potrivită a vehiculelor acelei linii
  (`TwinVehicleDto`). Mesajele vechi ale hărții (`snapshot`/`positions`/`removed`) rămân neatinse.
- **GTFS-RT îmbogățit.** Când există o potrivire, `TripDescriptor` din `/gtfs-rt/vehicle-positions`
  primește `trip_id`, `start_date` și `ScheduleRelationship=SCHEDULED`; vehiculele nepotrivite
  păstrează doar `route_id` + `direction_id` (comportamentul de dinainte). În plus,
  `/gtfs-rt/trip-updates` publică un feed de `TripUpdate` (cursă, vehicul, întârziere, un
  `StopTimeUpdate` pentru următoarea stație). Ambii constructori de feed sunt puri (fără EF),
  deci testabili pe `InMemory`.
- **REST public, read-only** (gol când twin-ul e oprit): `GET /api/twin/vehicles?routeId=`,
  `GET /api/twin/stops/{stopId}/predictions`, `GET /api/twin/routes/{routeId}/trajectories`
  (date timp–distanță pentru graficul Marey: distanțele stațiilor canonice, traiectoriile reale
  ale vehiculelor și liniile de orar).
- **Pornește doar cu Kafka configurat.** `NetworkState` se înregistrează **întotdeauna** (ca
  `LiveVehicleState`), deci REST/GTFS-RT întorc gol în loc de 500. `TwinQueue` și `TwinService` se
  înregistrează doar din `AddEventPipeline`, când `Kafka:BootstrapServers` e setat **și**
  `Twin:Enabled` (implicit `true`). `Twin:ClockOffsetMinutes` deplasează `ServiceClock` (aceeași
  semnificație ca `SIM_CLOCK_OFFSET_MIN` din simulator) pentru demo-uri nocturne.

## Consecințe
- Producția rămâne pe Firebase, neschimbată: fără Kafka nu există consumator → nu există twin; hub-ul
  nu e mapat (404), iar `/api/twin/vehicles` și `/gtfs-rt/trip-updates` răspund gol.
- `TwinService` buffer-ează pozițiile până la `EvaluateEverySec` (implicit 2 s) înainte de a potrivi;
  acceptabil pentru o hartă live și pentru analiză, și păstrează matcher-ul într-un singur fir.
- O singură instanță de backend ține toată starea în memorie (ca restul pipeline-ului). Scalarea pe
  mai multe instanțe ar cere un backplane SignalR și o stare partajată — în afara scopului etapei.
- `NetworkState` ține o referință la rețeaua zilei curente (setată de `TwinService`), de care depind
  predicțiile și traiectoriile; endpoint-urile acelea reflectă ziua pe care o urmărește twin-ul.
