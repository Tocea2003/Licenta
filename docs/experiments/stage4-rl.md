# Holding învățat prin reinforcement learning, comparat cu regulile clasice (etapa 4E)

Întrebarea: poate un agent care învață în simulator să rețină autobuzele mai bine decât regulile clasice (prag, Daganzo)?
**Răspuns scurt:** da, dar cu puțin. Pentru w ≥ 0,1 agentul e în general la fel de bun sau mai bun decât regulile clasice
reglate pe aceleași date, de obicei cu 1–6 s pe un obiectiv de câteva sute de secunde. Când timpul de cursă contează
foarte puțin (w = 0,05), pragul clasic câștigă mai des. Totul e **simulare** pe modelul calibrat într-o singură seară
([stage4-holding-calibrated.md](stage4-holding-calibrated.md)), nu o prognoză pentru Sibiu.

Decizia și alternativele sunt în [ADR-014](../adr/014-learned-holding.md).

## Obiectivul

Holding-ul scurtează așteptarea și lungește cursa, deci politicile se compară pe un singur număr:

`J = așteptarea medie + w · durata medie a cursei`

`w` spune cât cântărește o secundă în plus pe cursă. Dacă o secundă de așteptare și una în autobuz valorează la fel, `w`
e aproximativ fracțiunea de linie pe care o parcurge un pasager mediu. Pentru Sibiu nu o cunoaștem, așa că am rulat
patru valori: 0,05, 0,1, 0,2 și 0,3. Tabelele detaliate sunt pentru 0,1.

## Agentul

- **Ce vede** la fiecare stație de control (prima, ~1/3 și ~2/3 din traseu): intervalul față de autobuzul din față, cât de
  mare e golul spre cel din spate, întârzierea și unde se află pe linie.
- **Ce decide:** reținerea `H · (g0 + g1·(1 − h/H) + g2·e + g3·d/H)`, limitată la 0–180 s. Regula cu prag și Daganzo fără slack
  sunt cazuri particulare, deci comparația e cinstită: agentul le putea regăsi. Are 12 parametri.
- **Cum învață:** căutare directă a politicii prin metoda entropiei încrucișate (Rubinstein, 1999; Mannor et al., 2003), o
  metodă de reinforcement learning fără gradient. Pornește de la „nu reține niciodată”; la fiecare din cele 20 de iterații
  încearcă 48 de politici pe 40 de episoade simulate și se mută spre cele mai bune 8.
- **Date separate:** antrenarea folosește doar liniile 1 și 2 (06–09), pe semințe proprii. Regulile clasice sunt reglate pe o
  grilă, iar iterația agentului e aleasă, pe alte 100 de semințe de validare. Rezultatele de mai jos sunt pe 200 de semințe
  de test (de la 10 001), inclusiv pe liniile 5 și 11 și pe prânz, nevăzute la antrenare. Toate politicile văd aceleași
  trageri aleatoare, deci diferențele sunt pereche.

## Rezultate pe modelul calibrat, w = 0,1

Schimbarea așteptării medii / a duratei cursei, în secunde, față de „fără control”:

| Linie | Așteptare fără control (s) | prag | Daganzo | RL |
|---|---:|---:|---:|---:|
| 1 | 400 | −15,1 / +95 | −16,6 / +116 | −17,5 / +69 |
| 2 | 479 | −17,9 / +112 | −17,0 / +122 | −14,0 / +77 |
| 5 (nevăzută) | 475 | −18,8 / +79 | −21,5 / +115 | −16,2 / +53 |
| 11 (nevăzută) | 552 | −16,9 / +75 | −18,5 / +108 | −14,3 / +60 |
| 1, prânz (nevăzut) | 369 | −16,0 / +105 | −19,0 / +124 | −19,4 / +70 |

Diferența de obiectiv `J`, agent minus cealaltă politică, în secunde, ± IC 95% (**negativ = agentul e mai bun**):

| Linie | fără control | prag | Daganzo | prag, fără prima stație | Daganzo, fără prima stație |
|---|---:|---:|---:|---:|---:|
| 1 | −10,6 ± 1,1 | −5,0 ± 1,4 | −5,7 ± 1,3 | −1,9 ± 0,4 | −2,2 ± 0,3 |
| 2 | −6,3 ± 1,1 | +0,5 ± 0,7 | −1,5 ± 0,7 | −0,9 ± 0,7 | −2,6 ± 0,7 |
| 5 (nevăzută) | −10,9 ± 1,6 | +0,0 ± 1,0 | −0,9 ± 1,1 | −0,8 ± 0,5 | −0,3 ± 0,3 |
| 11 (nevăzută) | −8,3 ± 1,7 | +1,2 ± 1,0 | −0,6 ± 1,3 | −0,2 ± 0,6 | −1,0 ± 0,4 |
| 1, prânz (nevăzut) | −12,3 ± 1,4 | −6,8 ± 1,6 | −5,7 ± 1,5 | −2,9 ± 0,4 | −2,4 ± 0,3 |

Coeficientul de variație al intervalelor (schimbare față de „fără control”):

| Linie | CV fără control | prag | RL |
|---|---:|---:|---:|
| 1 | 0,54 | −0,054 | −0,057 |
| 2 | 0,65 | −0,063 | −0,048 |
| 5 (nevăzută) | 0,38 | −0,071 | −0,059 |
| 11 (nevăzută) | 0,50 | −0,047 | −0,036 |
| 1, prânz (nevăzut) | 0,49 | −0,069 | −0,075 |

