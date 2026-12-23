# ADR-007: Trip matching — leagă pozițiile live de cursa planificată

- **Stare:** Acceptat
- **Data:** 2026-12-16

## Context
Etapa 3C are nevoie să afle, pentru fiecare poziție live a unui autobuz, *ce cursă* din orar
rulează vehiculul și *unde* a ajuns de-a lungul traseului. Fără asta nu se pot calcula nici
headway-ul în spațiu, nici întârzierea față de orar, nici ținta de holding din etapa 4.

Intrarea reală nu e curată:
- feed-ul „schedule" al simulatorului (etapa 3B) poartă `TripId`, dar sursa reală Thoreb CANDY
  (ADR-005) nu îl poartă întotdeauna, iar când îl poartă poate fi greșit (vehicul care și-a
  schimbat cursa, dispecerat manual);
- pozițiile au zgomot GPS (câțiva zeci de metri), deci o proiecție brută poate sări de pe
  cursă pe cursă sau de pe sensul de dus pe cel de întors, care împart aceeași stradă;
- pe o linie cu frecvență mare mai multe autobuze sunt simultan pe același pattern și se
  deosebesc doar prin *timp*;
- un vehicul termină o cursă și preia alta (dus → întors), deci matcher-ul trebuie să treacă
  singur de pe o cursă pe următoarea;
- câteodată vehiculul iese de pe traseu sau feed-ul tace — trebuie să recunoaștem „pierdut".

Logica trebuie să stea în biblioteca pură `Tursib.Transit` (ADR-004), ca să ruleze offline, în
teste și, în etapa 3D, în interiorul twin-ului din backend, peste același model al rețelei
folosit de planner și de simulator. Fără EF, fără IO, fără stare externă.

## Decizie
- **`Tursib.Transit/Matching/TripMatcher`**, cu `MatcherOptions`, `VehicleObservation`,
  `TripMatch` și `MatchMethod` (`Declared` / `Inferred`). `Update(obs, net, serviceSec)`
  întoarce potrivirea sau `null` (nepotrivit / pierdut); starea per vehicul (ultima distanță,
  cursa curentă, contorul de rateuri, seria challenger-ului, EMA-ul întârzierii) e ținută
  intern, într-un dicționar după `VehicleId`. `Forget(vehicleId)` o șterge.
- **Abordare: scor determinist + histereză**, în stilul ușor OneBusAway / Cathey–Dailey (map
  matching pe orar, nu filtru de particule). Nu facem un model probabilistic complet; e
  suficient un scor și o regulă de stabilitate, ieftine și reproductibile.
- **Cursa declarată, verificată.** Dacă `DeclaredTripId` există în `net.Trips` și proiecția
  poziției pe shape-ul pattern-ului ei are abaterea ≤ `MaxOffsetM`, o folosim
  (`MatchMethod.Declared`). Dacă abaterea e prea mare, o numărăm în `DeclaredMismatches` și
  trecem la inferență — nu avem încredere oarbă în id-ul declarat.
- **Candidați după rută + fereastră de activitate.** `net.TripsFor(routeId, dir?)` filtrate
  prin `serviceSec ∈ [StartSec − EarlyWindowSec, EndSec + LateWindowSec]`. Dacă
  `DirectionId` e `null`, sau dacă în direcția declarată nu trece nimic de poarta spațială,
  încercăm ambele direcții. Proiecția se face o singură dată per shape distinct (cache), căutând
  înainte de la ultima distanță cunoscută a vehiculului (fereastră `[ultima − 150 m,
  ultima + 2000 m]`), ceea ce ține potrivirea pe partea corectă a străzii pe trasee
  dus-întors / circulare.
- **Poarta spațială + de direcție.** Abaterea proiecției ≤ `MaxOffsetM`; iar când
  `SpeedKmh > 5` și există `HeadingDeg`, diferența dintre heading și azimutul shape-ului în
  acel punct ≤ `MaxHeadingDiffDeg` — așa deosebim cele două sensuri care împart strada. Fără
  heading, verificarea de direcție se sare.
- **Scor** = `|serviceSec − ScheduledSecAt(distM)|` + penalizare dacă progresul a dat înapoi
  cu peste 100 m + penalizare mare dacă un alt vehicul live ține deja acea cursă (un vehicul
  per cursă). Penalizarea de proprietate domină, deci al doilea vehicul alege cursa următoare,
  nu pe cea ocupată.
