# Cerințe — TURSIB Digital Twin

Document de inginerie de sistem (etapa 1). Descrie contextul, părțile interesate și cerințele
platformei de urmărire în timp real și control al bus bunching-ului pentru transportul public din
Sibiu. Ultima actualizare: 2026-12-30.

Documentele înrudite: [traceability.md](traceability.md) (cerință → ADR → cod → test),
[architecture/quality-scenarios.md](architecture/quality-scenarios.md) (scenarii de calitate),
[architecture/c4.md](architecture/c4.md) (arhitectură), [architecture/data-and-interfaces.md](architecture/data-and-interfaces.md)
(interfețe), [adr/README.md](adr/README.md) (decizii) și [roadmap.md](roadmap.md) (plan).

## 1. Context și scop

Transportul public din Sibiu este operat de **Tursib**. Operatorul publică un feed **GTFS** static
(orare, trasee, stații), dar pozițiile live ale autobuzelor sunt într-un sistem privat al furnizorului
Thoreb (ADR-005), interogat prin polling (~1 Hz per client) și protejat prin autentificare și criptare.
Proiectul pornește ca lucrare de licență (aplicație de urmărire și planificare) și este extins ca
proiect de master „Advanced System Engineering” într-o platformă **event-driven** cu **digital twin**
al rețelei și **control al bus bunching-ului** (autobuze care circulă în convoi pe aceeași linie).

Scopul sistemului:

1. să arate pasagerilor autobuzele în timp real și să le planifice călătoria pe orarul real;
2. să ingereze pozițiile ca flux de evenimente validat, reluabil și consumabil de mai mulți consumatori;
3. să țină un *twin* al rețelei: fiecare vehicul legat de cursa lui din orar, cu întârziere și predicții;
4. să măsoare bus bunching-ul și să evalueze, prin experimente reproductibile, politici de holding.

Datele live din prezent sunt **simulate** (`BusSimulator`), nu de la vehicule reale; sursa reală Thoreb
este doar referință (ADR-005). Toate afirmațiile despre performanță de mai jos se referă la sistemul
simulat.

## 2. Părți interesate (stakeholders)

| Parte interesată | Interes / nevoie | Cerințe principale |
|---|---|---|
| **Pasageri din Sibiu** | Să vadă unde e autobuzul, când ajunge, cum ajung dintr-un punct în altul | REQ-F-01…F-07, F-23, REQ-N-01, N-02, N-23 |
| **Dispeceri / operator (Tursib)** | Să vadă unde apar convoaiele și cât de neregulate sunt intervalele; să evalueze politici de holding | REQ-F-18…F-22, F-26, REQ-N-13 |
| **Administratori ai aplicației** | Să gestioneze linii, stații, utilizatori, importul GTFS; să vadă statistici și istoricul | REQ-F-08, F-09, F-12, REQ-N-08, N-24 |
| **Coordonatorul științific (master/licență)** | Rigurozitate de inginerie de sistem: cerințe, arhitectură, decizii, trasabilitate, rezultate reproductibile | REQ-N-13, N-14, documentația din `docs/` |
| **Dezvoltatorul / autorul** | Să poată evolua, testa și demonstra sistemul fără infrastructură costisitoare | REQ-N-14, N-16, N-21 |
| **Furnizorul sursei live (Thoreb) / Tursib ca proprietar al datelor** | Datele lor nu trebuie ocolite; integrarea reală cere acordul lor | REQ-F-24, ADR-005 |
| **Consumatori externi de date (aplicații terțe)** | Feed-uri în format standard | REQ-F-13, F-14, REQ-N-17 |
| **Platforme de găzduire (Vercel, Render, Supabase, Firebase)** | Limite de plan gratuit: fără broker, memorie limitată | REQ-N-16, N-02 |

Parte interesată **fără acces direct în proiect**: șoferii (nu primesc comenzi de holding; controlul pe
flota reală e în afara scopului, ADR-010; bucla din ADR-013 comandă doar flota simulată).

## 3. Convenții

- **ID-uri stabile:** `REQ-F-nn` (funcțional), `REQ-N-nn` (nefuncțional). Un ID nu se refolosește;
  o cerință abandonată rămâne în tabel marcată „retrasă”.
- **Prioritate (MoSCoW):** *Must* (fără ea nu se atinge scopul lucrării), *Should*, *Could*, *Won't*
  (în acest ciclu).
