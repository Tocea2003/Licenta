# Holding pe linii Tursib reale (etapa 4B, continuare)

Același experiment ca în [stage4-holding.md](stage4-holding.md), dar pe orarul real din feed-ul GTFS Tursib în
loc de linia sintetică. Rulat local pe 2026-12-22 cu `BusSimulator experiment`. Tabelele sunt calculate de un
script din CSV-urile rulărilor, cu aceleași formule ca raportul CLI; seriile pe sămânță ale scenariului
de bază din §5 sunt în `docs/experiments/stage4-holding-real-lines.csv`. Decizia de proiectare e în
[ADR-010](../adr/010-holding-control-and-experiments.md).

**Actualizare 2026-12-23:** concluziile de folosit sunt cele din [stage4-holding-calibrated.md](stage4-holding-calibrated.md), cu
modelul calibrat pe poziții reale.

**Pe scurt**

- Cu modelul de cerere folosit până acum (1 pasager/min/stație), `threshold` ajută pe liniile 1 și 2 la vârf:
  așteptarea scade cu 10,3 ± 1,5 s, respectiv 18,6 ± 1,6 s, pentru +19,5 și +35,2 s pe cursă. Pe linia 5
  efectul e aproape nul (−1,6 ± 0,9 s).
- `daganzo` cu parametrii din specificație costă între 2,5 și 6 minute pe cursă. Pe linia 5 și pe linia 1 la
  prânz **nu scade așteptarea** în scenariul de bază (+5,0 ± 1,8 s și +0,3 ± 1,7 s).
- **Concluzia depinde de cererea presupusă.** Cu acel model cursele simulate durează cu 18–31% mai mult decât în
  orar. Dacă cererea e redusă până când durata simulată coincide cu orarul, bunching-ul aproape dispare,
  `threshold` câștigă cel mult 1,4 s, iar `daganzo` **crește** așteptarea pe toate liniile (§6).
- Deci: holding-ul reduce bunching-ul *acolo unde există*. Experimentul nu arată că la Sibiu există.

## 1. Datele și alegerea liniilor

Rețeaua este răspunsul `GET /api/twin/network?date=2026-12-16` (miercuri; 2451 curse, 175 tipare), salvat ca JSON.
Fișierul nu e în git (3,5 MB); SHA-256 `2004c9a7e6165ee8ae08e42f85f5250b572d3e252384c2373278a5ea31f60e8c`.

Am ales liniile după orar, nu după rezultate. Intervalele sunt cele programate la a doua stație de control:

| Scenariu | De ce | Curse | Stații | Interval mediu (min–max) | CV orar la stația de control | Tipare |
|---|---|---:|---:|---:|---:|---:|
| **L2**: linia 2, direcția 0, 06–09 | cele mai multe curse din rețea la vârf | 23 | 15–18 | 7,9 min (0–15) | 0,476 | 4 |
| **L1**: linia 1, direcția 0, 06–09 | a doua linie ca frecvență, un singur tipar | 18 | 22 | 10,2 min (0–15) | 0,324 | 1 |
| **L5**: linia 5, direcția 1, 06–09 | orar aproape regulat, cea mai apropiată de linia sintetică | 13 | 15 | 13,6 min (12–15) | 0,092 | 1 |
| **L1 prânz**: linia 1, direcția 0, 10–13 | contrast în afara vârfului, aceeași linie | 18 | 22 | 9,8 min (7–11) | 0,103 | 1 |

Ce diferă de linia sintetică:

- **Orarul e neregulat din construcție.** La vârf, liniile 1 și 2 au CV programat de 0,32 și 0,48; linia sintetică are 0.
- **Pe linia 1, vârful nu e mai des.** Sunt 18 curse și între 06 și 09, și între 10 și 13; prânzul e doar mai regulat.
- **Plecări dublate.** Unele curse pleacă în același minut cu alta (id terminat în `_D`, de exemplu linia 1 la
  07:10). Autobuzele merg împreună intenționat.
- **Tipare multiple.** Pe linia 2, cursele lungi încep cu 2–3 stații înaintea celor scurte, deci aceeași stație
  are alt index pe fiecare tipar.

## 2. Probleme găsite și corectate

Fișierul real s-a încărcat fără modificări, dar metricile și ținta de control presupuneau o linie cu un singur tipar
și intervale egale. Rezultatele inițiale pe liniile 1 și 2 erau greșite, fără nicio eroare afișată:

| Problemă | Efect (fără control, scenariul de bază) |
|---|---|
| Intervalele se calculau pe (index, stație), deci separat pentru fiecare tipar | L2: așteptare 803,7 s în loc de 481,3 s; 3,87 episoade în loc de 13,57 |
| O plecare dublată era comparată cu intervalul median și conta ca bunching | L1: 8,20 episoade în loc de 3,20 |
| Ținta politicii era intervalul față de cursa precedentă *a rutei*, chiar dacă aceea nu oprea în stație; dublurile erau reținute ca să fie despărțite | numai cu control |
| După o depășire, referința „așteptării în exces" nu mai era orarul | și pe linia sintetică: 39,7 → 40,5 s în scenariul A |
| Un `--perturb` pe o cursă din afara ferestrei era ignorat tăcut | acum e eroare |

