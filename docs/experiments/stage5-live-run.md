# Rulare cap-coadă pe brokeri reali (etapa 5)

Rulare locală din 2026-12-22, de la 17:52, pe tot lanțul: `BusSimulator` (`SIM_MODE=schedule`, toate liniile) →
Mosquitto → `TursibIngestion` → Redpanda → backend → SignalR → browser, cu PostgreSQL local. Orarul e cel real
(GTFS Tursib, zi lucrătoare); **pozițiile sunt simulate**.

## Condiții

- Un singur laptop (Apple M5, 10 nuclee, 16 GB), brokerii în containere podman, backendul și simulatorul pe gazdă.
- Mașina era ocupată (load average 6–12: alți agenți, teste și benchmark-uri rulau în paralel).
- Ceasul mașinii virtuale podman era sincronizat cu gazda (diferență 0 s la pornire).

## Rezultate

| Ce | Valoare | Sursa |
|---|---|---|
| Vehicule simultane | 87, toate potrivite cu o cursă (simulatorul trimite `tripId`) | `tursib_twin_vehicles` |
| Debit | ~171 poziții/s | `tursib_ingestion_received_total` |
| Mesaje primite / respinse / aruncate de coada twin-ului | 75 309 / 0 / 0 | contoarele din `/metrics` |
| Poziție → client SignalR (`positions`, n = 4 002, 45 s) | p50 0,63 s; p95 0,63 s; p99 1,13 s; maxim 1,13 s | client Node pe aceeași mașină |
| Poziție → client SignalR (`twin`, n = 396) | p50 1,34 s; p99 1,35 s | același client |
| Vârsta poziției la evaluarea twin-ului | p50 ~1,85 s; p95 ~2,88 s | `tursib_twin_position_age_seconds` |
| Durata unei evaluări a twin-ului | p50 ~8 ms; p95 ~22 ms | `tursib_twin_evaluation_duration_seconds` |

### Cum se citesc latențele

- Latența e „ora recepției minus `timestamp`-ul poziției”. Câmpul `timestamp` are rezoluție de **1 s** (secunde întregi,
  rotunjite în jos), deci valorile sunt o **limită superioară** cu o eroare de până la 1 s, nu o distribuție fină.
- Simulatorul publică în pași ficși, deci probele nu sunt independente ca fază; de aici valorile aproape identice
  pentru p50 și p95.
- Se oprește la primirea mesajului în client. Animația markerului pe hartă (REQ-N-01) nu e inclusă.
- O sondă cu ceas în milisecunde a fost pregătită, dar rularea ei a fost întreruptă; nu are rezultat.

## Comportament verificat

- **Traiectorii și headway în timp** (PR #33): graficul Marey arată liniile reale, iar regula raportului a deschis singură
  un episod pe linia 1 (interval observat 160 s față de 720 s programat).
- **Episod injectat:** un al doilea autobuz publicat lângă un altul, pe linia 12, a fost detectat și salvat ca `bunched`.
- **Oprirea backendului** a închis episoadele deschise (PR #30). După repornire, consola a trecut prin
  „Se reconectează…” și a revenit la „Live” fără reîncărcarea paginii.
- **Prometheus și Grafana:** ambele servicii sunt citite, iar panourile au date. În jurul repornirii, p95 al vârstei
  poziției urcă la ~25 s: backendul procesează pozițiile rămase în Kafka cât a fost oprit.
- **Consola** a fost văzută în browser la lățime de telefon și de desktop, în tema deschisă și închisă.

## Ce nu acoperă

- Mai mult de 87 de vehicule prin brokeri (calculul din proces e măsurat separat, în
  [stage5-load-and-resilience.md](stage5-load-and-resilience.md)), mai mulți clienți SignalR simultan, căderea unui broker.
- Rularea nu e automatizată: e o verificare manuală, nu un test din CI.
