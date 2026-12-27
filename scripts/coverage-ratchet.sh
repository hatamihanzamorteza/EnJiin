#!/usr/bin/env bash
# The coverage ratchet: line coverage of the testable assemblies may
# never fall below the floors recorded in scripts/coverage-floors.json.
# A failure prints the assembly and the floor it missed.
#
#   scripts/coverage-ratchet.sh            check against the floors
#   scripts/coverage-ratchet.sh --update   raise the floors to today's
#                                          numbers (never lower them)
#
# The ratchet runs the full test suite with the XPlat code coverage
# collector, so it takes about as long as the suite itself.
set -euo pipefail

repo=$(cd "$(dirname "$0")/.." && pwd)
floors="$repo/scripts/coverage-floors.json"
update=false
if [ "${1:-}" = "--update" ]; then
  update=true
fi

results=$(mktemp -d)
trap 'rm -rf "$results"' EXIT

echo "Running the test suite with coverage collection..."
export VSTEST_ARTIFACTS_DIRECTORY="$results"
cd "$repo"
dotnet test EnJiin.slnx -c Release --nologo \
  --collect:"XPlat Code Coverage" \
  --results-directory "$results" \
  | grep -E "Passed!|Failed!|error" || true

failed=false
python3 - "$results" "$floors" "$update" <<'PY'
import json
import os
import sys
import xml.etree.ElementTree as ET

results, floors_path, update = sys.argv[1], sys.argv[2], sys.argv[3].lower() == "true"

floors = {}
if os.path.exists(floors_path):
    floors = json.load(open(floors_path))

rates = {}
for root, _, files in os.walk(results):
    for name in files:
        if not name.endswith("coverage.cobertura.xml"):
            continue
        tree = ET.parse(os.path.join(root, name))
        coverage = tree.getroot()
        # One package per assembly under test; each carries its own
        # line-rate. A run covers its own assembly plus the referenced
        # ones, so the same package can appear in several reports - the
        # highest wins (it is the run whose tests target that
        # assembly).
        for package in coverage.findall(".//package"):
            assembly = package.get("name")
            if not assembly:
                continue
            rate = float(package.get("line-rate", "0"))
            rates[assembly] = max(rates.get(assembly, 0.0), rate)

# Assemblies with no dedicated test run still appear through transitive
# coverage; keep every GameStudio assembly the reports named.
rates = {name: rate for name, rate in rates.items() if name.startswith("GameStudio")}

if not rates:
    print("::error::No coverage report was produced; the ratchet cannot run.")
    sys.exit(1)

missed = []
for assembly, rate in sorted(rates.items()):
    floor = floors.get(assembly)
    percent = rate * 100
    if update:
        if floor is None or rate > floor:
            floors[assembly] = rate
        print(f"{assembly}: {percent:.1f}% (floor raised)")
    else:
        if floor is None:
            print(f"{assembly}: {percent:.1f}% (no floor recorded yet - run --update)")
        elif rate + 1e-9 < floor:
            missed.append((assembly, floor * 100, percent))
            print(f"::error::{assembly} coverage {percent:.1f}% is below the floor {floor * 100:.1f}%")
        else:
            print(f"{assembly}: {percent:.1f}% >= floor {floor * 100:.1f}%")

if update:
    with open(floors_path, "w") as handle:
        json.dump(floors, handle, indent=2, sort_keys=True)
        handle.write("\n")
    print("Floors written.")
elif missed:
    sys.exit(1)
PY

if [ "$update" = true ]; then
  echo "The ratchet moved up; commit scripts/coverage-floors.json with the change that raised it."
fi