Fiecare corecție are test de regresie. **Dinamica simulării nu s-a schimbat**: fără control, reținerile și timpii de
cursă sunt identici înainte și după, la toate semințele. Pe liniile cu un tipar și fără dubluri (L5, L1 prânz,
sintetic) sunt identice și rezultatele cu control, în afară de așteptarea în exces.

## 3. Ce înseamnă metricile pe un orar neregulat

Definițiile sunt cele din [stage4-holding.md §4](stage4-holding.md), cu intervalele măsurate acum pe stația fizică.

- **CV headway** nu mai are ținta 0: o zi perfect punctuală pe L2 are CV 0,483 (medie peste stații). Valoarea absolută
  nu se compară între linii; diferența pereche rămâne valabilă.
- **Abaterea față de orar** (metrică nouă): RMS al diferenței dintre intervalul realizat și cel programat, împărțit la
  intervalul programat mediu. E 0 pentru o zi punctuală. Pe o linie regulată e practic CV-ul.
- **Așteptarea medie** `E[H²]/(2·E[H])` presupune că pasagerii vin la întâmplare. La 8–15 minute între autobuze mulți
  se uită la orar, deci valoarea absolută e probabil supraestimată. Pentru pasagerii care vin după orar contează
  punctualitatea, pe care holding-ul o înrăutățește; metrica nu arată asta.
- **Media peste stații** dă aceeași pondere stațiilor de pe ramurile rare ale liniei 2, de aceea așteptarea programată
  e 427 s pe L2, deși pe trunchiul comun e 289 s.
- **Episoadele de bunching** folosesc pragul de 0,25 × intervalul programat al perechii: 45 s la un interval de 3
  minute, 225 s la unul de 15. Numărul nu se compară direct între linii.

## 4. Configurația și comenzile

Politicile, parametrii, regula stațiilor de control și modelul (zgomot, dwell, cerere) sunt cele din experimentul
sintetic. 30 de replicări (semințele 1–30), aceleași trageri aleatoare pentru toate politicile, IC 95%.

- **de bază**: cerere ×1,0, fără perturbări;
- **+180 s**: o întârziere la stația cu indexul 3 a cursei care pleacă cel mai aproape de mijlocul ferestrei;
- **cerere ×1,5**: fără perturbări.

```bash
export DOTNET_ROLL_FORWARD=Major
NET=network-2026-12-16.json   # GET {backend}/api/twin/network?date=2026-12-16
OUT=out; mkdir -p $OUT
dotnet build BusSimulator -c Release
run() { name=$1; shift; dotnet run --no-build -c Release --project BusSimulator -- experiment "$@" \
          --seeds 30 --out $OUT/$name.md --csv $OUT/$name.csv </dev/null; }
TUNE=none,threshold,threshold:0.6:120,threshold:1:180,daganzo,daganzo:20:0.6:180,daganzo:0:0.6:180

# nume, rută, direcție, fereastră, cursa întârziată
while read n r d from to trip; do
  set -- --network $NET --route $r --dir $d --from $from --to $to
  run $n-baza       "$@"                                                    # §5
  run $n-intarziere "$@" --perturb delay:$trip@3:180
  run $n-cerere     "$@" --demand 1.5
  run $n-redusa     "$@" --demand 0.15                                      # §6
  run $n-reglare    "$@" --perturb delay:$trip@3:180 --policies $TUNE       # §7
  run $n-confirmare "$@" --perturb delay:$trip@3:180 --policies $TUNE --seed 1001
done <<EOF
L1 1 0 06:00 09:00 1_27120_3_1_8
L2 2 0 06:00 09:00 2_27000_3_1_8
L5 5 1 06:00 09:00 5_27300_3_0_1
L1-pranz 1 0 10:00 13:00 1_41340_3_1_1
EOF

for rd in 1-1 2-1 3-0 3-1 5-0; do                                           # §5, alte direcții
  run alte-$rd --network $NET --route ${rd%-*} --dir ${rd#*-} --from 06:00 --to 09:00
done

set -- --network synthetic --route 1 --dir 0 --from 07:00 --to 10:00        # §8
run sintetic-baza "$@"
run sintetic-intarziere "$@" --perturb delay:T083000@3:180
run sintetic-cerere "$@" --demand 1.5

# seriile scenariului de bază într-un singur CSV
{ echo "line,$(head -1 $OUT/L1-baza.csv)"
  for n in L1 L2 L5 L1-pranz; do sed "1d; s/^/$n,/" $OUT/$n-baza.csv; done
} > docs/experiments/stage4-holding-real-lines.csv
```

## 5. Rezultate cu parametrii din experimentul sintetic

Rândul `no-control` dă valorile absolute; rândurile Δ sunt diferențe pereche față de el (medie ± IC 95%). O diferență
al cărei interval conține 0 nu e semnificativă.

### L1: linia 1, direcția 0, 06:00–09:00 (orar: CV 0,324, așteptare 337,3 s, cursă 1730 s)

