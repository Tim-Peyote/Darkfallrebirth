"""Check chapter growth using the JSON output from DungeonSeedAudit (Python 3)."""

import json
import statistics
import sys
from pathlib import Path


def check(report):
    if report["failedSeeds"] or report["totalFailures"]:
        raise ValueError("Generator errors in input. Inspect the seed report first.")
    rows = report["seeds"]
    if len(rows) != report["requestedSeeds"] or len(rows) != report["passedSeeds"]:
        raise ValueError("Incomplete seed report")
    if len({(r["depth"], r["seed"]) for r in rows}) != len(rows):
        raise ValueError("Duplicate seed at the same depth")
    depths = {d: [r for r in rows if r["depth"] == d] for d in range(1, 51)}
    if any(len(group) < 100 for group in depths.values()):
        raise ValueError("Run the full audit (at least 100 samples on each depth).")

    def mean(depth, field):
        return statistics.mean(r[field] for r in depths[depth])

    # Compare consecutive ordinary floors in each simulated run and keep
    # the previous area across boss arenas. A rising average can hide regressions.
    previous = 0
    for sample, row in enumerate(rows):
        if row["sample"] != sample or row["depth"] != sample % 50 + 1:
            raise ValueError(f"Unexpected sample order at {sample}")
        if row["depth"] == 1:
            previous = 0
        if row["depth"] % 10 == 0:
            continue
        if row["floorCells"] <= previous:
            raise ValueError(f"Run {sample // 50}, depth {row['depth']}: "
                             f"area {previous} -> {row['floorCells']}")
        previous = row["floorCells"]

    previous = 0
    results = []
    for first in range(1, 51, 10):
        # Every tenth depth is a purpose-built guardian arena.
        ordinary = range(first, first + 9)
        area = [mean(d, "floorCells") for d in ordinary]
        if area[0] <= previous or min(area[-3:]) <= max(area[:3]):
            raise ValueError(f"Playable space stopped growing near depth {first}.")
        previous = area[-1]
        results.append(
            {
                "chapter": depths[first][0]["biome"],
                "depths": list(ordinary),
                "meanFloorCells": [round(n, 2) for n in area],
                "meanRooms": [round(mean(d, "rooms"), 2) for d in ordinary],
                "meanRoute": [round(mean(d, "mainPathLength"), 2) for d in ordinary],
            }
        )
    return results


if __name__ == "__main__":
    path = Path(
        sys.argv[1] if len(sys.argv) > 1 else "work/validation/dungeon-seed-audit.json"
    )
    print(json.dumps(check(json.loads(path.read_text())), indent=2))