- **Stare:** `implementat` (în `main`), `parțial`, `planificat`.
- **Rațiune** = de ce există cerința. Legătura la ADR, componente și teste este în
  [traceability.md](traceability.md).
- O măsură de forma „țintă, nemăsurată încă” înseamnă că există o valoare dorită, dar nimic nu a
  măsurat-o; valorile măsurate sunt marcate explicit și citează sursa.

## 4. Cerințe funcționale

### 4.1 Aplicația pentru pasageri

| ID | Cerință | Prioritate | Rațiune | Stare |
|---|---|---|---|---|
| REQ-F-01 | Sistemul afișează pe o hartă pozițiile live ale autobuzelor, cu linia, direcția și starea (în stație / în mers), filtrabile pe linie. | Must | Funcția centrală pentru pasageri. | implementat (Firebase + SignalR, store `liveBuses`) |
| REQ-F-02 | Sistemul permite consultarea liniilor, a stațiilor, a traseelor (shapes GTFS) și a orarului unei stații. | Must | Informație de bază, din feed-ul real Tursib. | implementat |
| REQ-F-03 | Sistemul planifică o călătorie între două puncte, cu plecare la o oră sau sosire până la o oră, alternative succesive, transfer și mers pe jos (≤ 500 m între stații); folosește orarul real al zilei, iar când nu există calendar pentru zi trece pe o estimare. | Must | Cazul de utilizare al pasagerului; fallback-ul acoperă producția fără calendar importat. | implementat |
| REQ-F-04 | Sistemul estimează sosirea următorului autobuz într-o stație. Clientul calculează ETA din pozițiile live; backend-ul twin oferă predicții pe baza cursei potrivite și a întârzierii. | Should | Răspunde la „când vine?”. | parțial — ETA pe client implementat; predicțiile twin (`/api/twin/stops/{id}/predictions`) există în backend, dar nu au consumator în interfață |
| REQ-F-05 | Sistemul permite înregistrare, autentificare cu nume/parolă și cu Google; rolul implicit este `User`. | Must | Necesar pentru favorite, bilete, administrare. | implementat |
| REQ-F-06 | Utilizatorul autentificat își poate salva locuri favorite; aplicația poate afișa notificări locale. | Could | Confort; moștenit din lucrarea de licență. | implementat |
| REQ-F-07 | Utilizatorul poate cumpăra bilete cu plată **simulată** (verificare Luhn, carduri de test care declanșează refuz) și își vede biletele. | Could | Demonstrează fluxul complet; nu există procesator real de plăți. | implementat (simulat) |
| REQ-F-23 | Interfața este disponibilă în română, engleză și germană, cu mod întunecat, instalabilă ca PWA. | Should | Accesibilitate și utilizare mobilă. | implementat |
| REQ-F-25 | Aplicație mobilă nativă (iOS/Android) prin Capacitor. | Could | Opțional, la final (vezi roadmap). | parțial — Capacitor configurat, fără demo pe dispozitiv |

### 4.2 Administrare și date de referință

| ID | Cerință | Prioritate | Rațiune | Stare |
|---|---|---|---|---|
| REQ-F-08 | Un administrator gestionează linii, stații, ordinea stațiilor pe linie, culori, utilizatori (rol), autobuze și vede statistici și bilete. | Must | Operarea datelor de referință. | implementat (`/api/admin/*`) |
| REQ-F-09 | Sistemul importă un feed GTFS (routes, stops, shapes, trips, stop_times, calendar, calendar_dates), din linia de comandă sau printr-un endpoint de administrator, și invalidează cache-urile de referință. | Must | Orarul real e baza planificatorului și a twin-ului. | implementat (nu există teste automate pentru `GTFSImporter`) |

### 4.3 Platforma de evenimente (etapa 2)