| Scenariu | Politică | CV headway | Abatere față de orar | Așteptare medie (s) | Episoade bunching | Hold/cursă (s) | Timp de cursă (s) |
|---|---|---:|---:|---:|---:|---:|---:|
| de bază | no-control | 0.458 ± 0.010 | 0.230 ± 0.012 | 372.8 ± 3.5 | 3.20 ± 0.45 | 0.0 ± 0.0 | 2190.5 ± 5.3 |
| | Δ threshold | -0.031 ± 0.004 | -0.045 ± 0.005 | -10.3 ± 1.5 | -1.97 ± 0.44 | +33.5 ± 3.5 | +19.5 ± 3.5 |
| | Δ daganzo | -0.088 ± 0.007 | -0.061 ± 0.009 | -16.6 ± 2.4 | -2.87 ± 0.49 | +297.0 ± 2.6 | +261.7 ± 5.6 |
| +180 s | no-control | 0.489 ± 0.011 | 0.289 ± 0.014 | 382.9 ± 4.1 | 4.13 ± 0.48 | 0.0 ± 0.0 | 2205.1 ± 6.0 |
| | Δ threshold | -0.041 ± 0.004 | -0.060 ± 0.006 | -14.3 ± 1.7 | -2.80 ± 0.53 | +46.0 ± 3.8 | +26.4 ± 3.4 |
| | Δ daganzo | -0.101 ± 0.006 | -0.083 ± 0.009 | -22.0 ± 2.4 | -3.77 ± 0.51 | +307.7 ± 2.5 | +266.8 ± 5.6 |
| cerere ×1,5 | no-control | 0.565 ± 0.012 | 0.357 ± 0.013 | 414.6 ± 5.3 | 9.47 ± 1.00 | 0.0 ± 0.0 | 2517.1 ± 10.1 |
| | Δ threshold | -0.050 ± 0.006 | -0.062 ± 0.006 | -21.1 ± 2.7 | -3.33 ± 0.97 | +56.6 ± 3.5 | +4.7 ± 4.2 |
| | Δ daganzo | -0.122 ± 0.011 | -0.112 ± 0.013 | -38.2 ± 4.6 | -6.03 ± 1.00 | +287.1 ± 2.9 | +185.1 ± 13.1 |

Ambele politici reduc semnificativ neregularitatea, așteptarea și episoadele. `threshold` obține 62% din câștigul de
așteptare al lui `daganzo` cu 7% din costul lui. La cerere ×1,5, `threshold` aproape nu mai costă timp (+4,7 s):
intervalele mai egale scurtează îmbarcările lungi ale autobuzelor întârziate.

### L2: linia 2, direcția 0, 06:00–09:00 (orar: CV 0,483, așteptare 427,0 s, cursă 1526,5 s)

| Scenariu | Politică | CV headway | Abatere față de orar | Așteptare medie (s) | Episoade bunching | Hold/cursă (s) | Timp de cursă (s) |
|---|---|---:|---:|---:|---:|---:|---:|
| de bază | no-control | 0.666 ± 0.007 | 0.284 ± 0.009 | 481.3 ± 2.6 | 13.57 ± 1.23 | 0.0 ± 0.0 | 1805.9 ± 5.4 |
| | Δ threshold | -0.058 ± 0.005 | -0.064 ± 0.008 | -18.6 ± 1.6 | -9.10 ± 1.34 | +64.9 ± 3.4 | +35.2 ± 2.9 |
| | Δ daganzo | -0.111 ± 0.006 | -0.055 ± 0.013 | -29.7 ± 2.1 | -7.60 ± 1.17 | +263.3 ± 4.3 | +223.7 ± 5.8 |
| +180 s | no-control | 0.657 ± 0.007 | 0.293 ± 0.010 | 478.1 ± 2.4 | 13.60 ± 1.17 | 0.0 ± 0.0 | 1808.0 ± 5.4 |
| | Δ threshold | -0.071 ± 0.005 | -0.084 ± 0.008 | -22.4 ± 1.7 | -9.60 ± 1.23 | +62.6 ± 3.6 | +34.6 ± 2.3 |
| | Δ daganzo | -0.101 ± 0.006 | -0.054 ± 0.012 | -26.3 ± 1.9 | -7.37 ± 1.23 | +264.7 ± 4.1 | +231.7 ± 5.5 |
| cerere ×1,5 | no-control | 0.753 ± 0.010 | 0.408 ± 0.013 | 514.6 ± 4.4 | 27.43 ± 2.21 | 0.0 ± 0.0 | 2029.5 ± 10.3 |
| | Δ threshold | -0.052 ± 0.007 | -0.062 ± 0.014 | -19.4 ± 2.9 | -14.07 ± 1.99 | +97.2 ± 3.5 | +24.4 ± 5.8 |
| | Δ daganzo | -0.146 ± 0.008 | -0.108 ± 0.015 | -47.2 ± 3.5 | -14.87 ± 1.86 | +257.0 ± 4.6 | +153.3 ± 11.4 |

Linia cu cel mai mare efect. `daganzo` scade mai mult așteptarea, dar în scenariul de bază **nu bate** `threshold` la
episoade, iar abaterea față de orar scade similar; cauza probabilă e slack-ul de 60 s, mare față de intervalele de 3–5
minute (cu slack mai mic, §7, ambele se îmbunătățesc). Întârzierea de 180 s aproape nu schimbă linia fără control: aici
mută o cursă într-un orar deja foarte neregulat.

### L5: linia 5, direcția 1, 06:00–09:00 (orar: CV 0,092, așteptare 411,0 s, cursă 1190 s)

