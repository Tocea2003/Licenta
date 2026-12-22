# ADR-011: Observabilitate — metrici Prometheus și endpoint-uri de sănătate

- **Stare:** Acceptat
- **Data:** 2026-12-22

## Context
Pipeline-ul (MQTT → ingestie → Kafka → backend, ADR-001) și twin-ul (ADR-008) au mai multe locuri în
care datele se pot pierde sau întârzia fără nicio eroare vizibilă: `TwinQueue` aruncă pozițiile vechi
când e plină, mesajele invalide ajung în DLQ, iar o buclă de evaluare lentă se vede doar ca o hartă
„în urmă”. Până acum aveam doar loguri și contoarele din `/health` al ingestiei. Etapa 5 cere cifre:
câte poziții trec, câte se pierd, cât de vechi sunt când ajung în twin și cât durează o evaluare.

Constrângeri: unelte gratuite și ușoare; producția (Render, fără Kafka) nu are voie să fie afectată;
backend-ul e public, deci și `/metrics` este.

## Decizie
### Instrumentare
- Instrumentele sunt `System.Diagnostics.Metrics`, pe un `Meter` numit `Tursib`, creat prin
  `IMeterFactory`. În backend stau într-un singur loc, `Services/Observability/TursibMetrics`; în
  ingestie, `IngestionMetrics` citește contoarele existente din `IngestionStats`.
- Expunerea se face cu **OpenTelemetry** și exporterul Prometheus pentru ASP.NET Core, la
  `GET /metrics`, pe portul HTTP existent al fiecărui serviciu. Versiunea e **1.20.x**, ultima care
  suportă net9.0 (de la 1.21 exporterul cere .NET 10). Exporterul are doar versiuni *beta*; alternativa
  era un format scris de mână peste `MeterListener`, adică mai mult cod propriu de întreținut.
- Totalurile și gauge-urile sunt instrumente *observabile* peste câmpuri din memorie: apar cu **0** de
  la prima citire, și cu pipeline-ul oprit. Cele două histograme apar după prima măsurătoare.

### Catalogul de metrici: backend
| Nume | Tip | Unitate | Semnificație |
|---|---|---|---|
| `tursib_positions_consumed_total` | counter | poziții | Poziții valide citite din Kafka (inclusiv cele mai vechi decât ultima cunoscută, care apoi se ignoră) |
| `tursib_twin_queue_dropped_total` | counter | poziții | Poziții aruncate pentru că `TwinQueue` era plină |
| `tursib_twin_evaluation_duration_seconds` | histogram | s | Durata unui tick al twin-ului: potrivire, trimitere SignalR, evaluarea bunching-ului |
| `tursib_twin_position_age_seconds` | histogram | s | Acum − timestamp-ul poziției, când twin-ul o evaluează |
| `tursib_twin_vehicles{state}` | gauge | vehicule | Vehicule în twin: `matched` sau `unmatched` |
| `tursib_signalr_messages_total{type}` | counter | mesaje | Trimiteri SignalR: `positions`, `twin`, `bunching` |
| `tursib_history_rows_written_total` | counter | rânduri | Rânduri salvate în `VehiclePositionHistory` |
| `tursib_bunching_episodes_opened_total` | counter | episoade | Episoade de bunching deschise |
| `tursib_bunching_episodes_closed_total` | counter | episoade | Episoade de bunching închise |
| `tursib_bunching_episodes_open` | gauge | episoade | Episoade deschise acum |
| `http_server_request_duration_seconds{http_request_method, http_route, http_response_status_code}` | histogram | s | Cereri HTTP, pe șablonul rutei |
| `dotnet_*` | diverse | | Runtime .NET: memorie, GC, CPU, thread pool, excepții |

### Catalogul de metrici: ingestie
| Nume | Tip | Unitate | Semnificație |
|---|---|---|---|
| `tursib_ingestion_received_total` | counter | mesaje | Mesaje MQTT primite |
| `tursib_ingestion_accepted_total` | counter | mesaje | Mesaje care au trecut de validare |
| `tursib_ingestion_rejected_total{reason}` | counter | mesaje | Mesaje trimise în DLQ, pe motiv (cele 12 motive din `PositionValidator`) |
| `tursib_ingestion_produce_errors_total` | counter | erori | Livrări eșuate către Kafka |
| `dotnet_*` | diverse | | Runtime .NET |