| ID | Cerință | Prioritate | Rațiune | Stare |
|---|---|---|---|---|
| REQ-F-10 | Pozițiile publicate pe MQTT (`tursib/vehicles/{routeId}/{vehicleId}/position`) sunt validate (schemă, zonă deservită, viteză, direcție, timp, potrivire topic/payload, id de cursă) și scrise pe topicul Kafka `vehicle-positions` cu cheia = id vehicul; mesajele respinse merg pe `vehicle-positions-dlq` cu motivul în header. | Must | Datele invalide sunt oprite la intrare și rămân inspectabile. | implementat (doar local, profil `events`) |
| REQ-F-11 | Backend-ul consumă fluxul, păstrează ultima poziție per vehicul și o împinge clienților prin SignalR (`snapshot` la conectare, `positions` în loturi, `removed` la dispariție). | Must | Harta live fără polling. | implementat |
| REQ-F-12 | Backend-ul păstrează un istoric eșantionat al pozițiilor (1 rând/vehicul/5 s, retenție 3 zile) și îl expune administratorilor pentru replay (fereastră ≤ 1 h). | Should | Analiză și reluare. | implementat (fără interfață grafică de replay) |
| REQ-F-13 | Backend-ul publică un feed **GTFS-Realtime VehiclePositions** (protobuf sau JSON), îmbogățit cu `trip_id` când twin-ul a potrivit vehiculul. | Should | Interoperabilitate cu clienți standard. | implementat |
| REQ-F-14 | Backend-ul publică un feed **GTFS-Realtime TripUpdates** (cursă, vehicul, întârziere, următoarea stație). | Should | Idem; derivat din twin. | implementat |

### 4.4 Digital twin (etapa 3)

| ID | Cerință | Prioritate | Rațiune | Stare |
|---|---|---|---|---|
| REQ-F-15 | Sistemul construiește pentru o zi de serviciu un model al rețelei (stații, shapes, pattern-uri cu distanțe în metri pe traseu, curse cu ore, inclusiv peste 24:00) și îl expune prin `GET /api/twin/network?date=`. | Must | Model comun pentru simulator, matcher și analiză. | implementat |
| REQ-F-16 | Un motor de simulare determinist rulează cursele programate și publică poziții cu `TripId`, direcție, următoarea stație; dwell-ul depinde de interval, deci bunching-ul apare de la sine. | Must | Feed realist și adevăr-de-referință pentru matcher și experimente. | implementat (`SIM_MODE=schedule`) |
| REQ-F-17 | Un trip matcher leagă fiecare poziție live de cursa din orar și de distanța pe traseu, stabil la zgomot GPS, cu întârziere estimată; verifică, nu presupune, `TripId`-ul declarat. | Must | Fără el nu există headway în spațiu, întârziere sau țintă de holding. | implementat |
| REQ-F-18 | Serviciul twin din backend ține starea vie a rețelei (vehicul + cursă potrivită + traiectorie) și o servește prin SignalR (grupuri `route-{id}`, mesaj `twin`), REST (`/api/twin/vehicles`, `/stops/{id}/predictions`, `/routes/{id}/trajectories`) și GTFS-RT. | Must | Miezul digital twin-ului. | implementat; consola dispecerului consumă mesajul `twin` |

### 4.5 Control al bus bunching-ului (etapa 4)

| ID | Cerință | Prioritate | Rațiune | Stare |
|---|---|---|---|---|
| REQ-F-19 | Sistemul calculează headway-ul între vehiculele consecutive ale unei linii (în distanță, în timp observat, planificat, raport) și statistici (CV, timp mediu de așteptare). | Must | Măsura obiectivă a regularității. | implementat (ADR-009) |
| REQ-F-20 | Sistemul detectează episoade de bus bunching cu histereză, le persistă (`BunchingEvents`), le notifică pe SignalR (`bunching`) și le expune administratorilor (`/api/bunching/*`). | Must | Dispecerul trebuie să vadă incidentele fără alarme care clipesc. | implementat (ADR-009); mesajul `bunching` e afișat live în consolă |
| REQ-F-21 | Sistemul oferă politici de holding (prag, Daganzo) și un banc de experimente offline: 30 de replicări cu numere aleatoare comune, intervale de încredere 95%, diferențe pereche față de „fără control”. | Must | Rezultatul de cercetare al lucrării: efectul controlului asupra neregularității și a timpului de parcurs. | implementat (ADR-010); rezultate pe linia sintetică (`docs/experiments/stage4-holding.md`) și pe liniile 1, 2 și 5 (`docs/experiments/stage4-holding-real-lines.md`). cu model calibrat și validat pe o seară de poziții reale (inclusiv întârzierea la plecarea de la capăt) și analiză de sensibilitate în `docs/experiments/stage4-holding-calibrated.md`. Cererea de vârf rămâne necunoscută |
| REQ-F-22 | O consolă pentru dispecer arată graficul Marey (timp–distanță), tabelul de headway-uri, lista de bunching și permite rularea de scenarii. | Should | Prezentarea rezultatelor către operator. | implementat în `/admin/dispatcher`; scenariile se rulează din panoul „Ce-ar fi dacă” (REQ-F-28) |
| REQ-F-24 | Un adaptor opțional face polling la sursa reală (Thoreb) și republică pozițiile pe MQTT, doar cu acordul scris al Tursib/Thoreb. | Won't (acum) | Sistemul rulează pe poziții simulate; ADR-005 interzice ocolirea controlului de acces. | planificat (condiționat de acord) |