| Scenariu | Politică | CV headway | Abatere față de orar | Așteptare medie (s) | Episoade bunching | Hold/cursă (s) | Timp de cursă (s) |
|---|---|---:|---:|---:|---:|---:|---:|
| de bază | no-control | 0.164 ± 0.011 | 0.126 ± 0.012 | 421.0 ± 2.1 | 0.00 ± 0.00 | 0.0 ± 0.0 | 1558.5 ± 6.2 |
| | Δ threshold | -0.009 ± 0.005 | -0.010 ± 0.005 | -1.6 ± 0.9 | +0.00 ± 0.00 | +4.2 ± 1.8 | +3.8 ± 1.6 |
| | Δ daganzo | -0.067 ± 0.010 | -0.053 ± 0.010 | +5.0 ± 1.8 | +0.00 ± 0.00 | +313.1 ± 3.9 | +317.3 ± 4.4 |
| +180 s | no-control | 0.185 ± 0.013 | 0.168 ± 0.014 | 424.7 ± 2.5 | 0.00 ± 0.00 | 0.0 ± 0.0 | 1571.2 ± 6.1 |
| | Δ threshold | -0.019 ± 0.007 | -0.019 ± 0.007 | -3.6 ± 1.6 | +0.00 ± 0.00 | +9.5 ± 2.5 | +8.8 ± 2.3 |
| | Δ daganzo | -0.090 ± 0.011 | -0.086 ± 0.011 | +1.3 ± 2.4 | +0.00 ± 0.00 | +309.2 ± 4.1 | +314.0 ± 4.6 |
| cerere ×1,5 | no-control | 0.205 ± 0.016 | 0.171 ± 0.016 | 429.2 ± 3.6 | 0.20 ± 0.17 | 0.0 ± 0.0 | 1759.0 ± 6.8 |
| | Δ threshold | -0.021 ± 0.008 | -0.023 ± 0.008 | -4.8 ± 2.1 | -0.20 ± 0.17 | +9.5 ± 2.9 | +8.2 ± 2.7 |
| | Δ daganzo | -0.098 ± 0.014 | -0.091 ± 0.014 | -2.6 ± 3.4 | -0.20 ± 0.17 | +312.7 ± 4.5 | +318.9 ± 5.7 |

**Aici holding-ul nu e util.** Practic nu există bunching de eliminat. `threshold` aproape nu intervine, iar
câștigul lui e de câteva secunde. `daganzo` face intervalele mai egale, dar adaugă peste 5 minute la o cursă de ~26
de minute, iar așteptarea crește (de bază) sau nu se schimbă semnificativ (celelalte două).

### L1 prânz: linia 1, direcția 0, 10:00–13:00 (orar: CV 0,103, așteptare 296,0 s, cursă 1730 s)

| Scenariu | Politică | CV headway | Abatere față de orar | Așteptare medie (s) | Episoade bunching | Hold/cursă (s) | Timp de cursă (s) |
|---|---|---:|---:|---:|---:|---:|---:|
| de bază | no-control | 0.223 ± 0.012 | 0.173 ± 0.012 | 309.3 ± 2.2 | 0.53 ± 0.26 | 0.0 ± 0.0 | 2120.6 ± 6.4 |
| | Δ threshold | -0.029 ± 0.005 | -0.030 ± 0.006 | -4.9 ± 1.1 | -0.53 ± 0.26 | +17.7 ± 2.5 | +16.7 ± 2.4 |
| | Δ daganzo | -0.049 ± 0.009 | -0.063 ± 0.009 | +0.3 ± 1.7 | -0.53 ± 0.26 | +353.0 ± 3.2 | +356.4 ± 3.4 |
| +180 s | no-control | 0.269 ± 0.013 | 0.243 ± 0.013 | 316.9 ± 2.8 | 1.57 ± 0.44 | 0.0 ± 0.0 | 2134.9 ± 7.0 |
| | Δ threshold | -0.032 ± 0.005 | -0.045 ± 0.005 | -6.4 ± 1.3 | -1.33 ± 0.40 | +31.9 ± 2.9 | +26.1 ± 3.0 |
| | Δ daganzo | -0.083 ± 0.010 | -0.107 ± 0.009 | -5.9 ± 2.2 | -1.50 ± 0.41 | +345.4 ± 2.8 | +344.2 ± 3.4 |
| cerere ×1,5 | no-control | 0.305 ± 0.019 | 0.258 ± 0.018 | 327.0 ± 4.6 | 3.23 ± 0.75 | 0.0 ± 0.0 | 2351.9 ± 9.6 |
| | Δ threshold | -0.059 ± 0.010 | -0.061 ± 0.010 | -14.5 ± 2.8 | -2.37 ± 0.67 | +32.5 ± 3.7 | +18.3 ± 3.8 |
| | Δ daganzo | -0.095 ± 0.013 | -0.110 ± 0.013 | -13.3 ± 3.6 | -2.80 ± 0.74 | +347.1 ± 4.4 | +339.2 ± 7.0 |

`threshold` ajută modest. `daganzo` nu schimbă așteptarea în scenariul de bază (+0,3 ± 1,7 s) și costă aproape 6 minute.

### Celelalte direcții ale liniilor 1, 2, 3 și 5 (scenariul de bază, 06:00–09:00)

L1 și L2 au fost alese după frecvență, dar s-au dovedit și cele mai favorabile pentru holding la vârf. Restul:

