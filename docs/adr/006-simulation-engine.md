# ADR-006: Motor de simulare determinist, în proces, cu numere aleatoare comune

- **Stare:** Acceptat
- **Data:** 2026-12-16

## Context
Etapa 3B are nevoie de un feed live realist care să poarte id-ul cursei (nu doar poziții, ca
simulatorul vechi) și, în plus, de un *ground truth* pe care etapa 3C (trip matcher) și etapa
4 (politici de holding împotriva bus bunching) să se poată sprijini. Cerințe:

- Autobuzele trebuie să se comporte ca în realitate: o cursă întârziată adună mai mulți
  pasageri și rămâne și mai în urmă, astfel încât **bunching-ul să apară de la sine**, fără să
  fie codat explicit.
- Experimentele din etapa 4 compară *aceeași* zi de serviciu cu și fără control. Ca diferența
  de rezultat să vină din politică, nu din noroc diferit, cele două rulări trebuie să vadă
  exact aceleași trageri aleatoare (experimente pereche).
- Simulatorul vechi (mod „legacy", scrie direct în Firebase) trebuie să rămână neschimbat, ca
  deployment-ul de pe Render/Vercel să funcționeze mai departe.
- Validatorul din `TursibIngestion` respinge pozițiile cu timestamp prea vechi sau din viitor
  (`stale_timestamp` / `future_timestamp`, toleranță: până la 5 minute în trecut (`MaxAge`), 30 s în viitor (`MaxClockSkew`)). Deci o rulare
  accelerată sau din altă zi **nu poate** trece prin Kafka — ar fi respinsă.

## Decizie
- **Motor în bibliotecă pură.** `Tursib.Transit/Simulation/SimulationEngine` rulează peste
  `TransitNetwork` (același model al rețelei folosit de backend și de matcher), fără EF și fără
  IO. O cursă programată = un vehicul. Între două stații vehiculul se mișcă pe shape-ul GTFS
  (`ShapeGeometry.PointAt`/`BearingAt`) în timp = `max(timp programat, distanță/viteză maximă)`
  înmulțit cu un zgomot log-normal (medie 1, cv configurabil). Timpul de mers este plafonat
  astfel încât viteza să nu depășească free-flow-ul (14 m/s ≈ 50 km/h), bine sub limita de 120
  km/h a validatorului.
- **Dwell dependent de headway (de aici bunching-ul).** La fiecare stație dwell =
  `DwellBaseSec + BoardSecPerPax · Poisson(λ·h)`, unde `h` = secundele de la plecarea
  precedentă din *aceeași* stație pe aceeași (rută, direcție), iar `λ` = rata de sosire a
  pasagerilor. Un autobuz întârziat prinde un `h` mare → mai mulți pasageri → dwell mai lung →
  întârzie și mai mult; urmăritorul prinde un `h` mic → mai puțini pasageri → recuperează. Este
  mecanismul clasic care produce bunching fără să-l programăm. Primul autobuz al zilei pe o
  stație folosește headway-ul programat (mediana intervalelor) sau o valoare implicită.
- **Numere aleatoare comune (common random numbers).** Nu există un singur `Random` global;
  fiecare valoare stochastică se trage dintr-un flux (`SimRandom`, splitmix64 → uniform,
  Box–Muller pentru normal, Knuth/aproximare normală pentru Poisson) *reproduct* dintr-un hash
  stabil al `(Seed, tripId, stopIndex, kind)`. Astfel două rulări cu aceeași sămânță, sau două
  politici de holding pe aceeași sămânță, văd aceleași trageri — exact ce cer experimentele
  pereche din etapa 4.
- **Holding separat, gol acum.** `IHoldingPolicy`/`IControlStopSelector` (în
  `Tursib.Transit/Control/`) sunt interfețe minime; implicit `NoControlPolicy` ține 0 secunde.
  Motorul acceptă politică `null` și se comportă ca fără control. Politicile reale vin în etapa
  4. `ApplyHold` permite și forțarea unui hold din afară.
- **Id-uri de vehicul reutilizate.** `VehicleIdPool` dă id-uri `route_{routeId}_bus_{k}`
  (prefixul `route_` e obligatoriu pentru frontend și pentru cheile Firebase), refolosind cel
  mai mic index liber per rută: o rută cu multe curse într-o zi folosește doar atâtea id-uri
  câte autobuze sunt simultan pe traseu.
- **Mod „schedule" în simulator.** `BusSimulator` cu `SIM_MODE=schedule` încarcă rețeaua twin
  (din `GET {BACKEND_URL}/api/twin/network?date=` sau din `NETWORK_FILE`, prin
  `TransitNetworkDto.FromDto`), construiește un scenariu pentru `SIM_ROUTES` (implicit toate
  rutele) în ziua de serviciu curentă, rulează motorul în timp real (cadența veche ~0,5 s) și
  publică fiecare `SimVehicleState` ca `VehiclePosition` (cu `TripId`, `DirectionId`,
  `NextStationId`, status, viteză în km/h) prin aceiași `IPositionPublisher` (Firebase/MQTT).
  Modul implicit rămâne `legacy`, neschimbat.
- **Rulările accelerate/experiment rămân în proces.** Pentru că validatorul respinge
  timestamp-urile nefresh, Kafka poate transporta doar timp real. Deci simularea rapidă a unei
  zile și experimentele etapei 4 produc `SimulationResult` (StopEvents, traiectorii per cursă,
  holds) în memorie, nu prin pipeline-ul de evenimente.
- **Contract:** `VehiclePosition` capătă `TripId` opțional (`SchemaVersion` rămâne 1; câmpurile
  necunoscute sunt ignorate la deserializare). Validatorul respinge un `TripId` mai lung de 64
  de caractere cu motivul `invalid_trip_id`.

## Consecințe
- (+) Un singur motor de dinamică pentru feed-ul live, pentru ground truth-ul matcher-ului și
  pentru experimentele de control; testabil fără bază de date și fără broker.
- (+) Reproductibilitate exactă (aceeași sămânță ⇒ aceleași `StopEvents`) și experimente
  pereche corecte prin numere aleatoare comune.
- (+) Bunching-ul emerge din dwell-ul dependent de headway, deci etapa 4 are ce controla.
- (+) Feed-ul „schedule" poartă `TripId`, deci etapa 3C poate evalua matcher-ul față de
  adevărul cunoscut.
- (−) `RunToEnd` eșantionează o traiectorie per vehicul la fiecare tick și procesează
  evenimentele scanând liniar vehiculele; pe toată rețeaua, pe o zi întreagă, este costisitor.
  Pentru rularea live (`Step` în timp real) nu contează; pentru experimente mari s-ar putea
  înlocui scanarea cu o coadă de priorități.
- (−) Modul „schedule" pornește cu o fereastră de „încălzire" de o oră: cursele plecate cu mai
  mult de o oră în urmă nu apar imediat. E suficient pentru majoritatea traseelor; `SIM_CLOCK_OFFSET_MIN`
  ajută la demo-urile de noapte.

## Completare 2026-12-23: întârzierea la plecarea de la capăt

Validarea pe poziții reale a arătat că un motor care pleacă la secundă produce mult mai puțin bunching decât
realitatea. `SimulationOptions.TerminalDelayMedianSec`/`TerminalDelaySigma`/`TerminalDelayMaxSec` adaugă o întârziere
log-normală la prima stație, trasă pe (sămânță, cursă), ca politicile să rămână comparate pe aceleași trageri. Cu ea,
un autobuz ia pasagerii sosiți de la plecarea celui din față până la propria plecare. Oprită implicit: fără ea
rezultatele sunt cele de înainte.