### Cum se citesc
- **Vârsta poziției** e semnalul real de latență cap la cap (vehicul → MQTT → Kafka → twin), dar
  timestamp-ul are rezoluție de **1 s**: valoarea e supraestimată cu până la 1 s. Include și
  așteptarea în coadă până la următorul tick (`Twin:EvaluateEverySec`, implicit 2 s). Presupune
  ceasuri sincronizate; un vehicul cu ceasul înainte contează ca 0.
- **Mesajele SignalR** numără trimiterile, nu livrările: un broadcast e 1 indiferent de numărul de
  clienți. `snapshot` și `removed` nu sunt numărate.
- Contoarele pornesc de la 0 la fiecare restart; se citesc cu `rate()` sau `increase()`.

### `/metrics` e public
- Fără autentificare și fără rate limiting: Prometheus citește des, de la o singură adresă. Exporterul
  păstrează răspunsul 300 ms, deci citirile dese nu repetă colectarea.
- Etichetele au doar valori dintr-o mulțime fixă. **Nu se pun niciodată** id-uri de vehicul, utilizatori,
  IP-uri sau URL-uri. Rutele HTTP apar ca șablon (`api/Routes/{id}`), iar cererile către pagini
  inexistente nu au rută. Lista de instrumente expuse e explicită (`SelectStream`): celelalte metrici
  ASP.NET Core (Kestrel, conexiuni) sunt oprite, iar schema cererii e scoasă, fiindcă poate veni dintr-un
  antet trimis de client.
- Se văd totuși public volumul de trafic, șabloanele rutelor și consumul de memorie. Le considerăm
  nesensibile (codul e public); dacă se schimbă asta, endpoint-ul se poate restrânge la rețeaua internă.

### Sănătate (backend)
- `GET /health/live`: procesul răspunde. Nu verifică nimic altceva, ca o cădere a bazei de date să nu
  ducă la restarturi inutile.
- `GET /health/ready`: **503** dacă baza de date nu răspunde (limită de 5 s) sau migrările nu sunt încă
  aplicate. Cu Kafka configurat apare
  și `consumer`: `degraded`, dar tot **200**, cât timp consumatorul nu are partiții. Orarul și
  planificarea merg și fără Kafka, iar harta revine pe Firebase (ADR-002), deci pierderea broker-ului nu
  scoate API-ul din uz. Răspunsul conține doar stări, fără mesaje de eroare. Endpoint-ul interoghează
  baza de date, deci păstrează limita generală de cereri per IP.
- Render verifică `/health/live` (`render.yaml`). Înainte verifica `/api/routes`, care cere baza de date:
  cu proiectul Supabase în pauză, orice deploy era marcat nesănătos. Prețul: și o migrare stricată apare
  sănătoasă, deci după un deploy se verifică `/health/ready`. `/health` al ingestiei rămâne la fel.
- API-ul pornește și fără bază de date: migrările și contul de admin se reîncearcă în fundal, iar cererile
  `/api` primesc **503** (`error: database_unavailable`) până reușesc.

### Local
```bash
docker compose --profile events --profile observability up -d
```
Prometheus (http://localhost:9090) citește la 5 s backend-ul de pe portul 5022 al gazdei, pornit cu
`dotnet run` sau din compose, și ingestia din rețeaua Docker. Grafana (http://localhost:3000) pornește
cu dashboard-ul „TURSIB: pipeline și digital twin”, fără login, doar pentru citire. Ambele ascultă doar pe
`127.0.0.1`. Fără containere: `curl localhost:5022/metrics`. Pe Linux, `dotnet run` ascultă pe loopback și nu
e vizibil din container; acolo se folosește backend-ul din compose.

## Ce lăsăm deliberat în afară
- **Tracing distribuit** (Jaeger, Tempo): ar cere propagarea contextului prin MQTT și Kafka și încă un
  serviciu; vârsta poziției răspunde deja la întrebarea despre latență. OpenTelemetry permite adăugarea lui
  mai târziu.
- **Alerte** (Alertmanager): nu există cineva de gardă; dashboard-ul ajunge pentru demo și măsurători.
- **Prometheus în producție**: Render doar expune `/metrics`, nimeni nu îl citește încă.
- **Metrici în simulator** și lag-ul consumatorului Kafka (vizibil în Redpanda Console).

## Consecințe
- Pierderile și întârzierile devin vizibile și măsurabile, iar scenariile de calitate pot cita cifre.
- Un serviciu nou de fundal își adaugă instrumentul în `TursibMetrics`; un instrument de pe alt `Meter`
  nu apare până nu e adăugat în `SelectStream`.
- Trecerea la .NET 10 permite și actualizarea OpenTelemetry peste 1.20.
- Valorile sunt per proces; la mai multe instanțe se însumează în Prometheus.