| Linie/direcție | CV orar | CV fără control | Politică | Δ CV headway | Δ Așteptare medie (s) | Δ Episoade bunching | Δ Timp de cursă (s) |
|---|---:|---:|---|---:|---:|---:|---:|
| 1/1 | 0.272 | 0.446 ± 0.014 | threshold | -0.014 ± 0.004 | -5.6 ± 1.6 | -1.03 ± 0.27 | +30.0 ± 3.7 |
|  |  |  | daganzo | -0.069 ± 0.007 | -14.1 ± 3.3 | -1.17 ± 0.41 | +332.5 ± 5.2 |
| 2/1 | 0.331 | 0.439 ± 0.009 | threshold | -0.013 ± 0.003 | -4.3 ± 1.2 | -0.93 ± 0.30 | +11.1 ± 2.1 |
|  |  |  | daganzo | -0.059 ± 0.007 | -0.4 ± 2.4 | -1.23 ± 0.24 | +362.2 ± 2.7 |
| 3/0 | 0.199 | 0.225 ± 0.005 | threshold | -0.000 ± 0.001 | -0.1 ± 0.1 | +0.00 ± 0.00 | +0.6 ± 0.6 |
|  |  |  | daganzo | -0.039 ± 0.003 | +8.5 ± 0.8 | +0.00 ± 0.00 | +286.5 ± 3.0 |
| 3/1 | 0.187 | 0.248 ± 0.009 | threshold | -0.003 ± 0.001 | -0.5 ± 0.3 | +0.00 ± 0.00 | +3.6 ± 1.5 |
|  |  |  | daganzo | -0.057 ± 0.006 | +5.9 ± 1.5 | +0.00 ± 0.00 | +279.0 ± 3.6 |
| 5/0 | 0.154 | 0.189 ± 0.005 | threshold | -0.000 ± 0.000 | -0.1 ± 0.1 | +0.00 ± 0.00 | +0.3 ± 0.3 |
|  |  |  | daganzo | -0.035 ± 0.004 | +5.2 ± 0.9 | +0.00 ± 0.00 | +308.5 ± 2.1 |

Pe 3/0 și 5/0 `threshold` nu are efect semnificativ asupra așteptării, iar pe 3/1 câștigă o jumătate de secundă.
`daganzo` crește așteptarea pe toate trei și nu o schimbă pe 2/1.

### Contează ce cursă întârzie?

Da. O primă încercare, cu alte curse alese de mână, a arătat că rezultatul depinde de cursă; de aceea scenariul din
tabele folosește o regulă fixă (§4), iar aici l-am repetat întârziind pe rând fiecare cursă din fereastră (72 de rulări × 30 de semințe). Δ așteptare
medie față de no-control, minim / median / maxim peste cursa aleasă:

| Scenariu | Curse | threshold (s) | daganzo (s) |
|---|---:|---:|---:|
| L1 | 18 | −19,1 / −12,3 / −6,0 | −28,5 / −19,1 / −6,5 |
| L2 | 23 | −24,6 / −19,9 / −7,3 | −37,6 / −30,8 / −23,2 |
| L5 | 13 | −6,6 / −4,0 / −0,8 | −3,4 / +0,6 / +3,6 |
| L1 prânz | 18 | −10,8 / −8,9 / −5,2 | −10,5 / −6,2 / −2,6 |

Semnul nu depinde de cursa aleasă, cu excepția lui `daganzo` pe L5 (3 curse cu scădere semnificativă, 4 cu creștere).
Mărimea variază însă mult (de la 1,6 ori la `daganzo` pe L2 până la 8 ori la `threshold` pe L5), deci cifra dintr-un singur scenariu cu întârziere e orientativă.

### Merită pentru pasager?

Un pasager câștigă la așteptare și pierde în vehicul. Dacă parcurge o fracțiune *f* din linie, câștigă net numai dacă
*f* < −Δ așteptare / Δ timp de cursă (aproximativ, cu reținerile repartizate uniform):

| Politică | L1 | L2 | L5 | L1 prânz |
|---|---:|---:|---:|---:|
| threshold, de bază | 53% | 53% | 42% | 29% |
| threshold, cerere ×1,5 | toți | 80% | 59% | 79% |
| daganzo, de bază | 6% | 13% | nimeni | nimeni |
| daganzo, cerere ×1,5 | 21% | 31% | 1% (nesemnificativ) | 4% |

`daganzo` cu parametrii din specificație e în defavoarea aproape oricărui pasager.

## 6. Cât depinde rezultatul de cererea presupusă

Orarul Tursib prevede 10 s de staționare în fiecare stație. Modelul dă 6 s + 2,5 s × pasageri, iar la 1 pasager/min și
un autobuz la 10 minute urcă ~10 pasageri în *fiecare* stație, adică ~31 s de staționare și peste 200 de urcări pe
cursă. De aceea cursele simulate durează mai mult decât în orar: 2190 s față de 1730 s pe L1 (+27%), +18% pe L2, +31%
pe L5, +23% pe L1 la prânz.

Cu cererea ×0,15 (~1,5 pasageri pe stație, staționare ~10 s) durata simulată coincide cu orarul la ±1,1%. Nu e o
calibrare pe date reale, ci aproximativ cererea care face modelul compatibil cu orarul, la acești parametri de staționare:

