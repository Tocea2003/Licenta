# ADR-005: Sursa reală de poziții live (Thoreb CANDY) ca referință, nu ca feed principal

- **Stare:** Acceptat
- **Data:** 2026-12-16

## Context
La sugestia coordonatorului s-a verificat dacă pozițiile autobuzelor afișate public de
Tursib pot fi folosite ca sursă reală pentru digital twin (sau măcar pentru validarea
simulatorului și a feed-ului GTFS-Realtime), ca să fie mai credibil decât unul bazat exclusiv
pe date simulate.

Constatări (obținute inspectând paginile și bundle-ul JS, fără a folosi credențiale):
- **`tursib.ro` nu are poziții live.** Hărțile de traseu (`/traseu/{n}/itinerar`) desenează
  doar geometria liniei cu Google Maps; contorul „162 Autobuze” e un număr static.
- Pozițiile reale sunt în aplicația **SibiuBus** și în vizualizatorul „Planificare călătorie”,
  care este un sistem al furnizorului **Thoreb** (produs „CANDY”):
  `https://ro-sibiu-pia-2.thoreb.com/InfoThorebWeb/`.
- API-ul live: baza `https://ro-sibiu-pia-2.thoreb.com:9090/api`, endpoint-uri
  `get_all_vehicles`, `get_all_vehicles_ids`, `get_all_stops`, `get_vehicle_bearing`,
  `get_next_vehicle_arrival` ș.a.
- **Transport = polling**, nu push: clientul reinterochează `get_all_vehicles` la ~1 s
  (`setInterval`). Nu există WebSocket/SSE.
- **Acces restricționat:** un `fetch` simplu răspunde `401 {"error":"Not authorized!"}`.
  Clientul trimite `username`/`password` în headere (chei ascunse în bundle), iar corpul JSON
  este **criptat AES** (CryptoJS). Nu are antet CORS. Este, așadar, un API privat al
  furnizorului, nu un feed deschis.

## Decizie
- Nu consumăm API-ul Thoreb cu credențialele înglobate în client: ar însemna ocolirea unui
  control de acces al unui terț. Folosirea lui legitimă ar necesita acordul Tursib/Thoreb.
- Sursa reală Thoreb se tratează ca **referință / validare**, nu ca feed principal. Coloana
  vertebrală a platformei rămâne pipeline-ul nostru **push**: `BusSimulator` → MQTT → Kafka →
  backend → SignalR + GTFS-Realtime (ADR-001, ADR-002), eșantionat la ~500 ms.
- Dacă se obține acces, un adaptor mic poate face polling la Thoreb și poate republica
  pozițiile pe MQTT (`tursib/vehicles/...`), astfel încât digital twin-ul să ruleze pe
  poziții reale fără a schimba restul arhitecturii. Până atunci, twin-ul rulează pe poziții
  simulate (ADR-004, etapa 3B) plus GTFS-RT.

## Consecințe
- **Argument de poziționare pentru lucrare:** sistemul existent al orașului este **polling**
  (~1 Hz, per client); contribuția noastră este o platformă **event-driven, push**, cu un
  singur flux partajat și istoric eșantionat. Exact problema „apelează prea des” pe care o
  rezolvăm.
- Nicio dependență operațională de un terț: dacă Thoreb pică sau refuză accesul, twin-ul merge
  mai departe pe simulator.
- Riscul etic/legal de a extrage date dintr-un API privat este evitat prin decizia de mai sus.
- Dacă se dorește integrarea reală, adaptorul de polling → MQTT devine un increment separat și
  trebuie precedat de acordul scris al Tursib/Thoreb.