- **Histereză.** Vehiculul rămâne pe cursa curentă dacă nu se întâmplă una din: (a) cursa s-a
  terminat (proiecția a trecut de ultima stație, sau `serviceSec > EndSec + grație`); (b)
  poarta a eșuat `LostAfterMisses` observații la rând — atunci întoarcem `null` (pierdut); (c)
  un alt candidat a bătut cursa curentă cu ≥ `SwitchMarginSec` pentru `SwitchConfirmations`
  observații consecutive — atunci comutăm. La un rateu pasager (sub pragul de pierdere)
  păstrăm cursa și raportăm cea mai bună poziție, ca un singur punct GPS prost să nu arunce
  autobuzul.
- **Completări după poziții reale** (23 dec. 2026, [validare](../experiments/stage3-real-data-validation.md)): fără sens
  declarat, un vehicul care stă în mijlocul traseului (viteză ≤ 5 km/h) nu poate trece pe cursa din sensul opus,
  decât la mai puțin de 200 m de capăt; un vehicul care își schimbă linia pierde imediat cursa veche.
- **Întârziere = EMA** (`DelayAlpha`) a lui `serviceSec − ScheduledSecAt`. Cât timp autobuzul
  așteaptă în stația 0 înainte de plecare, întârzierea = `max(0, serviceSec − DepSec[0])`. La
  schimbarea cursei, EMA repornește din prima valoare.
- **`NextStopIndex` / `NextStopId`** = prima stație cu `StopDistM ≥ distM` (plafonat la ultima).
- **Simplificare v1 (asumată):** nu tratăm cursele zilei precedente care rulează peste 24:00.
  Fiecare zi e potrivită pe rețeaua ei; o cursă de după miezul nopții, care în GTFS aparține
  zilei anterioare, nu e candidat în ziua curentă. Pe Tursib cursele trec până la ~24:21, deci
  o fereastră scurtă de după miezul nopții nu e acoperită; se poate adăuga în etapa 3D
  construind rețeaua pe două zile consecutive.

## Consecințe
- (+) Matcher-ul rulează pur peste `TransitNetwork`, deci e testabil fără bază de date și fără
  broker, și va fi consumat identic de twin-ul din backend (etapa 3D).
- (+) Histereza plus poarta de direcție fac potrivirea stabilă la zgomot GPS și la cele două
  sensuri pe aceeași stradă; „un vehicul per cursă" iese din scor, nu dintr-o regulă separată.
- (+) Evaluarea de acuratețe (`MatcherAccuracyTests`) e și un rezultat pentru lucrare: pe o zi
  simulată de 2,5 h, două rute, ~7 700 de observații „calde" (după 60 s de încălzire per cursă,
  câte una la 5 s, cu zgomot GPS gaussian de ~10 m și **id-ul cursei eliminat**, deci doar prin
  inferență), matcher-ul a potrivit cursa corectă în **100,00 %** din cazuri (7705/7705), iar
  eroarea medie absolută a întârzierii estimate față de adevărul simulatorului a fost **2,97 s**
  (prag asumat: ≥ 95 % acuratețe și MAE < 30 s). Zgomotul e cu sămânță fixă, deci testul e
  stabil. Pragurile din teste rămân la 95 % / 30 s, cu marjă confortabilă; nu a fost nevoie să
  le relaxăm.
- (−) Numerele de mai sus sunt pe o rețea sintetică (linii drepte, pattern-uri clare). Pe feed-ul
  real, cu trasee care se suprapun și geometrie zgomotoasă, acuratețea va fi mai mică; cifra e un
  reper al logicii, nu o garanție pe date reale.
- (−) Fereastra de proiecție după ultima distanță presupune că un candidat împarte shape-ul cu
  cursa curentă; pentru un candidat cu alt shape căutăm tot traseul, ceea ce e mai scump. La
  frecvență foarte mare ar putea fi nevoie de un index spațial pe segmente (vezi și ADR-004).
- (−) Simplificarea de peste 24:00 lasă o fereastră scurtă de noapte neacoperită până în 3D.

## Completare 2026-12-23: cursele de după miezul nopții

Matcher-ul rămâne cu o singură rețea pe apel. Twin-ul din backend alege însă ziua (`ServiceDayResolver`): în primele
3 ore de după miezul nopții, dacă linia mai are o cursă de ieri în desfășurare și nicio cursă de azi scadentă,
potrivește pe rețeaua de ieri, cu secunde peste 86 400. Twin-ul reține data de serviciu, folosită în predicții și în
`start_date` din GTFS-Realtime. În feed-ul din 16 decembrie sunt 3 astfel de curse din 2451.