| Scenariu | Politică | CV headway | Abatere față de orar | Așteptare medie (s) | Episoade bunching | Hold/cursă (s) | Timp de cursă (s) |
|---|---|---:|---:|---:|---:|---:|---:|
| L1 | no-control | 0.333 ± 0.004 | 0.079 ± 0.005 | 339.2 ± 1.0 | 0.00 ± 0.00 | 0.0 ± 0.0 | 1730.9 ± 4.4 |
| | Δ threshold | -0.001 ± 0.001 | -0.002 ± 0.001 | -0.2 ± 0.1 | +0.00 ± 0.00 | +1.3 ± 0.6 | +1.3 ± 0.6 |
| | Δ daganzo | -0.028 ± 0.003 | +0.028 ± 0.006 | +3.6 ± 0.6 | +0.00 ± 0.00 | +296.8 ± 3.3 | +296.8 ± 3.4 |
| L2 | no-control | 0.503 ± 0.004 | 0.093 ± 0.004 | 432.3 ± 1.2 | 0.60 ± 0.35 | 0.0 ± 0.0 | 1513.2 ± 5.1 |
| | Δ threshold | -0.006 ± 0.002 | -0.007 ± 0.002 | -1.4 ± 0.4 | -0.50 ± 0.35 | +5.9 ± 1.2 | +5.9 ± 1.2 |
| | Δ daganzo | -0.012 ± 0.003 | +0.046 ± 0.005 | +1.9 ± 0.8 | +1.17 ± 0.60 | +286.8 ± 2.2 | +286.2 ± 2.2 |
| L5 | no-control | 0.123 ± 0.005 | 0.077 ± 0.007 | 414.2 ± 1.0 | 0.00 ± 0.00 | 0.0 ± 0.0 | 1202.8 ± 4.7 |
| | Δ threshold | -0.001 ± 0.001 | -0.001 ± 0.001 | -0.1 ± 0.1 | +0.00 ± 0.00 | +0.4 ± 0.5 | +0.4 ± 0.5 |
| | Δ daganzo | -0.038 ± 0.004 | -0.014 ± 0.006 | +10.3 ± 0.6 | +0.00 ± 0.00 | +313.9 ± 3.5 | +314.7 ± 3.5 |
| L1 prânz | no-control | 0.142 ± 0.005 | 0.091 ± 0.006 | 299.2 ± 0.7 | 0.00 ± 0.00 | 0.0 ± 0.0 | 1726.4 ± 5.8 |
| | Δ threshold | -0.003 ± 0.002 | -0.004 ± 0.002 | -0.3 ± 0.2 | +0.00 ± 0.00 | +2.8 ± 1.0 | +2.8 ± 1.0 |
| | Δ daganzo | -0.002 ± 0.004 | -0.014 ± 0.005 | +8.2 ± 0.4 | +0.00 ± 0.00 | +350.8 ± 2.0 | +351.5 ± 2.0 |

- Fără control, episoadele dispar pe trei din patru scenarii (rămân 0,60 pe L2). Mecanismul care produce bunching (autobuzul întârziat
  adună mai mulți pasageri) e aproape oprit.
- `threshold` câștigă între 0,1 și 1,4 s. E inofensiv: când nu are ce corecta, aproape nu reține.
- `daganzo` **crește** așteptarea pe toate liniile și costă tot ~5 minute pe cursă. Pe L2 crește și episoadele, și
  abaterea față de orar.

## 7. Reglarea parametrilor (separat de rezultatele de mai sus)

Parametrii din §5 au fost aleși pe linia sintetică. Aici am încercat șase variante în scenariul „+180 s". Fiind alese
privind rezultatele, le-am verificat pe **30 de semințe noi** (1001–1030), coloanele „confirmare".

**L1**

| Politică | Δ Așteptare medie (s) | Δ Episoade bunching | Δ Timp de cursă (s) | confirmare: Δ Așteptare (s) | confirmare: Δ Timp de cursă (s) |
|---|---:|---:|---:|---:|---:|
| threshold(alpha=0.8,max=120s) | -14.3 ± 1.7 | -2.80 ± 0.53 | +26.4 ± 3.4 | -13.5 ± 2.1 | +23.1 ± 3.0 |
| threshold(alpha=0.6,max=120s) | -5.9 ± 0.9 | -1.10 ± 0.44 | +7.9 ± 1.5 | -6.0 ± 1.3 | +7.5 ± 2.1 |
| threshold(alpha=1,max=180s) | -30.7 ± 2.8 | -3.97 ± 0.49 | +138.1 ± 6.3 | -29.1 ± 3.7 | +133.1 ± 7.3 |
| daganzo(slack=60s,alpha=0.6,max=180s) | -22.0 ± 2.4 | -3.77 ± 0.51 | +266.8 ± 5.6 | -21.7 ± 3.3 | +260.4 ± 6.6 |
| daganzo(slack=20s,alpha=0.6,max=180s) | -26.5 ± 2.5 | -3.97 ± 0.51 | +131.6 ± 4.5 | -25.2 ± 3.2 | +127.4 ± 4.7 |
| daganzo(slack=0s,alpha=0.6,max=180s) | -26.2 ± 2.4 | -3.93 ± 0.53 | +66.2 ± 3.3 | -24.8 ± 3.0 | +64.0 ± 3.7 |

