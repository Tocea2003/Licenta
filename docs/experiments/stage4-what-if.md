# Scenarii „ce-ar fi dacă” pe linia 1 (etapa 4F)

Trei schimbări încercate în simulator înainte de a fi aplicate: un interval nou, curse în plus și o stradă închisă.
Decizia de proiectare e în [ADR-015](../adr/015-what-if-scenarios.md). Cifrele vin din modelul calibrat într-o singură seară
([stage4-holding-calibrated.md](stage4-holding-calibrated.md)): arată sensul și ordinul de mărime, nu o prognoză pentru Sibiu.

**Condiții:** linia 1 spre Hornbach, 06:00–09:00, orarul din 16 decembrie 2026, 30 de semințe, fără holding. „Azi” și „cu
schimbarea” folosesc aceleași semințe; diferențele sunt pereche, cu IC 95%.

| Indicator | Azi | Interval de 8 min | 3 curse în plus | CEC–Mol închis, ocol 4 min |
|---|---:|---:|---:|---:|
| Curse | 18 | 23 | 21 | 18 |
| Autobuze simultan, un sens | 4 | 4 | 5 | 5 |
| Vehicul-km | 193,7 | +53,8 | +32,3 | ocolul nu e inclus |
| Așteptare medie (s) | 404 | −104,6 ± 17,3 | −52,2 ± 5,2 | +6,1 ± 5,3 |
| Durata cursei (s) | 1907 | −55,2 ± 23,5 | −35,2 ± 7,7 | +234,3 ± 10,3 |
| CV al intervalelor | 0,56 | −0,08 ± 0,05 | +0,02 ± 0,02 | +0,02 ± 0,01 |
| Episoade de bunching | 8,3 | +0,9 ± 3,4 | +0,4 ± 1,3 | −1,7 ± 1,8 |

La închidere nu mai sunt servite stațiile CEC, A. Șaguna și Mol. Până la cea mai apropiată stație deschisă sunt 406, 676 și
473 m în linie dreaptă.

## Ce se vede

- **Un interval constant de 8 minute** scade așteptarea cu un sfert (de la 6,7 la 5,0 minute) pentru 5 curse în plus. O parte
  din câștig vine din regularitate, nu doar din numărul de curse.
- **Trei curse în plus** puse în cele mai mari goluri aduc circa jumătate din acest câștig.
- **Mai multe autobuze costă mult mai mult decât holding-ul, dar ajută de câteva ori mai mult:** 52–105 s față de 14–19 s pentru
  politicile din [stage4-rl.md](stage4-rl.md).
- **Strada închisă** aproape nu schimbă așteptarea la stațiile rămase, dar lungește cursa cu aproape tot ocolul și cere încă un
  autobuz pe acest sens. Pasagerii celor trei stații plătesc cu mersul pe jos, care nu intră în așteptare.
- Diferențele de bunching nu sunt semnificative în niciun scenariu.

## Limite

- Simularea ține o singură linie și un singur sens. Numărul de autobuze e al sensului, nu al liniei.
- Pasagerii sunt un debit pe stație, nu persoane: nu își schimbă stația, linia sau ora când se schimbă orarul. Pasagerii
  stațiilor închise dispar din model.
- Ocolul e o durată aleasă de utilizator; traseul lui nu e calculat.
- Cererea e aceeași la toate stațiile (~21 de pasageri pe oră), pentru că nu avem numărători.

## Reproducere

Din consola dispecerului (`/admin/dispatcher`, panoul „Ce-ar fi dacă”) sau din linia de comandă:

```bash
dotnet run -c Release --project BusSimulator -- whatif --network network-2026-12-16.json --route 1 --dir 0 --from 06:00 --to 09:00 --headway 480
```

`--extra 3` adaugă curse, iar `--close 5213-5114:240` închide strada dintre două stații, cu ocol în secunde.
