#!/usr/bin/env python3
"""Stops each broker for a while and watches the pipeline lose and regain its data.

    podman-compose --profile events up -d mosquitto redpanda redpanda-init
    python3 docs/experiments/run-broker-outage.py OUT.csv        # about 4 minutes

Needs the backend on :5022 (Kafka__BootstrapServers=localhost:19092), TursibIngestion on :8085
(ASPNETCORE_URLS) and BusSimulator in schedule mode with PUBLISH_TARGETS=mqtt, all on the host.
Only the two brokers are stopped, and they are started again even if the script fails."""
import csv
import json
import re
import subprocess
import sys
import time
import urllib.error
import urllib.request

API, INGESTION = "http://localhost:5022", "http://localhost:8085"
OUTAGE, SETTLE, WATCH = 30, 20, 60  # seconds: down, before, after


def get(url):
    try:
        with urllib.request.urlopen(url, timeout=3) as r:
            return r.status, r.read().decode()
    except urllib.error.HTTPError as e:
        return e.code, e.read().decode()
    except OSError:
        return 0, ""


def total(metrics, name):
    return sum(float(v) for v in re.findall(rf"^{name}(?:{{[^}}]*}})? ([0-9.e+]+)", metrics, re.M))


def sample():
    health = json.loads(get(f"{INGESTION}/health")[1] or "{}")
    metrics = get(f"{API}/metrics")[1]
    vehicles = json.loads(get(f"{API}/api/twin/vehicles")[1] or "[]")
    newest = max((v["timestamp"] for v in vehicles), default=None)
    return {
        "received": health.get("received"), "accepted": health.get("accepted"), "rejected": health.get("rejected"),
        "produce_errors": health.get("produceErrors"), "consumed": total(metrics, "tursib_positions_consumed_total"),
        "twin_vehicles": len(vehicles), "newest_age_s": round(time.time() - newest, 1) if newest else None,
        "live": get(f"{API}/health/live")[0], "ready": get(f"{API}/health/ready")[0], "routes": get(f"{API}/api/routes")[0],
    }


def main():
    rows = []
    for broker in ["licenta_redpanda_1", "licenta_mosquitto_1"]:
        phase, start = "before", time.time()
        down = up = None
        try:
            while True:
                now = time.time()
                if phase == "before" and now - start > SETTLE:
                    subprocess.run(["podman", "stop", "-t", "2", broker], check=True, capture_output=True)
                    phase, down = "down", time.time()
                elif phase == "down" and now - down > OUTAGE:
                    subprocess.run(["podman", "start", broker], check=True, capture_output=True)
                    phase, up = "after", time.time()
                elif phase == "after" and now - up > WATCH:
                    break
                rows.append({"broker": broker.split("_")[1], "phase": phase, "t_s": round(time.time() - (down or start + SETTLE), 1), **sample()})
                time.sleep(1)
        finally:
            subprocess.run(["podman", "start", broker], capture_output=True)
        own = [r for r in rows if r["broker"] == broker.split("_")[1]]
        after = [r for r in own if r["phase"] == "after"]
        back = next((r["t_s"] - after[0]["t_s"] for r in after if r["newest_age_s"] is not None and r["newest_age_s"] < 5), None)
        first, last = own[0], own[-1]
        print(broker, "| fresh again after", back, "s | received", last["received"] - first["received"], "consumed", last["consumed"] - first["consumed"],
              "rejected", last["rejected"] - first["rejected"], "produce errors", last["produce_errors"] - first["produce_errors"],
              "| lowest live/ready/routes", min(r["live"] for r in own), {r["ready"] for r in own}, {r["routes"] for r in own},
              "| vehicles", min(r["twin_vehicles"] for r in own), "-", max(r["twin_vehicles"] for r in own),
              "| oldest", max(r["newest_age_s"] or 0 for r in own), "s")
    with open(sys.argv[1], "w", newline="") as f:
        w = csv.DictWriter(f, fieldnames=list(rows[0]))
        w.writeheader()
        w.writerows(rows)


if __name__ == "__main__":
    main()