**L2**

| Politică | Δ Așteptare medie (s) | Δ Episoade bunching | Δ Timp de cursă (s) | confirmare: Δ Așteptare (s) | confirmare: Δ Timp de cursă (s) |
|---|---:|---:|---:|---:|---:|
| threshold(alpha=0.8,max=120s) | -22.4 ± 1.7 | -9.60 ± 1.23 | +34.6 ± 2.3 | -22.6 ± 1.6 | +34.1 ± 3.3 |
| threshold(alpha=0.6,max=120s) | -13.4 ± 1.3 | -6.07 ± 1.26 | +16.7 ± 2.0 | -13.2 ± 1.0 | +16.0 ± 2.5 |
| threshold(alpha=1,max=180s) | -34.0 ± 2.1 | -10.17 ± 1.25 | +157.0 ± 7.6 | -32.4 ± 1.8 | +157.5 ± 6.3 |
| daganzo(slack=60s,alpha=0.6,max=180s) | -26.3 ± 1.9 | -7.37 ± 1.23 | +231.7 ± 5.5 | -24.8 ± 1.6 | +233.8 ± 5.0 |
| daganzo(slack=20s,alpha=0.6,max=180s) | -30.0 ± 1.9 | -10.33 ± 1.37 | +113.2 ± 4.0 | -29.0 ± 1.8 | +112.8 ± 3.9 |
| daganzo(slack=0s,alpha=0.6,max=180s) | -26.9 ± 1.7 | -9.87 ± 1.17 | +66.7 ± 3.2 | -26.5 ± 1.7 | +66.5 ± 3.4 |

**L5**

| Politică | Δ Așteptare medie (s) | Δ Episoade bunching | Δ Timp de cursă (s) | confirmare: Δ Așteptare (s) | confirmare: Δ Timp de cursă (s) |
|---|---:|---:|---:|---:|---:|
| threshold(alpha=0.8,max=120s) | -3.6 ± 1.6 | +0.00 ± 0.00 | +8.8 ± 2.3 | -3.2 ± 1.5 | +8.2 ± 2.7 |
| threshold(alpha=0.6,max=120s) | -0.3 ± 0.4 | +0.00 ± 0.00 | +0.4 ± 0.6 | -0.5 ± 0.5 | +0.9 ± 0.8 |
| threshold(alpha=1,max=180s) | -5.9 ± 2.4 | +0.00 ± 0.00 | +116.3 ± 9.3 | -4.0 ± 2.1 | +120.2 ± 8.3 |
| daganzo(slack=60s,alpha=0.6,max=180s) | +1.3 ± 2.4 | +0.00 ± 0.00 | +314.0 ± 4.6 | +3.0 ± 2.0 | +317.1 ± 4.0 |
| daganzo(slack=20s,alpha=0.6,max=180s) | -5.9 ± 2.2 | +0.00 ± 0.00 | +133.6 ± 5.8 | -4.4 ± 2.0 | +136.0 ± 4.1 |
| daganzo(slack=0s,alpha=0.6,max=180s) | -8.3 ± 2.1 | +0.00 ± 0.00 | +57.7 ± 4.9 | -7.2 ± 1.8 | +58.3 ± 3.9 |

**L1 prânz**

| Politică | Δ Așteptare medie (s) | Δ Episoade bunching | Δ Timp de cursă (s) | confirmare: Δ Așteptare (s) | confirmare: Δ Timp de cursă (s) |
|---|---:|---:|---:|---:|---:|
| threshold(alpha=0.8,max=120s) | -6.4 ± 1.3 | -1.33 ± 0.40 | +26.1 ± 3.0 | -6.0 ± 0.8 | +23.8 ± 3.2 |
| threshold(alpha=0.6,max=120s) | -2.2 ± 0.8 | -1.00 ± 0.40 | +7.0 ± 1.7 | -2.0 ± 0.5 | +6.4 ± 2.0 |
| threshold(alpha=1,max=180s) | -12.9 ± 2.4 | -1.50 ± 0.41 | +148.9 ± 7.1 | -13.5 ± 1.5 | +143.9 ± 7.2 |
| daganzo(slack=60s,alpha=0.6,max=180s) | -5.9 ± 2.2 | -1.50 ± 0.41 | +344.2 ± 3.4 | -6.6 ± 1.6 | +339.4 ± 5.3 |
| daganzo(slack=20s,alpha=0.6,max=180s) | -11.1 ± 2.1 | -1.50 ± 0.41 | +149.9 ± 3.8 | -11.4 ± 1.3 | +147.0 ± 4.1 |
| daganzo(slack=0s,alpha=0.6,max=180s) | -11.9 ± 2.0 | -1.50 ± 0.41 | +66.0 ± 3.7 | -11.9 ± 1.2 | +64.9 ± 3.9 |

- **Slack-ul e problema politicii `daganzo`.** Fără el (`slack=0`) așteptarea scade cel puțin la fel de mult pe toate cele
  patru scenarii, la 58–67 s pe cursă în loc de 232–344 s. Pe L5 semnul se inversează: de la +1,3 la −8,3 s. Concluzia
  rezistă pe semințele noi.
