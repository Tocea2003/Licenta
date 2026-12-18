# Documentația proiectului TURSIB Digital Twin

Index al documentației de inginerie de sistem a proiectului de master „Advanced System Engineering”
(platformă event-driven, digital twin al rețelei Tursib, control al bus bunching-ului). Documentele sunt în
română; termenii tehnici uzuali rămân în engleză. Ultima actualizare: 2026-12-18.

Starea descrisă: ramura `stage3d-twin-backend`. Etapele 4A și 4B sunt implementate pe branch-uri soră
(`stage4a-headways-bunching`, `stage4b-holding-experiments`), încă nemerge-uite; documentele de mai jos le
marchează **(pe branch)**.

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
| 009 **(pe branch `stage4a-headways-bunching`)** | Headway-uri și detecția bus bunching — `docs/adr/009-headways-and-bunching.md` |
| 010 **(pe branch `stage4b-holding-experiments`)** | Politici de holding și experimente offline — `docs/adr/010-holding-control-and-experiments.md` |

ADR-009 și ADR-010 nu sunt linkate ca fișiere pentru că există doar pe branch-urile lor până la merge.

## Plan și rezultate

| Document | Conținut |
|---|---|
| [roadmap.md](roadmap.md) | Planul pe săptămâni până la predare (15 ianuarie 2027), ordinea de tăiere, riscuri |
| `docs/experiments/stage4-holding.md` și `stage4-holding-A.csv` **(pe branch `stage4b-holding-experiments`)** | Rezultatele experimentelor de holding (30 de replicări, IC 95%, diferențe pereche) și seriile brute; apar în `docs/` după merge |

## Ce lipsește încă (planificat)

- Consola dispecerului (graficul Marey, tabelul de headway-uri, lista de bunching; etapa 4D).
- Observabilitate, teste de încărcare și de toleranță la defecte, securizarea MQTT (etapa 5).
- Măsurarea latenței cap-coadă (REQ-N-01), singura țintă centrală încă nemăsurată.

## Convenții

- ID-urile cerințelor (`REQ-F-nn`, `REQ-N-nn`) și ale scenariilor (`QS-nn`) sunt stabile și referite între documente.
- „Țintă, nemăsurată încă” = există o valoare dorită, dar nimic nu a măsurat-o; valorile măsurate citează sursa.
- Linkurile sunt relative la acest folder. `CLAUDE.md` (rădăcina repository-ului) rămâne ghidul pentru agenții de cod
  și este întreținut separat.