| ID | Cerință | Prioritate | Rațiune | Stare |
|---|---|---|---|---|
| REQ-F-26 | Cu `Control:Enabled` (oprit implicit), twin-ul decide la stațiile de control, cu politicile de holding, cât să aștepte un autobuz, trimite sfatul prin MQTT, simulatorul îl aplică și răspunde, iar consola dispecerului arată sfatul și starea lui (trimis, aplicat, expirat). | Should | Închide bucla: rezultatul experimentelor aplicat pe fluxul live. | implementat (ADR-013), testat în proces și într-o rulare manuală pe brokeri (23 dec.: 21 de comenzi, 16 aplicate); efectul nu e măsurat |
| REQ-F-27 | Sistemul antrenează în simulator o politică de holding prin reinforcement learning și o compară cu regulile clasice, pe aceleași semințe, cu date separate pentru antrenare, validare și test. | Must | Întrebarea de cercetare: controlul învățat față de cel clasic, pe așteptare și variația intervalelor. | implementat (ADR-014); rezultate în `docs/experiments/stage4-rl.md`; doar offline |
| REQ-F-28 | Un administrator poate simula o schimbare pe o linie (interval nou, curse în plus, stradă închisă) și vede diferența față de orarul de azi, cu intervale de încredere, fără să modifice datele. | Must | Schimbările se evaluează înainte de a fi aplicate. | implementat (ADR-015), din consolă și din linia de comandă; o linie și un sens pe rând |

Control în bucla închisă pe flota reală (comenzi către șoferi) este în afara scopului (ADR-010); bucla
din REQ-F-26 comandă doar flota simulată.

## 5. Cerințe nefuncționale

### 5.1 Performanță și acuratețe

| ID | Cerință | Prioritate | Rațiune | Stare |
|---|---|---|---|---|
| REQ-N-01 | **Latență live:** de la publicarea unei poziții pe MQTT până la mutarea markerului pe hartă, sub **1,5 s** (țintă). Bugetul teoretic: lot de 500 ms + rețea. | Must | Harta „live” trebuie să pară live. | măsurat parțial, manual: poziție → client SignalR ≤ 1,13 s (p50 0,63 s, 87 de vehicule, rezoluție de 1 s; `docs/experiments/stage5-live-run.md`). Animația markerului nu e inclusă; fără test automat |
| REQ-N-19 | **Construirea rețelei unei zile** în sub ~0,5 s pe feed-ul complet, fără avertismente. | Should | Rețeaua se reîncarcă la schimbarea zilei și după import. | măsurat ad-hoc de autor (~0,3 s, 2 451 curse, 175 pattern-uri într-o zi lucrătoare, ADR-004); fără test automat al duratei |
| REQ-N-20 | **Acuratețea trip matcher-ului** pe poziții cu zgomot GPS și fără `TripId`: ≥ 95% curse corecte și eroare medie absolută a întârzierii < 30 s. | Must | Calitatea twin-ului depinde de potrivire. | măsurat în test pe rețea sintetică (prag asertat în `MatcherAccuracyTests`; ADR-007 raportează 100% și 2,97 s). Nemăsurat pe traseele reale suprapuse. |

### 5.2 Disponibilitate și reziliență