- `threshold(alpha=1,max=180s)` dă cea mai mare scădere pe L1, L2 și L1 prânz, dar costă 2,3–2,6 minute în plus pe cursă.
- Pentru fiecare secundă pierdută pe cursă, `threshold(alpha=0.8)` rămâne printre cele mai eficiente variante, cu un
  câștig absolut mai mic.
- Variantele au fost comparate numai la cerere ×1,0; §6 se aplică și lor.

## 8. Comparație cu linia sintetică

Aceleași trei scenarii pe linia sintetică (12 stații, 600 s, cerere ×1,0 în primele două):

| Scenariu | Politică | CV headway | Abatere față de orar | Așteptare medie (s) | Episoade bunching | Hold/cursă (s) | Timp de cursă (s) |
|---|---|---:|---:|---:|---:|---:|---:|
| de bază | no-control | 0.088 ± 0.006 | 0.088 ± 0.006 | 302.8 ± 0.5 | 0.00 ± 0.00 | 0.0 ± 0.0 | 1068.4 ± 3.4 |
| | Δ threshold | -0.002 ± 0.001 | -0.002 ± 0.001 | -0.2 ± 0.1 | +0.00 ± 0.00 | +0.8 ± 0.5 | +0.8 ± 0.5 |
| | Δ daganzo | -0.028 ± 0.006 | -0.019 ± 0.006 | +6.9 ± 0.4 | +0.00 ± 0.00 | +358.3 ± 1.5 | +355.7 ± 1.5 |
| +180 s | no-control | 0.139 ± 0.010 | 0.139 ± 0.009 | 307.0 ± 1.0 | 0.07 ± 0.09 | 0.0 ± 0.0 | 1077.8 ± 3.3 |
| | Δ threshold | -0.019 ± 0.003 | -0.019 ± 0.003 | -2.0 ± 0.4 | -0.07 ± 0.09 | +8.5 ± 1.8 | +8.2 ± 1.8 |
| | Δ daganzo | -0.069 ± 0.008 | -0.061 ± 0.008 | +3.1 ± 0.9 | -0.07 ± 0.09 | +355.1 ± 1.6 | +352.4 ± 1.5 |
| cerere ×1,5 | no-control | 0.107 ± 0.008 | 0.107 ± 0.008 | 304.0 ± 0.7 | 0.03 ± 0.07 | 0.0 ± 0.0 | 1180.0 ± 3.1 |
| | Δ threshold | -0.006 ± 0.003 | -0.006 ± 0.003 | -0.6 ± 0.4 | -0.03 ± 0.07 | +1.9 ± 0.8 | +1.9 ± 0.8 |
| | Δ daganzo | -0.043 ± 0.007 | -0.035 ± 0.007 | +5.4 ± 0.7 | -0.03 ± 0.07 | +360.5 ± 1.7 | +356.2 ± 1.8 |

- **Se confirmă**: `threshold` e ieftin și nu crește așteptarea nicăieri; `daganzo` cu slack de 60 s costă ~5–6 minute; ambele
  reduc CV-ul; `daganzo` crește așteptarea când perturbarea e mică.
- **Diferă**: fără nicio perturbare, L1 și L2 au deja 3,2 și 13,6 episoade, linia sintetică are 0. Cauze probabile:
  liniile reale sunt mai lungi (15–22 de stații față de 12), iar intervalele scurte din orar se închid ușor. Efectul lui `threshold` e deci mai
  mare acolo decât pe linia sintetică în același scenariu (−10,3 și −18,6 s față de −0,2 s).
- **Pe liniile 3 și 5** rezultatul seamănă cu cel sintetic neperturbat: nimic de corectat.
- Reducerile mari din scenariul sintetic A (CV −23% și −56%) veneau din patru întârzieri de 240 s injectate și cerere ×1,5.
  Pe liniile reale, în scenariul de bază, CV scade cu 5–13% (`threshold`) și 17–41% (`daganzo`).

## 9. Limitări

- **Modelul nu e calibrat pe Sibiu.** Cererea, îmbarcarea și zgomotul timpilor de mers sunt presupuse. §6 arată că
  cererea singură decide dacă holding-ul are vreun rost. Sunt necesare poziții reale înregistrate și numărători de pasageri.
- **Zgomot independent**: nu există trafic, semafoare sau întârzieri corelate între autobuze. Timpul de mers pleacă de la
  cel din orar, rotunjit la minut.
- **Fiecare cursă pleacă la ora din orar.** Nu se modelează întârzierea adusă de vehicul din cursa anterioară și nici
  autobuzele care ar aștepta ora de plecare când sunt în avans.
- **Costul lui `daganzo` asupra parcului** nu e evaluat: 4–6 minute în plus pe cursă pot cere un autobuz suplimentar.
- **Fără capacitate**: exact motivul pentru care există dublurile. Simularea le tratează ca pe un autobuz obișnuit aproape gol.
- **Fereastra** pornește cu linia goală: primul autobuz nu are lider, iar reținerea `daganzo` crește de la 0 în primele curse.
- **O singură zi de orar** (miercuri). Sâmbăta și restul liniilor nu au fost rulate; ele circulă mai rar.
- IC folosesc 1,96 la n = 30 (cu ~4% mai înguste decât cu `t`) și descriu doar variația simulării, nu incertitudinea
  modelului. Nu s-a corectat pentru comparații multiple.
