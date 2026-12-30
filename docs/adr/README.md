# Architecture Decision Records

Deciziile de arhitectură ale proiectului TURSIB Digital Twin, în formatul lui Michael Nygard
(context, decizie, consecințe). Un ADR nu se rescrie după ce e acceptat; o decizie nouă îl
înlocuiește și îl marchează „Superseded”.

| Nr. | Titlu | Stare |
|---|---|---|
| [001](001-mqtt-and-kafka-event-pipeline.md) | MQTT pentru dispozitive, Kafka (Redpanda) ca log de evenimente | Acceptat |
| [002](002-signalr-with-firebase-fallback.md) | SignalR pentru harta live, Firebase ca rezervă | Acceptat |
| [003](003-sampled-position-history.md) | Istoric de poziții eșantionat în PostgreSQL | Acceptat |
| [004](004-transit-core.md) | Nucleu de transport (`Tursib.Transit`) ca bibliotecă pură, comună | Acceptat |
| [005](005-external-live-source-thoreb.md) | Sursa reală de poziții live (Thoreb CANDY) ca referință, nu ca feed principal | Acceptat |
| [006](006-simulation-engine.md) | Motor de simulare determinist, în proces, cu numere aleatoare comune | Acceptat |
| [007](007-trip-matching.md) | Trip matching — leagă pozițiile live de cursa planificată (scor + histereză) | Acceptat |
| [008](008-digital-twin-service.md) | Digital twin în backend — coadă cu un singur cititor, grupuri SignalR per linie, GTFS-RT TripUpdates | Acceptat |
| [009](009-headways-and-bunching.md) | Headway-uri și detecția bus bunching (perechi pe pattern-ul canonic, episoade cu histereză) | Acceptat |
| [010](010-holding-control-and-experiments.md) | Politici de holding și experimente offline cu numere aleatoare comune | Acceptat |
| [011](011-observability.md) | Observabilitate — metrici Prometheus (`/metrics`) și endpoint-uri de sănătate | Acceptat |
| [012](012-load-and-resilience-testing.md) | Teste de încărcare și de toleranță la defecte (benchmark-uri cu `RUN_PERF=1`, defecte injectate în bucla twin-ului) | Acceptat |
| [013](013-live-holding-control.md) | Bucla de control live — sfaturi de reținere din twin, trimise prin MQTT | Acceptat |
| [014](014-learned-holding.md) | Politică de holding învățată prin căutare directă, în simulator | Acceptat |
| [015](015-what-if-scenarios.md) | Scenarii „ce-ar fi dacă” ca transformări ale rețelei unei zile | Acceptat |
