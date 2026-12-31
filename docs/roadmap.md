# Roadmap — TURSIB Digital Twin (master ASE)

Plan până la predare. Țintă: ~**15 ianuarie 2027**. Ultima actualizare: 2026-12-30.

Prioritatea e miezul lucrării: etapele 3–5, documentația de inginerie de sistem și rezultatele
de cercetare (experimentele de bus bunching din 4B). Mobilul (iOS/Android) e opțional, la final.

## Stare curentă (30 dec. 2026)

| Etapă | Stare |
|---|---|
| 0 — fundație, Postgres/Supabase, redesign „Semnal” | ✅ în `main` |
| Reparări flux live (notificări, SignalR resilient, rate limiting, cache) | ✅ PR #21 |
| 2 — pipeline de evenimente (MQTT → Kafka → SignalR, istoric, GTFS-RT) | ✅ PR #18–#20 |
| 3A — nucleu de transport (`Tursib.Transit`) | ✅ PR #22 |
| 3B — motor de simulare determinist | ✅ PR #23 |
| 3C — trip matcher | ✅ PR #24 |
| 3D — serviciul twin în backend (SignalR, GTFS-RT cu trip_id) | ✅ PR #25 |
| 4A — headway + detecție bus bunching | ✅ PR #26, #30, #33 |
| 4B — politici de holding + experimente offline | ✅ PR #27; pe linii reale: PR #36 (`docs/experiments/stage4-holding-real-lines.md`) |
| 4D — consola dispecer (Marey, headway, episoade) | ✅ PR #28, #31, #34 (actualizare live prin SignalR, verificată în browser) |
| 4C — bucla de control live prin MQTT | ✅ implementată (ADR-013), oprită implicit; verificată manual pe brokeri reali (23 dec.: 21 de comenzi, 16 aplicate); efectul nemăsurat |
| 1 — documentație SE (cerințe, C4, scenarii de calitate, trasabilitate) | ✅ PR #29, actualizată cu etapele 4 și 5 |
| 5A — observabilitate (`/metrics`, sănătate, Grafana) | ✅ PR #32 |
| 5B — teste de încărcare și de toleranță la erori | ✅ PR #35 (`docs/experiments/stage5-load-and-resilience.md`) |
| 5C — rulare cap-coadă pe brokeri reali | ✅ manual, 22 dec. (`docs/experiments/stage5-live-run.md`); neînregistrată video |
| Validare pe poziții reale | ✅ o seară (22 dec., 109 min): acoperire 91,4%, simulator calibrat parțial; acuratețea pe date reale rămâne necunoscută (`docs/experiments/stage3-real-data-validation.md`) |
| Producția (Render + Supabase) | ❌ baza Supabase e oprită; de repornit și de importat calendarul GTFS |
| Rezultate holding pe model calibrat | ✅ cu întârzieri la plecare și analiză de sensibilitate (`docs/experiments/stage4-holding-calibrated.md`) |
| 4E — holding învățat (RL) față de regulile clasice | ✅ `docs/experiments/stage4-rl.md`, ADR-014 |
| 4F — scenarii „ce-ar fi dacă” (frecvență, curse în plus, stradă închisă) | ✅ consolă și linie de comandă, `docs/experiments/stage4-what-if.md`, ADR-015 |
| 5D — căderea fiecărui broker | ✅ o rulare manuală, `docs/experiments/stage5-broker-outage.md` |
| Redactarea lucrării | ⏳ schiță completă; rămân părțile personale și lectura surselor |

## Calendar

### S1 — 18–24 dec: închidem etapa 3, pornim 4A
- Termin **3D** (serviciul twin): teste → commit → PR #25.
- **Merge stiva #18→#25 în `main`** (etapele 2 și 3 intră în main).
- **Import GTFS în Supabase producție** (~0,5 zi) → orar real, nu estimări.
- **Start 4A**: `HeadwayCalculator`, `BunchingDetector` în `Tursib.Transit` + tabel de
  evenimente + endpoint-uri în backend.
- În paralel: **start docs SE (etapa 1)** — cerințe + diagrame C4 (context + container).

### S2 — 25–31 dec: etapa 4B, miezul de cercetare (ritm mai lejer, sărbători)
- **4B — experimentele de holding**: politici (prag + Daganzo), `ExperimentRunner`, metrici
  (CV headway, timp mediu de așteptare, nr. episoade bunching), comandă CLI, rulări pe 30 de
  semințe cu numere aleatoare comune. De aici ies rezultatele „fără control vs. cu holding".
- Finalizez endpoint-urile de bunching din 4A dacă au rămas.
- Continui docs SE: scenarii de calitate, restul C4.

### S3 — 1–7 ian: consola dispecer (4D) + start etapa 5
- **4D — consola dispecer** (frontend): grafic Marey, tabel headway, listă bunching, rulare
  scenarii. *(4C — bucla de control live prin MQTT — făcută pe 23 dec.)*
- **Start etapa 5**: observabilitate (OpenTelemetry, `/metrics`), început teste de încărcare.
- Datorie tehnică dacă e timp: split `MapView.vue`, purjat `TursibDb.db` din istoric.

### S4 — 8–14 ian: finalizare etapa 5 + redactare + polish
- Termin testele de încărcare + scenariile de toleranță la erori, documentez rezultatele.
- **Finalizez disertația**: arhitectură (C4/ADR), metodologie, rezultate bunching, evaluare.
- **Demo flux cap-coadă** (podman + tot lanțul), înregistrat pentru susținere.
- Buffer.

### 15 ian — predare
Demo mobil (2–3 zile) doar dacă tot ce e mai sus e gata; altfel după predare.

## Ordinea de tăiere (dacă rămânem în urmă)
Prima → ultima: mobil → split `MapView.vue` → purjat `TursibDb.db`
→ UI rulare scenarii din 4D (se păstrează graficul Marey).

**Nu se taie niciodată:** 3D, 4A, experimentele 4B (rezultatele), docs SE de bază, demo de flux.

## Mobil (iOS + Android) — opțional
Capacitor e deja configurat (folderele `ios` și `android` există). Estimări:
- **Demo pe device/emulator** (fără magazin, 0 $): ~2–3 zile pentru ambele. Blocaj real: API-ul
  trebuie pe o adresă publică (telefonul nu vede `localhost`) + plugin-uri native de geolocație.
- **Gata de magazin** (branding, push, permisiuni, semnare, submisie): ~1,5–2,5 săptămâni.
  Costuri cont: Apple 99 $/an, Google Play 25 $ o dată.

## Riscuri
- S2 cade peste sărbători, iar 4B e cea mai grea parte. Motorul 3B și politicile sunt pur
  in-process (nu depind de 3D), deci 4B poate fi mutat parțial mai devreme dacă e nevoie.
- Producția Supabase n-are încă calendar GTFS — de importat în S1 pentru fluxul complet.
