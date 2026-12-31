# ADR-014: Politică de holding învățată prin căutare directă, în simulator

- **Stare:** Acceptat
- **Data:** 2026-12-30

## Context
Scopul de cercetare cere compararea unei strategii clasice de holding cu una de reinforcement learning, pe așteptare și pe
regularitatea intervalelor. Avem un simulator determinist cu numere aleatoare comune (ADR-006) și două politici clasice
(ADR-010). Nu avem date reale suficiente pentru antrenare: o singură seară. Constrângeri: rezultat reproductibil, fără
dependențe de Python sau GPU, politică ușor de explicat unui dispecer.

## Alternative
1. **Deep RL multi-agent** (ex. Wang și Sun, 2020): expresiv, dar cere un cadru separat, e greu de reprodus și de explicat.
2. **Fitted Q-iteration cu funcție Q liniară** (Ernst et al., 2005): încercată. A dat politici amestecate, mai slabe decât
   pragul reglat pe unele linii, pentru că efectul unei rețineri e mic față de zgomotul zilei.
3. **Căutare directă a politicii cu metoda entropiei încrucișate** (Mannor et al., 2003): compară politici întregi pe aceleași
   semințe.

## Decizie
- **Varianta 3**, în `Tursib.Transit/Control/Learning/`: `LearnedHoldingPolicy` implementează `IHoldingPolicy`, deci rulează în
  același motor și cu aceleași stații de control ca politicile clasice. `HoldingTrainer` o antrenează în proces.
- **Forma politicii** include pragul și Daganzo fără slack drept cazuri particulare: 4 coeficienți pentru fiecare din cele 3
  puncte de control. `HoldingContext` a primit poziția pe linie și golul față de autobuzul din spate.
- **Obiectivul** e `așteptare medie + w · durata medie a cursei`, raportat pentru mai multe valori ale lui `w`.
- **Comparație corectă:** semințe separate pentru antrenare, validare și test; regulile clasice sunt reglate pe aceeași
  validare; linii și ore nevăzute la test.
- Politicile învățate se salvează ca JSON (`docs/experiments/stage4-rl/rl-w*.json`).

## Consecințe
- (+) Antrenarea și comparația durează 1–2 minute pe un laptop și dau același rezultat la fiecare rulare.
- (+) Coeficienții se pot citi: agentul nu reține la prima stație și în traseu seamănă cu Daganzo.
- (−) Forma e simplă; o politică neliniară ar putea găsi mai mult.
- (−) Câștigul față de regulile clasice e mic și depinde de `w` ([stage4-rl.md](../experiments/stage4-rl.md)).
- (−) Agentul învață defectele modelului. Nu e legat la bucla live (ADR-013) și nu trebuie folosit pe flota reală fără
  validare.