| ID | Cerință | Prioritate | Rațiune | Stare |
|---|---|---|---|---|
| REQ-N-02 | **Fallback:** dacă backend-ul, Kafka sau hub-ul SignalR nu sunt disponibile, harta rămâne funcțională pe Firebase, fără ecran gol. | Must | Producția (Render + Vercel) nu are Kafka; harta trebuie să meargă oricum. | implementat; verificat doar cu teste unitare (store-ul `liveBuses`, 404 la hub fără Kafka) |
| REQ-N-03 | **Reconectare:** clientul SignalR se reconectează automat (0, 2, 5, 10, 30 s) și reîncearcă hub-ul cu backoff 60 s → 5 min după o închidere definitivă. | Should | Conexiuni mobile instabile. | implementat; testat unitar |
| REQ-N-16 | **Izolarea producției:** fără `Kafka:BootstrapServers` nu pornește consumator, twin sau hub (404), iar endpoint-urile twin/GTFS-RT răspund gol, nu 500. | Must | Producția pe plan gratuit trebuie să rămână neschimbată. | implementat; testat |
| REQ-N-22 | **Toleranță la defecte și încărcare:** comportament demonstrat sub pierdere de broker, întârzieri, vârf de trafic; teste de încărcare. | Should | Etapa 5. | implementat: teste de încărcare și de defecte în proces (ADR-012), plus o rulare manuală cu fiecare broker oprit 30 s (`docs/experiments/stage5-broker-outage.md`) |

### 5.3 Integritate și ordine

| ID | Cerință | Prioritate | Rațiune | Stare |
|---|---|---|---|---|
| REQ-N-04 | **Integritate la intrare:** niciun mesaj invalid (JSON malformat, versiune de schemă necunoscută, în afara zonei, viteză > 120 km/h, direcție în afara 0–360, timp mai vechi de 5 min sau cu > 30 s în viitor, id potrivit greșit, `TripId` > 64 caractere) nu ajunge pe hartă; ajunge în DLQ cu motivul. | Must | Datele de la dispozitive nu sunt de încredere. | implementat; validatorul testat unitar; calea DLQ cu brokere reale netestată automat |
| REQ-N-05 | **Ordine per vehicul:** mesajele aceluiași vehicul rămân ordonate (cheie Kafka = id vehicul); o poziție mai veche decât cea stocată este ignorată. | Must | Evită „săritul înapoi” al markerului și potriviri greșite. | implementat; ignorarea pozițiilor vechi testată; cheia Kafka neverificată de vreun test |
| REQ-N-06 | **Contrapresiune controlată:** un consumator lent (baza de date, twin) nu crește memoria nelimitat; cozile sunt mărginite (20 000) și elimină cele mai vechi elemente. | Should | Harta live nu trebuie blocată de o bază de date lentă. | implementat; depășirea `TwinQueue` testată (`TwinResilienceTests`); `HistoryQueue` netestată |
| REQ-N-24 | **Consistența datelor de referință:** după o modificare de administrator sau un import GTFS, toate cache-urile (rute, stații, shapes, orare, grafuri, rețeaua twin) sunt invalidate imediat. | Should | Evită date vechi vizibile după editare. | implementat; testat |

### 5.4 Scalabilitate și retenție

| ID | Cerință | Prioritate | Rațiune | Stare |
|---|---|---|---|---|
| REQ-N-07 | **Scalabilitate:** pipeline-ul suportă flota simulată (~171 autobuze, ~2 poziții/s fiecare) pe un laptop; topicul are 6 partiții, iar consumatorii independenți au grupuri proprii. O singură instanță de backend ține toată starea (limită asumată, ADR-008). | Should | Dimensionare pentru o flotă urbană mică. | măsurat pe părți: calculul twin-ului până la 5 000 de vehicule într-un ciclu de 2 s, în proces (ADR-012); lanțul cu brokeri doar la 87 de vehicule (~171 poziții/s) |
| REQ-N-15 | **Volum istoric controlat:** ~35 rânduri/s pentru toată flota (în loc de ~340), retenție 3 zile, ștergere zilnică. | Should | Planul gratuit Supabase are 500 MB. | implementat; eșantionarea testată (`HistorySamplerTests`); volumul real nemăsurat |

### 5.5 Securitate și confidențialitate

