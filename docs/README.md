# Documentația proiectului TURSIB Digital Twin

Index al documentației de inginerie de sistem a proiectului de master „Advanced System Engineering”
(platformă event-driven, digital twin al rețelei Tursib, control al bus bunching-ului). Documentele sunt în
română; termenii tehnici uzuali rămân în engleză. Ultima actualizare: 2026-12-30.

Starea descrisă: `main`, cu etapele 2, 3, 4 (inclusiv bucla de control live 4C, oprită implicit) și 5 integrate.

## Ordine de citire recomandată

1. [requirements.md](requirements.md) — ce trebuie să facă sistemul și de ce.
2. [architecture/c4.md](architecture/c4.md) — cum este alcătuit (context, containere, componente, deployment).
3. [architecture/quality-scenarios.md](architecture/quality-scenarios.md) — cum se verifică calitatea, cu ce dovezi.
4. [traceability.md](traceability.md) — cerință → decizie → cod → test, cu lacunele la vedere.
5. [adr/README.md](adr/README.md) — de ce s-au ales soluțiile.

## Cerințe și trasabilitate

| Document | Conținut |
|---|---|
| [requirements.md](requirements.md) | Părți interesate, cerințe funcționale `REQ-F-nn` și nefuncționale `REQ-N-nn`, cu prioritate (MoSCoW), rațiune și stare |
| [traceability.md](traceability.md) | Matrice cerință → ADR → componente → teste → stare, trasabilitate inversă ADR → cerințe și lista lacunelor |

## Arhitectură

| Document | Conținut |
|---|---|
| [architecture/c4.md](architecture/c4.md) | Model C4 în Mermaid: context, containere, componente (twin din backend, `Tursib.Transit`), deployment local vs. producție |
| [architecture/quality-scenarios.md](architecture/quality-scenarios.md) | Scenarii `QS-01…QS-15` (latență, disponibilitate, integritate, ordine, scalabilitate, securitate, modificabilitate, testabilitate) cu măsura răspunsului și starea verificării |
| [architecture/data-and-interfaces.md](architecture/data-and-interfaces.md) | Catalog de interfețe: MQTT, Kafka, SignalR, REST, GTFS-RT, tabele GTFS și PostgreSQL, configurare; secvența unei poziții cap-coadă |
| [architecture/stage2-event-pipeline.md](architecture/stage2-event-pipeline.md) | Etapa 2: pipeline-ul MQTT → Kafka → backend → SignalR, rulare locală, scenarii de calitate inițiale |
| [architecture/stage3-digital-twin.md](architecture/stage3-digital-twin.md) | Etapa 3D: digital twin-ul din backend (coadă cu un singur cititor, `NetworkState`, surse de citire) |

## Decizii de arhitectură (ADR)

Indexul complet și formatul sunt în [adr/README.md](adr/README.md).

| ADR | Titlu |
|---|---|
| [001](adr/001-mqtt-and-kafka-event-pipeline.md) | MQTT pentru dispozitive, Kafka (Redpanda) ca log de evenimente |
| [002](adr/002-signalr-with-firebase-fallback.md) | SignalR pentru harta live, Firebase ca rezervă |
| [003](adr/003-sampled-position-history.md) | Istoric de poziții eșantionat în PostgreSQL |
| [004](adr/004-transit-core.md) | Nucleu de transport (`Tursib.Transit`) ca bibliotecă pură, comună |
| [005](adr/005-external-live-source-thoreb.md) | Sursa reală de poziții live (Thoreb CANDY) ca referință |
| [006](adr/006-simulation-engine.md) | Motor de simulare determinist, în proces, cu numere aleatoare comune |
| [007](adr/007-trip-matching.md) | Trip matching: scor + histereză |
| [008](adr/008-digital-twin-service.md) | Serviciul de digital twin în backend |
| [009](adr/009-headways-and-bunching.md) | Headway-uri și detecția bus bunching |
| [010](adr/010-holding-control-and-experiments.md) | Politici de holding și experimente offline |
| [011](adr/011-observability.md) | Observabilitate: metrici Prometheus și endpoint-uri de sănătate |
| [012](adr/012-load-and-resilience-testing.md) | Teste de încărcare și de toleranță la defecte |
| [013](adr/013-live-holding-control.md) | Bucla de control live: sfaturi de reținere din twin, prin MQTT |
| [014](adr/014-learned-holding.md) | Politică de holding învățată prin căutare directă |
| [015](adr/015-what-if-scenarios.md) | Scenarii „ce-ar fi dacă” |

## Plan și rezultate

| Document | Conținut |
|---|---|
| [roadmap.md](roadmap.md) | Planul pe săptămâni până la predare (15 ianuarie 2027), ordinea de tăiere, riscuri |
| [experiments/stage4-holding.md](experiments/stage4-holding.md) | Experimentele de holding pe linia sintetică (30 de replicări, IC 95%, diferențe pereche) |
| [experiments/stage4-holding-real-lines.md](experiments/stage4-holding-real-lines.md) | Aceleași experimente pe orarul real al liniilor 1, 2 și 5, cu dependența de cererea presupusă |
| [experiments/stage4-holding-calibrated.md](experiments/stage4-holding-calibrated.md) | Holding cu modelul calibrat pe poziții reale și sensibilitatea la cerere și zgomot; concluziile de folosit în lucrare |
| [experiments/stage4-rl.md](experiments/stage4-rl.md) | Holding învățat prin reinforcement learning, comparat cu regulile clasice pe linii și condiții nevăzute |
| [experiments/stage4-what-if.md](experiments/stage4-what-if.md) | Frecvență schimbată, curse în plus și stradă închisă pe linia 1 |
| [experiments/stage5-load-and-resilience.md](experiments/stage5-load-and-resilience.md) | Durata unui ciclu al twin-ului până la 5 000 de vehicule și testele de defecte |
| [experiments/stage5-live-run.md](experiments/stage5-live-run.md) | Rularea cap-coadă pe brokeri reali: latență, debit, comportament la repornire |
| [experiments/stage5-broker-outage.md](experiments/stage5-broker-outage.md) | Oprirea și repornirea fiecărui broker: pierderi și timp de revenire |

## Ce lipsește încă (planificat)

- Securizarea MQTT (REQ-N-11), obligatorie mai ales cu bucla de control pornită (ADR-013).
- Măsurarea efectului buclei de control live asupra neregularității.
- Pasageri individuali în simulare (cu origine, destinație și alegerea rutei); acum sunt debite pe stație.
- Trasarea distribuită (tracing); există doar metrici și jurnale.
- O măsurare a latenței cap-coadă cu rezoluție sub o secundă.
- Calibrarea cererii de pasageri, de care depinde concluzia experimentelor de holding.

## Convenții

- ID-urile cerințelor (`REQ-F-nn`, `REQ-N-nn`) și ale scenariilor (`QS-nn`) sunt stabile și referite între documente.
- „Țintă, nemăsurată încă” = există o valoare dorită, dar nimic nu a măsurat-o; valorile măsurate citează sursa.
- Linkurile sunt relative la acest folder. `CLAUDE.md` (rădăcina repository-ului) rămâne ghidul pentru agenții de cod
  și este întreținut separat.
