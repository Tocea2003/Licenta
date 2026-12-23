#!/usr/bin/env python3
"""Holding experiments with the model calibrated on recorded positions, and how far the result moves with its
assumptions. Reproduces docs/experiments/stage4-holding-calibrated.csv.

    DOTNET_ROLL_FORWARD=Major dotnet build BusSimulator -c Release
    python3 docs/experiments/run-holding-calibrated.py NETWORK.json

NETWORK.json is the answer of GET {backend}/api/twin/network?date=2026-12-16 (not in git)."""
import csv
import math
import statistics
import subprocess
import sys
import tempfile
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
OUT = ROOT / "docs/experiments/stage4-holding-calibrated.csv"

SCENARIOS = {  # name: route, direction, window
    "L1": (1, 0, "06:00", "09:00"),
    "L2": (2, 0, "06:00", "09:00"),
    "L5": (5, 1, "06:00", "09:00"),
    "L11": (11, 0, "06:00", "09:00"),
    "L1-pranz": (1, 0, "10:00", "13:00"),
}
CALIBRATIONS = {"A": "pax=0.35,base=3", "B": "pax=0.2,base=8"}  # the two best fits; the data cannot tell them apart
DEMAND = [0.5, 1, 1.5, 2, 3, 4]
NOISE = [0.2, 0.35, 0.5]  # per-segment travel-time CV; 0.2 is the calibrated value
LATE = [1.0, 1.84]  # tail of the random delay at the first stop (median 34 s); 1.84 reproduces the measured P90
POLICIES = ["no-control", "threshold", "daganzo", "daganzo:0:0.6:180"]
NAMES = ["no-control", "threshold", "daganzo60", "daganzo0"]
METRICS = ["headway_cv", "mean_wait_s", "bunching_episodes", "mean_trip_time_s", "headway_deviation"]
SEEDS = 30


def run(network, scenario, model, demand, work, terminal_hold):
    route, direction, start, end = SCENARIOS[scenario]
    out = work / "run.csv"
    subprocess.run(
        ["dotnet", "run", "--no-build", "-c", "Release", "--project", str(ROOT / "BusSimulator"), "--", "experiment",
         "--network", network, "--route", str(route), "--dir", str(direction), "--from", start, "--to", end,
         "--seeds", str(SEEDS), "--demand", str(demand), "--model", model, "--terminal-hold", terminal_hold,
         "--policies", ",".join("none" if p == "no-control" else p for p in POLICIES), "--csv", str(out)],
        check=True, stdin=subprocess.DEVNULL, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
    with out.open() as f:
        rows = list(csv.DictReader(f))
    by_policy = {}
    for row in rows:
        by_policy.setdefault(row["policy"], {})[int(row["seed"])] = row
    assert len(by_policy) == len(POLICIES), by_policy.keys()
    return list(by_policy.values())  # in the order the policies were given


def mean_ci(values):
    return statistics.fmean(values), 1.96 * statistics.stdev(values) / math.sqrt(len(values))


def main():
    network = sys.argv[1]
    cases = [(s, "A", d, cv, 0) for s in SCENARIOS for d in DEMAND for cv in NOISE]
    cases += [(s, "B", d, NOISE[0], 0) for s in SCENARIOS for d in DEMAND]
    cases += [(s, c, d, NOISE[0], sigma) for s in SCENARIOS for c in CALIBRATIONS for d in DEMAND for sigma in LATE]
    # the same with holding only at the mid-route control stops, as the live control does
    cases = [(*c, "yes") for c in cases]
    cases += [(s, "A", d, NOISE[0], sigma, "no") for s in SCENARIOS for d in DEMAND for sigma in [0, *LATE]]
    records = []
    with tempfile.TemporaryDirectory() as tmp:
        for i, (scenario, calibration, demand, cv, sigma, terminal) in enumerate(cases, 1):
            model = f"cv={cv},{CALIBRATIONS[calibration]},board=2.5,max=14" + (f",late=34,sigma={sigma}" if sigma else "")
            results = run(network, scenario, model, demand, Path(tmp), terminal)
            base = results[0]
            for name, result in zip(NAMES, results):
                record = {"scenario": scenario, "calibration": calibration, "demand": demand, "cv": cv,
                          "late_sigma": sigma, "terminal_hold": terminal, "policy": name}
                for metric in METRICS:
                    values = [float(result[s][metric]) for s in sorted(result)]
                    record[metric] = round(statistics.fmean(values), 4)
                    paired = [float(result[s][metric]) - float(base[s][metric]) for s in sorted(result)]
                    delta, ci = mean_ci(paired)
                    record[f"d_{metric}"], record[f"ci_{metric}"] = round(delta, 4), round(ci, 4)
                records.append(record)
            print(f"{i}/{len(cases)} {scenario} {calibration} x{demand} cv={cv} late={sigma} terminal={terminal}", file=sys.stderr)
    with OUT.open("w", newline="") as f:
        writer = csv.DictWriter(f, fieldnames=list(records[0]))
        writer.writeheader()
        writer.writerows(records)
    print(f"wrote {OUT} ({len(records)} rows)")


if __name__ == "__main__":
    main()
