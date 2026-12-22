# Experimente de holding împotriva bus bunching (etapa 4B)

Rezultatele de mai jos sunt produse de `BusSimulator experiment` (cod în `Tursib.Transit/Experiments/`),
rulat local pe 2026-12-18. Toate numerele sunt generate de rulare, nu editate de mână; seriile brute pe
sămânță sunt în `docs/experiments/stage4-holding-A.csv`. Decizia de proiectare e în
[ADR-010](../adr/010-holding-control-and-experiments.md). Același experiment pe linii Tursib reale, cu
concluzii mai puțin favorabile, e în [stage4-holding-real-lines.md](stage4-holding-real-lines.md).

> **Corecție, 2026-12-22.** Coloana „Așteptare în exces" din A și D a fost recalculată: referința de orar
> era greșită când un autobuz îl depășea pe altul (4 din cele 90 de rulări din A, toate fără control). Baza
> trece de la 39,7 la 40,5 s, iar diferențele cresc cu 0,8 s. Toate celelalte cifre s-au reprodus identic.

## 1. Întrebarea

Pe o linie cu frecvență mare, un autobuz întârziat adună mai mulți pasageri, stă mai mult în stații și
întârzie și mai mult, în timp ce urmăritorul îl ajunge din urmă: apare *bus bunching* (autobuze „în
convoi"). Întrebarea: **cât reduc două politici simple de holding (reținere la stații de control)
neregularitatea intervalelor și așteptarea pasagerilor, și cât costă în timp de parcurs?**

## 2. Configurația

**Rețeaua (sintetică).** O singură linie, o direcție, 12 stații la 400 m una de alta pe un shape drept
(`SyntheticNetwork.Line`), cu timp programat de 70 s între stații și dwell programat 0. Curse la fiecare
**600 s** (10 minute). Am ales o rețea sintetică, nu un traseu Tursib real, ca singura neregularitate să fie
cea produsă de simulare și de perturbările injectate; pe rețeaua reală orarul amestecă tipare și intervale.

**Dinamica (motorul din ADR-006).** Timp de mers între stații = max(programat, distanță/14 m/s) × zgomot
log-normal (medie 1, cv 0,15). Dwell = 6 s + 2,5 s × pasageri urcați; pasagerii urcați ~ Poisson(λ · h),
unde h = secundele de la plecarea precedentă din aceeași stație și λ = 1 pasager/min/stație × multiplicator
de cerere. **Multiplicator de cerere: 1,5** (oră de vârf); sensibilitate la 1,0 în §5.

**Scenariul principal (A).** Cursele care pornesc între 07:00 și 10:00 (19 curse). Patru curse sunt
perturbate: **+240 s la stația cu indexul 3** (încărcare lungă) la cursele T072000, T080000, T084000 și
T092000, deci câte o întârziere la ~40 de minute. Fără politică, fiecare ajunge să fie ajunsă de urmăritor.

**Stații de control** (`DefaultControlStopSelector`): prima stație și stațiile cele mai apropiate de 1/3 și
2/3 din lungimea traseului, aici indexurile **0, 4 și 7**. Ultima stație nu poate controla nimic.

**Politicile.**

- `no-control`: fără holding (baza).
- `threshold(alpha=0.8,max=120s)`: la o stație de control, rețin autobuzul până e cel puțin 0,8·H în urma celui din față:
  `hold = clamp(0,8·H − h_față, 0, 120 s)`, H = intervalul programat (600 s).
- `daganzo(slack=60s,alpha=0.6,max=180s)` (în spiritul Daganzo, 2009): `hold = clamp(60 + 0,6·(H − h_față), 0, 180 s)`.
  Termenul de slack se plătește mereu, chiar și pentru un autobuz exact la interval.

`h_față` e intervalul exact din simulare: secundele de la plecarea (planificată) a autobuzului precedent din
aceeași stație până la momentul în care autobuzul curent termină îmbarcarea. Pasagerii care sosesc în
timpul reținerii se urcă în timpul reținerii (nu adaugă dwell).

## 3. Cum s-a rulat

Comanda scenariului principal (restul sunt în §5; semințele se numără din `--seed`, implicit 1):

```
dotnet run --project BusSimulator -- experiment --network synthetic --route 1 --dir 0 \
  --from 07:00 --to 10:00 --seeds 30 --demand 1.5 \
  --perturb delay:T072000@3:240 --perturb delay:T080000@3:240 \
  --perturb delay:T084000@3:240 --perturb delay:T092000@3:240 \
  --out A.md --csv docs/experiments/stage4-holding-A.csv
```

- **30 replicări**, semințele 1–30. Pentru fiecare sămânță, **toate politicile văd aceleași trageri
  aleatoare** (numere aleatoare comune: fiecare tragere e cheiată de `(sămânță, cursă, stație, fel)`, nu de
  ordinea evenimentelor). Diferențele între politici sunt deci *perechi* și mult mai puțin zgomotoase decât
  replicări independente.
- Intervale de încredere 95%: media ± `t(0,975; n−1) · s/√n`, cuantila normală 1,96 de la n ≥ 30 (pentru
  n = 30, `t` ar fi 2,045, cu 4% mai larg; nu schimbă nicio concluzie de mai jos).
- Rulare în proces, fără Kafka (validatorul de ingestie respinge timestamp-uri nefresh, ADR-006). Cele 90
  de rulări (3 politici × 30 semințe) durează sub o secundă.

## 4. Definițiile metricilor

Toate se calculează din `StopEvent` (`MetricsCalculator`).

- **Interval de plecare** într-o stație: `DepSec` al unui autobuz minus `DepSec` al celui precedent din
  aceeași (rută, direcție, stație), în ordinea plecărilor. Prima stație (dispecerizare după orar) și ultima
  (sosire) sunt excluse.
- **CV headway**: abatere standard (populație) / medie a intervalelor dintr-o stație, mediată peste stații.
- **Așteptare medie**: pentru pasageri care sosesc la întâmplare, `E[H²] / (2·E[H])` pe intervalele unei
  stații, mediată peste stații. **Așteptare în exces** = aceeași mărime minus cea implicată de orar (aceleași
  curse, în ordinea din orar); pe o linie perfect regulată de 600 s, așteptarea programată e 300 s.
- **Episod de bunching**: o pereche consecutivă (lider, urmăritor) a aceleiași rute și direcții al cărei interval
  de plecare dintr-o stație e sub **0,25 × intervalul programat** al perechii (150 s aici). Mai multe stații
  consecutive în care *aceeași pereche* e în bunching se numără ca **un singur** episod.
- **Hold mediu/cursă**: secundele de hold însumate pe o cursă, mediate peste curse.
- **Timp mediu de cursă**: sosirea în ultima stație minus plecarea programată din prima, mediat peste cursele
  terminate; reținerile la prima stație sunt incluse.

## 5. Rezultate

### A. Scenariul principal (cerere ×1,5, patru întârzieri de 240 s)

| Politică | Replicări | CV headway | Așteptare medie (s) | Așteptare în exces (s) | Episoade bunching | Hold mediu/cursă (s) | Timp mediu de cursă (s) |
|---|---:|---:|---:|---:|---:|---:|---:|
| no-control | 30 | 0.331 ± 0.008 | 340.5 ± 1.9 | 40.5 ± 1.9 | 3.20 ± 0.38 | 0.0 ± 0.0 | 1232.2 ± 3.2 |
| threshold(alpha=0.8,max=120s) | 30 | 0.255 ± 0.007 | 322.9 ± 1.3 | 22.9 ± 1.3 | 0.07 ± 0.09 | 57.7 ± 2.1 | 1281.6 ± 3.5 |
| daganzo(slack=60s,alpha=0.6,max=180s) | 30 | 0.145 ± 0.004 | 315.8 ± 0.5 | 15.8 ± 0.5 | 0.00 ± 0.00 | 357.7 ± 2.9 | 1581.3 ± 3.9 |

Diferențe pereche față de **no-control** (politică − bază, aceeași sămânță; medie ± IC 95%):

| Politică | Δ CV headway | Δ Așteptare medie (s) | Δ Așteptare în exces (s) | Δ Episoade bunching | Δ Hold mediu/cursă (s) | Δ Timp mediu de cursă (s) |
|---|---:|---:|---:|---:|---:|---:|
| threshold(alpha=0.8,max=120s) | -0.076 ± 0.004 | -17.6 ± 1.1 | -17.6 ± 1.1 | -3.13 ± 0.36 | +57.7 ± 2.1 | +49.4 ± 2.7 |
| daganzo(slack=60s,alpha=0.6,max=180s) | -0.186 ± 0.006 | -24.7 ± 1.7 | -24.7 ± 1.7 | -3.20 ± 0.38 | +357.7 ± 2.9 | +349.1 ± 3.3 |

Citire (tot din tabelul de mai sus):

- `threshold`: CV al intervalelor scade cu 0,076 (de la 0,331 la 0,255, −23%), așteptarea medie cu 17,6 s
  (−5,2%), episoadele de bunching de la 3,20 la 0,07 per rulare. Cost: **+49,4 s pe cursă** (+4,0%).
- `daganzo`: CV scade cu 0,186 (la 0,145, −56%), așteptarea medie cu 24,7 s (−7,3%), episoadele la 0.
  Cost: **+349 s pe cursă** (+28%): aproape 6 minute în plus pe o cursă de ~20 de minute.
- Toate intervalele de încredere ale diferențelor pereche exclud zero (pe CV, episoade, așteptare și timp de cursă).

Costul mare al politicii Daganzo cu valorile implicite nu e o eroare: cu formula `hold = slack + α(H − h_față)`,
dacă fiecare autobuz e reținut cu `d`, următorul vede un interval mai mic cu `d` și e reținut cu `slack + α·d`;
reținerea converge la `slack / (1 − α)` = **150 s la fiecare stație de control** (3 stații → ~370 s, vezi
„Hold mediu/cursă"). Slack-ul mic din §D reduce costul.

### B. O singură întârziere (+180 s la cursa T072000, cerere ×1,5)

| Politică | Replicări | CV headway | Așteptare medie (s) | Așteptare în exces (s) | Episoade bunching | Hold mediu/cursă (s) | Timp mediu de cursă (s) |
|---|---:|---:|---:|---:|---:|---:|---:|
| no-control | 30 | 0.163 ± 0.011 | 309.7 ± 1.3 | 9.7 ± 1.3 | 0.47 ± 0.18 | 0.0 ± 0.0 | 1189.1 ± 3.3 |
| threshold(alpha=0.8,max=120s) | 30 | 0.137 ± 0.007 | 306.4 ± 0.8 | 6.4 ± 0.8 | 0.00 ± 0.00 | 11.2 ± 1.8 | 1199.7 ± 3.3 |
| daganzo(slack=60s,alpha=0.6,max=180s) | 30 | 0.093 ± 0.004 | 311.0 ± 0.4 | 11.0 ± 0.4 | 0.00 ± 0.00 | 374.2 ± 2.1 | 1558.4 ± 3.3 |

Diferențe pereche față de **no-control** (politică − bază, aceeași sămânță; medie ± IC 95%):

| Politică | Δ CV headway | Δ Așteptare medie (s) | Δ Așteptare în exces (s) | Δ Episoade bunching | Δ Hold mediu/cursă (s) | Δ Timp mediu de cursă (s) |
|---|---:|---:|---:|---:|---:|---:|
| threshold(alpha=0.8,max=120s) | -0.026 ± 0.005 | -3.3 ± 0.7 | -3.3 ± 0.7 | -0.47 ± 0.18 | +11.2 ± 1.8 | +10.6 ± 1.8 |
| daganzo(slack=60s,alpha=0.6,max=180s) | -0.070 ± 0.008 | +1.3 ± 1.1 | +1.3 ± 1.1 | -0.47 ± 0.18 | +374.2 ± 2.1 | +369.3 ± 1.9 |

Aici `threshold` reduce CV cu 0,026 și episoadele cu 0,47, la un cost de +10,6 s. Cu `daganzo`, CV scade (−0,070),
dar **așteptarea medie crește cu 1,3 ± 1,1 s** (mic, dar cu intervalul de încredere deasupra lui zero): reținerea
constantă de slack nu se amortizează când perturbarea e mică (vezi §6).

### C. Fără perturbări (doar zgomotul de mers și de îmbarcare, cerere ×1,5)

| Politică | Replicări | CV headway | Așteptare medie (s) | Așteptare în exces (s) | Episoade bunching | Hold mediu/cursă (s) | Timp mediu de cursă (s) |
|---|---:|---:|---:|---:|---:|---:|---:|
| no-control | 30 | 0.107 ± 0.008 | 304.0 ± 0.7 | 4.0 ± 0.7 | 0.03 ± 0.07 | 0.0 ± 0.0 | 1180.0 ± 3.1 |
| threshold(alpha=0.8,max=120s) | 30 | 0.101 ± 0.006 | 303.4 ± 0.5 | 3.4 ± 0.5 | 0.00 ± 0.00 | 1.9 ± 0.8 | 1181.9 ± 3.3 |
| daganzo(slack=60s,alpha=0.6,max=180s) | 30 | 0.064 ± 0.003 | 309.4 ± 0.4 | 9.4 ± 0.4 | 0.00 ± 0.00 | 360.5 ± 1.7 | 1536.2 ± 3.5 |

Diferențe pereche față de **no-control** (politică − bază, aceeași sămânță; medie ± IC 95%):

| Politică | Δ CV headway | Δ Așteptare medie (s) | Δ Așteptare în exces (s) | Δ Episoade bunching | Δ Hold mediu/cursă (s) | Δ Timp mediu de cursă (s) |
|---|---:|---:|---:|---:|---:|---:|
| threshold(alpha=0.8,max=120s) | -0.006 ± 0.003 | -0.6 ± 0.4 | -0.6 ± 0.4 | -0.03 ± 0.07 | +1.9 ± 0.8 | +1.9 ± 0.8 |
| daganzo(slack=60s,alpha=0.6,max=180s) | -0.043 ± 0.007 | +5.4 ± 0.7 | +5.4 ± 0.7 | -0.03 ± 0.07 | +360.5 ± 1.7 | +356.2 ± 1.8 |

Chiar fără întârzieri injectate, zgomotul produce o neregularitate (CV 0,107). `threshold` abia o schimbă
(−0,006, aproape de limita intervalului), pe când `daganzo` o reduce (−0,043) și plătește +356 s, iar
**așteptarea medie crește cu 5,4 s**.

### D. Sensibilitate la parametri (scenariul A)

| Politică | Replicări | CV headway | Așteptare medie (s) | Așteptare în exces (s) | Episoade bunching | Hold mediu/cursă (s) | Timp mediu de cursă (s) |
|---|---:|---:|---:|---:|---:|---:|---:|
| no-control | 30 | 0.331 ± 0.008 | 340.5 ± 1.9 | 40.5 ± 1.9 | 3.20 ± 0.38 | 0.0 ± 0.0 | 1232.2 ± 3.2 |
| threshold(alpha=0.8,max=120s) | 30 | 0.255 ± 0.007 | 322.9 ± 1.3 | 22.9 ± 1.3 | 0.07 ± 0.09 | 57.7 ± 2.1 | 1281.6 ± 3.5 |
| threshold(alpha=0.6,max=120s) | 30 | 0.280 ± 0.006 | 328.0 ± 1.3 | 28.0 ± 1.3 | 0.27 ± 0.16 | 27.7 ± 1.9 | 1253.2 ± 3.2 |
| threshold(alpha=1,max=180s) | 30 | 0.135 ± 0.005 | 310.5 ± 0.5 | 10.5 ± 0.5 | 0.00 ± 0.00 | 205.9 ± 5.2 | 1425.9 ± 5.2 |
| daganzo(slack=60s,alpha=0.6,max=180s) | 30 | 0.145 ± 0.004 | 315.8 ± 0.5 | 15.8 ± 0.5 | 0.00 ± 0.00 | 357.7 ± 2.9 | 1581.3 ± 3.9 |
| daganzo(slack=20s,alpha=0.6,max=180s) | 30 | 0.164 ± 0.005 | 312.8 ± 0.6 | 12.8 ± 0.6 | 0.00 ± 0.00 | 197.5 ± 2.9 | 1420.2 ± 3.6 |
| daganzo(slack=30s,alpha=0.3,max=90s) | 30 | 0.221 ± 0.006 | 319.5 ± 1.0 | 19.5 ± 1.0 | 0.07 ± 0.09 | 124.0 ± 1.4 | 1349.4 ± 3.3 |

Diferențe pereche față de **no-control** (politică − bază, aceeași sămânță; medie ± IC 95%):

| Politică | Δ CV headway | Δ Așteptare medie (s) | Δ Așteptare în exces (s) | Δ Episoade bunching | Δ Hold mediu/cursă (s) | Δ Timp mediu de cursă (s) |
|---|---:|---:|---:|---:|---:|---:|
| threshold(alpha=0.8,max=120s) | -0.076 ± 0.004 | -17.6 ± 1.1 | -17.6 ± 1.1 | -3.13 ± 0.36 | +57.7 ± 2.1 | +49.4 ± 2.7 |
| threshold(alpha=0.6,max=120s) | -0.051 ± 0.004 | -12.5 ± 1.1 | -12.5 ± 1.1 | -2.93 ± 0.40 | +27.7 ± 1.9 | +21.0 ± 1.6 |
| threshold(alpha=1,max=180s) | -0.195 ± 0.007 | -30.0 ± 1.7 | -30.0 ± 1.7 | -3.20 ± 0.38 | +205.9 ± 5.2 | +193.7 ± 5.2 |
| daganzo(slack=60s,alpha=0.6,max=180s) | -0.186 ± 0.006 | -24.7 ± 1.7 | -24.7 ± 1.7 | -3.20 ± 0.38 | +357.7 ± 2.9 | +349.1 ± 3.3 |
| daganzo(slack=20s,alpha=0.6,max=180s) | -0.166 ± 0.005 | -27.7 ± 1.6 | -27.7 ± 1.6 | -3.20 ± 0.38 | +197.5 ± 2.9 | +188.0 ± 3.0 |
| daganzo(slack=30s,alpha=0.3,max=90s) | -0.109 ± 0.004 | -21.0 ± 1.2 | -21.0 ± 1.2 | -3.13 ± 0.36 | +124.0 ± 1.4 | +117.2 ± 2.3 |

- `threshold(alpha=1,max=180s)` obține o reducere de CV (−0,195) comparabilă cu `daganzo` implicit (−0,186) la
  ~jumătate din cost (+194 s față de +349 s).
- `daganzo(slack=20s)` păstrează cea mai mare parte din efect (−0,166) la +188 s.
- Un `alpha` mai mic la `threshold` (0,6) costă mai puțin (+21 s) dar corectează mai puțin (−0,051).
- Frontul „CV obținut vs. secunde pierdute" e aproximativ continuu: nu există o politică gratuită.

### E. Cerere ×1,0 (aceleași patru întârzieri)

| Politică | Replicări | CV headway | Așteptare medie (s) | Așteptare în exces (s) | Episoade bunching | Hold mediu/cursă (s) | Timp mediu de cursă (s) |
|---|---:|---:|---:|---:|---:|---:|---:|
| no-control | 30 | 0.287 ± 0.006 | 330.2 ± 1.4 | 30.2 ± 1.4 | 1.30 ± 0.31 | 0.0 ± 0.0 | 1116.6 ± 3.2 |
| threshold(alpha=0.8,max=120s) | 30 | 0.230 ± 0.005 | 318.8 ± 0.9 | 18.8 ± 0.9 | 0.00 ± 0.00 | 50.5 ± 2.3 | 1165.2 ± 3.2 |
| daganzo(slack=60s,alpha=0.6,max=180s) | 30 | 0.134 ± 0.004 | 315.3 ± 0.5 | 15.3 ± 0.5 | 0.00 ± 0.00 | 360.7 ± 2.5 | 1474.8 ± 3.8 |

Diferențe pereche față de **no-control** (politică − bază, aceeași sămânță; medie ± IC 95%):

| Politică | Δ CV headway | Δ Așteptare medie (s) | Δ Așteptare în exces (s) | Δ Episoade bunching | Δ Hold mediu/cursă (s) | Δ Timp mediu de cursă (s) |
|---|---:|---:|---:|---:|---:|---:|
| threshold(alpha=0.8,max=120s) | -0.057 ± 0.003 | -11.4 ± 0.8 | -11.4 ± 0.8 | -1.30 ± 0.31 | +50.5 ± 2.3 | +48.6 ± 2.3 |
| daganzo(slack=60s,alpha=0.6,max=180s) | -0.154 ± 0.005 | -14.9 ± 1.2 | -14.9 ± 1.2 | -1.30 ± 0.31 | +360.7 ± 2.5 | +358.2 ± 2.5 |

Efectul se păstrează la cerere mai mică (CV −0,057 la `threshold`, −0,154 la `daganzo`), cu mai puțin bunching
fără control (1,30 episoade față de 3,20), pentru că dwell-ul crește mai puțin cu întârzierea.

## 6. Limitări (cu sinceritate)

- **Cererea e presupusă.** Sosirile pasagerilor sunt Poisson cu rată constantă (1/min/stație × multiplicator),
  aceeași la toate stațiile, fără destinații, fără încărcare reală. Nu există numărători reale de pasageri
  (Tursib nu le publică în feed); rezultatele arată *direcția* și ordinul de mărime, nu predicții pentru Sibiu.
- **Rețea sintetică**: o linie dreaptă, regulată, fără semafoare, fără trafic comun, fără capete de linie
  cu timpi de întoarcere. Pe rețeaua reală (orar neregulat, mai multe tipare) efectul poate diferi.
- **Așteptarea măsurată e doar la stație.** Nu include timpul în plus petrecut în vehicul de pasagerii deja
  îmbarcați în timpul unei rețineri (costul real al holding-ului pentru ei). „Timp mediu de cursă" măsoară
  doar costul vehiculului; o analiză pe pasager (încărcare × hold) lipsește.
- **Fără depășire și fără capacitate**: un autobuz poate ajunge în fața celui din față dacă acesta e foarte
  întârziat (rar aici: în 4 din cele 90 de rulări din A); capacitatea vehiculului nu limitează îmbarcarea.
- **Tranzient de pornire**: în fereastra de 3 ore primul autobuz nu are lider și nu e reținut; reținerea
  `daganzo` crește de la 0 la regimul stabil (150 s) în primele curse, ceea ce întinde ușor intervalul mediu
  (~+8 s pe 600) și probabil explică o parte din creșterea așteptării medii din B și C. Un regim staționar
  curat ar necesita o fereastră mai lungă sau o încălzire excluse din metrică.
- **Perturbările sunt puține și fixe** (patru întârzieri de 240 s la aceeași stație). Nu am explorat
  perturbări aleatoare, căderi de vehicule sau variația cererii în timp.
- **Politicile nu sunt reglate** pe aceste date; valorile implicite sunt cele din specificație. §D arată că
  alte valori pot domina Pareto valorile implicite.
- Cuantila normală 1,96 la n = 30 (nu `t`) face intervalele cu ~4% mai înguste decât cu `t`.

## 7. Reproducere

```
dotnet test Tursib.Transit.Tests --filter "FullyQualifiedName~ExperimentRunnerTests"
dotnet run --project BusSimulator -- experiment --network synthetic ...   # comanda din §3
```

`ExperimentRunnerTests.Holding_ReducesHeadwayVariationAndBunching_AtTheCostOfTripTime` verifică în test (12
semințe, același scenariu) că ambele politici reduc CV și episoadele de bunching și că timpul de cursă crește.
