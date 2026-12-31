# Căderea unui broker pe parcurs (etapa 5D)

Rulare locală din 30 decembrie 2026: 141–144 de vehicule simulate (~280 de poziții/s), tot lanțul pornit (`BusSimulator` → Mosquitto →
`TursibIngestion` → Redpanda → backend). Fiecare broker a fost oprit ~30 s și repornit, câte o singură dată. Eșantioanele, la ~1 s,
sunt în [stage5-broker-outage.csv](stage5-broker-outage.csv).

| | Redpanda (Kafka) oprit | Mosquitto (MQTT) oprit |
|---|---|---|
| Poziții pierdute | **0**: toate cele 30 711 primite de ingestie au ajuns la backend | ~7 600 (estimat), cele mai vechi |
| Unde așteaptă datele | în memoria producătorului din ingestie (~10 000 de poziții) | în coada simulatorului, cel mult 2 000 de mesaje |
| Date din nou proaspete (< 5 s) după repornire | 5,2 s | 5,3 s |
| Vârsta maximă a pozițiilor | 36,1 s | 36,8 s |
| Poziții respinse / erori de scriere | 0 / 0 | 0 / 0 |
| API (`/api/routes`, `/health/live`, `/health/ready`) | 200 tot timpul | 200 tot timpul |
| Repornirea altui serviciu | nu a fost nevoie | nu a fost nevoie |

## Ce înseamnă

- **Kafka:** ingestia continuă să primească și păstrează mesajele până revine brokerul. Memoria nu e nelimitată: la o cădere
  mult mai lungă, producătorul ajunge la limita cozii sau la expirarea mesajelor (5 minute, implicit) și începe să piardă.
- **MQTT:** pierderea e intenționată. Fiecare dispozitiv ține un număr limitat de mesaje și le aruncă pe cele mai vechi, pentru că
  o poziție de acum 30 s nu mai folosește hărții. Simulatorul are o singură coadă pentru toată flota; un autobuz real ar avea
  coada lui. Numărul pierdut e estimat din debitul dinaintea căderii, pentru că simulatorul nu îl numără.
- **O problemă observată:** în timpul căderii, twin-ul arată în continuare toate vehiculele, cu poziții vechi de până la 36 s, iar
  `/health/ready` rămâne 200. E corect pentru API (datele de referință se servesc), dar un operator vede căderea doar din
  vârsta pozițiilor (`tursib_twin_position_age_seconds`) sau din `/health` al ingestiei. Vehiculele dispar abia după 120 s.

## Limite

O singură rulare pe un laptop, cu brokeri fără replici. Nu s-au încercat căderi mai lungi, căderea simultană a brokerilor sau
o rețea lentă.

## Reproducere

Pașii sunt la începutul lui [run-broker-outage.py](run-broker-outage.py); scriptul durează aproape 4 minute.