Agentul obține o reducere a așteptării apropiată de cea a pragului, dar cu curse mai scurte: +53…+77 s față de +75…+112 s.

## De unde vine câștigul

| Punct | g0 | g1 (cel din față) | g2 (cel din spate) | g3 (întârziere) |
|---|---:|---:|---:|---:|
| prima stație | −0,46 | +0,09 | +0,05 | −0,86 |
| ~1/3 din traseu | −0,03 | +0,69 | +0,06 | −0,08 |
| ~2/3 din traseu | −0,08 | +0,69 | +0,43 | −0,29 |

- **Nu reține la prima stație** (g0 puternic negativ): acolo plecarea e deja târzie în model, iar reținerea costă toată cursa.
  Am adăugat de aceea și regulile clasice *fără* reținere la prima stație. Agentul rămâne în față, dar diferența scade la
  0,2–2,9 s; restul câștigului față de pragul obișnuit vine din această singură alegere, pe care o poate face și un om.
- **În traseu regula învățată seamănă cu Daganzo** (g1 ≈ 0,7), plus un termen pentru autobuzul din spate la două treimi din linie.
- **Autobuzul din spate** ajută vizibil doar pentru w = 0,2; pentru w = 0,1 și 0,3 agentul fără el e practic la fel de bun pe
  modelul calibrat.

## Rezistență la alte condiții

Aceleași politici, fără reantrenare, în patru lumi: model calibrat, cerere ×3, întârzieri la plecare moderate, zgomot de trafic
0,5. Fiecare celulă: în câte din cele 20 de cazuri (5 linii × 4 lumi) agentul e **semnificativ mai bun / la egalitate / mai slab**
decât politica din coloană:

| w | fără control | prag | Daganzo | prag, fără prima stație | Daganzo, fără prima stație | RL fără autobuzul din spate |
|---|---:|---:|---:|---:|---:|---:|
| 0,05 | 20 / 0 / 0 | 6 / 1 / 13 | 8 / 5 / 7 | 11 / 7 / 2 | 16 / 1 / 3 | 12 / 4 / 4 |
| 0,1 | 20 / 0 / 0 | 8 / 8 / 4 | 15 / 2 / 3 | 14 / 4 / 2 | 16 / 4 / 0 | 11 / 4 / 5 |
| 0,2 | 19 / 0 / 1 | 19 / 1 / 0 | 20 / 0 / 0 | 20 / 0 / 0 | 19 / 1 / 0 | 16 / 4 / 0 |
| 0,3 | 15 / 4 / 1 | 17 / 3 / 0 | 18 / 1 / 1 | 18 / 2 / 0 | 17 / 3 / 0 | 4 / 12 / 4 |

- La **w = 0,05** agentul pierde în 13 din 20 de cazuri față de pragul obișnuit, mai ales pe liniile 2, 5 și 11.
- La **w = 0,3** niciun control nu mai aduce mult: agentul câștigă în medie 2–3 s față de „fără control”.
- Pe linia 2 cu cerere ×3 și w = 0,1 regulile clasice obișnuite sunt mai bune cu ~4 s.

## Prima încercare, care nu a mers

Am început cu *fitted Q-iteration* (Ernst et al., 2005), cu o funcție Q liniară în caracteristici. Pe semințe de test, politica
era amestecată: mai slabă decât pragul reglat pe linia 1 (+2,2 ± 1,1 s), pe linia 5 și la prânz, mai bună pe linia 2. Pe linia
sintetică aducea 2,7 s, față de 14,8 s pentru prag. Cauza probabilă: efectul unei singure rețineri e foarte mic față de zgomotul
unei zile, iar funcția Q trebuie să-l învețe indirect. Căutarea directă compară politici întregi pe aceleași semințe și
ocolește problema. Codul și rezultatele primei variante sunt în commit-ul `6575c91`. Pentru varianta finală am folosit
semințe de test noi.

## Limite

- Agentul e antrenat și evaluat **în același model**. Câștigurile de 1–6 s sunt mai mici decât eroarea posibilă a modelului.
- Semnificația e statistică (200 de semințe), nu practică: 5 s dintr-o așteptare de 7–9 minute nu se simt de un pasager.
- În model, agentul vede intervale exacte; twin-ul live le estimează. Agentul **nu** e legat la bucla live (ADR-013).
- Regulile clasice fără prima stație au fost adăugate după ce s-a văzut că agentul nu reține acolo; politica agentului și
  semințele de test nu s-au schimbat.
- Intervalele de încredere nu sunt corectate pentru numărul mare de comparații.
- Nu s-au încercat rețele neuronale sau antrenare multi-agent (ex. Wang și Sun, 2020).

## Reproducere

```bash
dotnet build BusSimulator -c Release
dotnet run --no-build -c Release --project BusSimulator -- rl-experiment --network network-2026-12-16.json --out docs/experiments/stage4-rl
```

Durează 1–2 minute pe un Apple M5. Rețeaua zilei se ia din `GET /api/twin/network?date=2026-12-16`. Fișiere:
[stage4-rl.csv](stage4-rl/stage4-rl.csv) (toate cazurile), [stage4-rl-learning-curve.csv](stage4-rl/stage4-rl-learning-curve.csv) și
politicile învățate `stage4-rl/rl-w*.json`.
