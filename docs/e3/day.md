# A07 · Deterministic seat allocation

Headless day fixture version 1 exercises public command submission, the six session phases, the E3-06 route graph, the committed journal and published views. The scenario and its boarding and currency rules live in the Headless fixture. The schema 1 Gate replay retains its existing command and report.

## Input and policy

| Case | Domain interval | Ticks | Initial state |
|---|---:|---:|---|
| `conformance` | 1 second | 20 | Empty. At tick 1 spawn a stopped three-seat vehicle at station 1 and enqueue agents 40, 20, 30 and 10 in that ingress sequence. |
| `fast` | 5 minutes | 12 | Three stopped vehicles and the first hour of the full workload. |
| `full` | 5 minutes | 288 | Three stopped vehicles and six initial parties at the start of a 24-hour day. |

All cases use world seed 41007 and 32 KiB chunks. The first interval starts at domain time zero. Headless frames use one domain tick per 100 ms of synthetic wall time, capped at eight ticks per frame. Irregular runs cycle 25, 115, 40, 390 and 1290 ms, clipping elapsed time at each checkpoint or submission boundary and draining outstanding whole ticks there. The report lists the actual frame count.

In the seeded cases, stations 1, 2 and 3 have 3, 4 and 5 seats and charge 7, 11 and 13 integer currency units per passenger. All stations have a direct edge of cost 1,000 mm to node 4 and two links to the other stations with costs 2,000 or 3,000 mm. The graph path's final edge identifies the boarding station. Within each 24-tick block, service slots occur at offsets 0, 3, 6, 9, 12, 15, 18 and 21 from the block's first tick. Each slot issues a dispatch command at each station. The schedule returns each vehicle empty before its next service slot. Station 1 closes at offset 3 and reopens at 6, station 2 closes at 9 and reopens at 12, and station 3 closes at 15 and reopens at 18. Availability publishes each change before route decisions at that tick.

Six new parties arrive one tick after each service slot. The generator starts with unsigned seed 7007 and advances `state = state * 1664525 + 1013904223` modulo 2³². Each party draws home station, size, priority, balance and offset in that order using the high 16 bits and the field's modulus. The source [pins the exact values, graph, checkpoint ticks and command schedule](../../src/Alpine.Headless/Day/DayScenario.cs). The report expands every ordered command and includes the initial parties and graph inputs.

Offset measurements arrive in tenths of a millimeter and round half up to whole millimeters before the 1,000 mm boarding cutoff. Route costs, priorities, arrival ticks, seat counts and payments use integers. Each decision worker stages a private buffer. Allocation merges all requests by station, lower numeric policy first, earlier arrival tick, then ascending party ID. A single owner allocates each station once. A party that exceeds the remaining capacity or cannot pay stays queued while the owner considers subsequent requests. Parties board together. An offset beyond the cutoff also keeps the party queued. Settlement runs in tick, station, dispatch and party order. A committed departure carries the original command ID, assignments in seat order, and its journal in party ID order.

## Compact expected cases

In conformance, submit command 9001 twice after tick 9 for tick 10. The envelopes are identical. At ticks 11 and 20, seats 1, 2 and 3 contain agents 10, 20 and 30 and agent 40 still waits. The session returns one applied departure result with ID 9001 and commits one event. The two-worker run reverses submission and decision-output staging. At tick 10 both workers handle requests and the probe observes staging order 1, 0.

The first departure of `fast` and `full` is dispatch 100011 at tick 1. Party 40 has policy −1 and needs six seats, so the owner skips it before considering parties 10, 20 and 30. Those three share policy 0 and arrival tick 1. Party 10 takes seats 1 and 2, leaving one seat. Party 20 wins seat 3 on stable ID and party 30 waits. Debits of 14 and 7 fund matching credits of 14 and 7. Party 50 rounds from 1,000.5 mm to 1,001 mm and stays queued. Party 60 has 12 units and its one-seat fare is 13.

At tick 4, the owner closes station 1 before dispatch 100041. Party 30 reroutes via edges 12 and 102 and takes seat 1 on station 2 dispatch 100042. That dispatch has seat order 30, 103, 101 and journal order 30, 101, 103. Each posting is 11 units. At tick 12 the fast case has 30 parties, 18 boarded passengers and 186 units transferred. These cases are checked in the [routine tests](../../tests/Alpine.Tests/HeadlessDayTests.cs).

## Reproduce

From the repository root, build Release and write the raw reports to ignored storage. The reports contain tick traces and checkpoint state.

```sh
mkdir -p artifacts/e3-07
day() {
  env -u DISPLAY -u WAYLAND_DISPLAY SDL_VIDEO_DRIVER=alpine-unavailable SDL_VIDEODRIVER=alpine-unavailable \
    SDL_AUDIO_DRIVER=alpine-unavailable SDL_AUDIODRIVER=alpine-unavailable \
    dotnet run --project src/Alpine.Headless --configuration Release --no-build -- --day "$@"
}

day conformance > artifacts/e3-07/conformance-serial.json
day conformance --workers 2 --reverse --irregular-frames \
  --expect artifacts/e3-07/conformance-serial.json > artifacts/e3-07/conformance-reversed.json

day fast > artifacts/e3-07/fast-serial.json
day fast --workers 3 --reverse --irregular-frames \
  --expect artifacts/e3-07/fast-serial.json > artifacts/e3-07/fast-reversed.json

day full > artifacts/e3-07/full-serial.json
day full --workers 3 --expect artifacts/e3-07/full-serial.json > artifacts/e3-07/full-parallel.json
day full --workers 3 --reverse --expect artifacts/e3-07/full-serial.json > artifacts/e3-07/full-reversed.json
day full --workers 3 --reverse --irregular-frames \
  --expect artifacts/e3-07/full-serial.json > artifacts/e3-07/full-irregular.json
day full --irregular-frames \
  --expect artifacts/e3-07/full-serial.json > artifacts/e3-07/full-serial-irregular.json
```

A schema 1 report has an `execution` section for build, platform, worker and frame observations and elapsed time. The `outcome` comparison includes input, all ordered committed events, per-tick resource digests, complete canonical state at checkpoints and totals. Party state is sorted by stable ID and assigned to its home station's digest. Station state and graph topology also contribute to the digests. Execution metadata, storage row order and wall-time partitions do not enter the comparison. The reversed runs also reverse initial ECS insertion order, system registration order and submission order where those inputs have an ordering. A rendezvous measures distinct threads and verifies staged output order on one decision tick while the session reports the observed peak. Setup, simulation and in-process checks are included in elapsed time.

To demonstrate a mismatch with unchanged totals, change only the expected winner of seat 3 on the first full-day dispatch.

```sh
python3 - <<'PY'
import json
from pathlib import Path

directory = Path("artifacts/e3-07")
report = json.loads((directory / "full-serial.json").read_text())
seat = report["outcome"]["trace"][1]["events"][0]["event"]["assignments"][1]
assert (seat["party"], seat["firstSeat"], seat["seats"]) == (20, 3, 1)
seat["party"] = 30
(directory / "full-wrong-winner.json").write_text(json.dumps(report) + "\n")
PY

day full --workers 3 --reverse --irregular-frames --expect artifacts/e3-07/full-wrong-winner.json
```

The expected exit is 4. The first difference is tick 1, station 1, event 100011, sequence 1, with expected party 30 and actual party 20 at seat 3. Exit 0 means the supplied outcome matched. Exit 1 indicates invalid input and exit 5 indicates a fixture or session verification failure.
