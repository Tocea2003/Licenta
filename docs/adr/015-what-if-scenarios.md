# ADR-015: Scenarii „ce-ar fi dacă” ca transformări ale rețelei unei zile

- **Stare:** Acceptat
- **Data:** 2026-12-30

## Context
Twin-ul trebuie să răspundă la întrebări de tipul „ce se întâmplă dacă punem autobuze în plus, schimbăm frecvența sau se
închide o stradă” înainte ca schimbarea să fie aplicată. Rețeaua unei zile (`TransitNetwork`, ADR-004) e imutabilă, iar
simularea accelerată rulează în proces (ADR-006). Dispecerul are nevoie de răspuns în câteva secunde.

## Decizie
- **O schimbare produce o rețea nouă.** `WhatIfPlanner.Apply` primește rețeaua și o listă de `ServiceChange` (`SetHeadway`,
  `AddTrips`, `CloseStreet`) și întoarce o rețea cu linia și sensul alese, modificate. Orarul real nu se schimbă. O schimbare
  imposibilă (de exemplu închiderea primei stații) dă eroare, nu un rezultat identic cu „azi”.
- **Comparație pereche.** `WhatIfRunner` rulează „azi” și „cu schimbarea” pe aceleași 30 de semințe, cu modelul calibrat, și
  raportează diferențe cu IC 95%.
- **Două intrări, același cod:** comanda `whatif` din `BusSimulator` și `POST /api/whatif` (Admin), folosit de panoul „Ce-ar fi
  dacă” din consola dispecerului. Endpoint-ul are nevoie doar de baza de date, nu de Kafka sau twin.
- **Limite pe cerere:** cel mult 6 ore, 30 de curse în plus, interval de minimum 2 minute, ca o cerere să nu ocupe serverul.

## Consecințe
- (+) Scenariile folosesc același motor ca experimentele de holding, deci cifrele se pot compara.
- (+) Panoul merge și fără fluxul live.
- (−) O singură linie și un singur sens; efectele asupra celorlalte linii nu se văd.
- (−) Pasagerii sunt debite pe stație, nu persoane: nu își schimbă ruta. La o stradă închisă raportăm separat stațiile pierdute și
  distanța de mers pe jos.
- (−) Traseul ocolitor nu e calculat; durata lui e introdusă de utilizator.
- (−) Calculul rulează în cererea HTTP; pentru rețeaua întreagă ar trebui o coadă de lucrări.