| ID | Cerință | Prioritate | Rațiune | Stare |
|---|---|---|---|---|
| REQ-N-08 | **Autentificare și autorizare:** JWT (valabilitate 7 zile, semnat cu cheie din mediu), roluri `User`/`Admin`; endpoint-urile de administrare, istoricul și importul GTFS cer `Admin`; înregistrarea publică nu poate crea administratori. | Must | Protejarea datelor și a operațiilor privilegiate. | implementat; testat |
| REQ-N-09 | **Limitare de rată** per IP client: 300 cereri/min pe API (fără `/hubs`), 10/min pe autentificare; IP-ul real din `X-Forwarded-For`. | Should | Apărare de bază contra abuzului și a forței brute. | implementat; testat pe politica de autentificare |
| REQ-N-10 | **CORS cu origini exacte** (frontend de producție, origini Capacitor, localhost doar în Development, extra prin `CORS_ALLOWED_ORIGINS`); fără wildcard sau potrivire pe subșir. | Must | Previne apeluri din origini nepotrivite. | implementat; testat |
| REQ-N-11 | **Securitatea canalului dispozitivelor:** autentificare dispozitive și TLS pe MQTT. | Should | Acum Mosquitto rulează anonim, fără TLS, doar local. | planificat (datorie tehnică declarată în ADR-001, etapa 5) |
| REQ-N-12 | **Confidențialitate:** stocare minimă de date personale (nume utilizator, e-mail la Google, hash BCrypt al parolei, favorite, bilete); pozițiile vehiculelor nu sunt date personale; poziția pasagerului rămâne în browser. | Must | Conformitate de bază cu protecția datelor. | parțial — principiile respectate, fără analiză formală GDPR; JWT păstrat în `localStorage` |

### 5.6 Calitatea ingineriei

| ID | Cerință | Prioritate | Rațiune | Stare |
|---|---|---|---|---|
| REQ-N-13 | **Testabilitate și reproductibilitate:** simularea e deterministă (aceeași sămânță ⇒ aceleași evenimente); experimentele folosesc numere aleatoare comune, deci comparațiile între politici sunt pereche. | Must | Rezultate științifice repetabile. | implementat (simulare și experimente) |
| REQ-N-14 | **Modificabilitate:** logica de transport stă într-o bibliotecă pură (`Tursib.Transit`, fără EF/IO), contractul de mesaj în `Tursib.Contracts`; deciziile sunt înregistrate ca ADR. | Must | O politică sau o sursă nouă se adaugă fără a atinge infrastructura. | implementat |
| REQ-N-17 | **Interoperabilitate:** formate standard (GTFS, GTFS-Realtime, MQTT, Kafka, SignalR/JSON). | Should | Reutilizare de instrumente și clienți. | implementat |
| REQ-N-18 | **Observabilitate:** metrici (`/metrics`), trasare distribuită, panouri. | Should | Etapa 5. | parțial: metrici, `/health/live`, `/health/ready` și panou Grafana (ADR-011); fără trasare distribuită |
| REQ-N-21 | **Portabilitate și CI:** rulare locală cu un singur `docker compose`; CI rulează testele backend, ingestie, transit, frontend și construiește imaginile Docker. | Should | Reproductibilitate pentru evaluatori. | implementat |
| REQ-N-23 | **Utilizabilitate și accesibilitate:** culori de linie cu contrast ≥ 4,5:1 față de alb, ținte tactile ≥ 44 px, butoane reale cu `aria-label`. | Should | Utilizare pe telefon, accesibilitate. | implementat (contrastul testat în `lineColors.test.ts`; restul prin convenție) |

## 6. Ipoteze, constrângeri, în afara scopului

- **Ipoteze:** modelul de cerere al simulării (Poisson constant) nu provine din numărători reale de
  pasageri; rezultatele experimentelor sunt direcții și ordine de mărime, nu predicții pentru Sibiu (ADR-010).
- **Constrângeri:** producția rulează pe planuri gratuite (Render, Vercel, Supabase, Firebase), deci fără
  Kafka/MQTT; platforma de evenimente rulează doar local. Validatorul respinge timestamp-uri nefresh,
  deci simularea accelerată rămâne în proces (ADR-006).
- **În afara scopului:** control pe flota reală, procesator real de plăți, integrarea cu API-ul privat Thoreb
  fără acord, scalare pe mai multe instanțe de backend (ar cere backplane SignalR și stare partajată, ADR-008).
- **Simplificări cunoscute ale twin-ului:** cursele zilei precedente care trec de 24:00 nu sunt candidate
  în ziua curentă (ADR-007); proiecția e liniară în numărul de segmente.
