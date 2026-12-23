# ADR-013: Bucla de control live — sfaturi de reținere din twin, trimise prin MQTT

- **Stare:** Acceptat
- **Data:** 2026-12-23

## Context
Etapa 4B a evaluat politicile de holding offline, în proces (ADR-010): motorul decide cu intervalele
lui exacte. Etapa 4C închide bucla pe fluxul live: twin-ul din backend (ADR-008) observă flota,
decide cine să mai aștepte la o stație de control și autobuzul simulat chiar așteaptă. Constrângeri:

- Aceleași politici și aceleași stații de control ca în experimente, altfel rezultatele offline nu
  mai spun nimic despre bucla live.
- Twin-ul vede altceva decât motorul: intervale observate din traiectorii (ADR-009), cu întârzierea
  lanțului MQTT → Kafka → twin (1–3 s), iar timpul de oprire într-o stație este de ordinul a 6–40 s.
- Comenzile schimbă comportamentul flotei, deci controlul trebuie să fie oprit implicit și să nu
  existe deloc în producție (fără Kafka și fără broker).
- Experimentele offline trebuie să rămână reproductibile bit cu bit.

## Decizie
- **Decizia este pură, în `Tursib.Transit/Control/`.** `LiveHoldingAdvisor.Decide` primește rețeaua,
  vehiculele potrivite, headway-urile calculate de twin, politica și stațiile de control și întoarce
  cel mult o decizie pe vizită (vehicul, cursă, stație). `HoldAdviceBook` ține viața unui sfat.
  Politica se alege prin configurare (`threshold` sau `daganzo`, cu parametrii din ADR-010).
- **Se decide înainte de stație.** Un vehicul este evaluat când ajunge la cel mult
  `Control:DecisionDistanceM` (200 m, adică zeci de secunde) de o stație de control, prima dată când
  i se cunoaște headway-ul. O decizie „fără reținere” se ține minte la fel: nu se reevaluează.
- **Intervalul folosit** este headway-ul în timp observat față de cel din față (timpul de când liderul
  era unde e urmăritorul), minus reținerea deja sfătuită liderului la acea stație, ca să corespundă
  cu „de cât timp a plecat cel din față” din motor. Ținta este intervalul din orar al perechii.
- **Contract MQTT în `Tursib.Contracts`.** Backend-ul publică `HoldCommand` pe
  `tursib/vehicles/{routeId}/{vehicleId}/command` (QoS 1, fără `retain`), iar vehiculul răspunde cu
  `HoldCommandAck` (`applied` sau `rejected` cu motiv) pe `…/command/ack`. Comanda are `commandId`
  (redelivrările se ignoră) și `expiresAt` (`Control:CommandTtlSec`, 180 s).
- **Motorul primește rețineri din afară.** `SimulationEngine.RequestHold` aplică pe loc reținerea unui
  vehicul care stă în stație sau o păstrează până la sosire. `HoldCommandExecutor` (pur) face restul:
  idempotență, expirare, limita de 600 s, motivele de respingere. Fără apeluri, motorul se comportă
  exact ca înainte, iar o reținere cerută din afară produce aceeași rulare ca aceeași reținere
  decisă de o politică în motor (ambele verificate în teste).
- **Stările:** `sent` → `applied` sau `expired` (respinsă de vehicul, fără răspuns în 180 + 10 s, sau
  netrimisă). Un `applied` întârziat corectează un sfat expirat doar prin timeout.
- **Consola.** `GET /api/control/advice` (Admin, doar citire) întoarce `enabled`, politica și
  sfaturile; fiecare schimbare de stare pleacă și ca mesaj SignalR `control` în grupul liniei
  (ca `bunching`). Nu există endpoint care să pornească sau să regleze controlul: doar configurarea.
- **Oprit implicit.** `Control:Enabled=false`. Serviciile se înregistrează numai cu Kafka, twin și
  `Control:Enabled`; `ControlState` există mereu, deci endpoint-ul răspunde „oprit” în loc de eroare.
  Un nume de politică greșit oprește pornirea. Metrici: `tursib.control.commands{state}` cu trei
  valori fixe.

## Consecințe
- (+) Aceeași politică rulează offline și live, iar decizia se testează fără broker; bucla întreagă
  (motor → matcher → coordonator → executor) rulează într-un test în proces.
- (+) Producția nu se schimbă: fără Kafka nu există nimic din buclă, iar simulatorul din modul
  `legacy` nu ascultă comenzi.
- (−) Intervalul live este o aproximare a celui din motor (măsurat la poziția urmăritorului, cu
  eșantioane de traiectorie la 5 s). Efectul buclei live asupra neregularității **nu a fost măsurat**;
  cifrele din etapa 4B nu se transferă automat.
- (−) Nu există reținere la prima stație (dispecerizare): live, un vehicul are pereche abia după ce a
  plecat din capăt. Experimentele offline rețin și acolo.
- (−) Primul autobuz, sau cel al cărui lider a ajuns deja la capăt, nu primește sfat.
- (−) Sfaturile sunt ținute în memorie (ultimele 500), nu în baza de date: repornirea le șterge.
- (−) **Securitate:** Mosquitto este anonim și fără TLS (REQ-N-11). Cu controlul pornit, cine ajunge la
  portul 1883 poate trimite comenzi sau răspunsuri false. Efectul e limitat (flotă simulată, reținere
  de cel mult 600 s), dar autentificarea, ACL-urile pe topic și TLS sunt obligatorii înainte de orice
  vehicul real.
- (−) O singură instanță de backend decide (ca restul twin-ului, ADR-008).
