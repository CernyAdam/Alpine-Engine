# E1-04 headless replay

From the engine Git root after a Release build, generate the reference run and write its report.

```text
dotnet run --project src/Alpine.Headless --configuration Release --no-build -- --scenario gate --seed 41 --ticks 12 --report gate-run.json --expect docs/e1/examples/gate-reference.json
```

Replay the recorded stream from that report in a new process. Add `--culture NAME` to select the process's current and UI cultures. `--frames-ms` feeds the shared fixed-step clock with a repeating list of 1–32 integer millisecond intervals in the range 1–10000. It injects elapsed time without waiting. The runner caps each frame at eight ticks, clips elapsed time to the last requested boundary, and then drains any outstanding ticks. Omitting `--frames-ms` steps the same runtime host directly.

```text
dotnet run --project src/Alpine.Headless --configuration Release --no-build -- --replay gate-run.json --culture fr-FR --frames-ms 25,115,40 --expect docs/e1/examples/gate-reference.json
dotnet run --project src/Alpine.Headless --configuration Release --no-build -- --diagnostics
```

`--diagnostics` reports build identity, OS family, OS and process architectures, and the .NET runtime. `--help` prints usage. A launch with no arguments runs the lifecycle smoke check with empty stdout.

## Gate fixture

Schema 1 supports the case-sensitive scenario name `gate`. Seeds are signed 32-bit decimal integers and requested ticks range from 0 to 10000. The fixture starts with `4 + floorMod(seed, 4)` waiting tokens numbered consecutively from 1. The single gate has ID 1. Each new command releases up to the first two waiting tokens and commits one event, including when there are no tokens left to release.

The generated stream submits command 101 twice at tick 2 and command 102 at tick 4. Ticks start at 1 and run in order at 10 Hz. Commands for a tick are consumed in array order during that tick. A repeated ID with the same tick counts as a duplicate and has no simulation effect. Reusing an ID at a different tick is invalid. The report retains the whole stream even when the run stops before a command becomes due. A zero-tick run reports initial state.

With seed 41, the five initial tokens wait in ID order. At tick 2, the gate admits 1 and 2, then counts one duplicate. At tick 4, it admits 3 and 4. Token 5 remains waiting through tick 12, for a total of two committed events and one duplicate. Use the checked-in [gate reference report](examples/gate-reference.json) as both the replay input and the expected result for E1-09.

## Report and replay format

Success writes one compact UTF-8 JSON object followed by LF to stdout. The optional report file contains the same bytes. Runtime diagnostics and errors go to stderr. `--report` uses an existing parent directory and replaces the destination after the run and its assertions succeed.

| Field | Meaning |
|---|---|
| `schema` | Replay and report format version, currently 1 |
| `input` | Scenario, seed, requested tick count, and ordered `{tick,id}` release commands |
| `completedTicks` | Number of ticks committed by the runtime host |
| `finalStateFingerprint` | Lowercase SHA-256 of the canonical final gate state |
| `committedEventCount` | Number of unique commands applied through the last completed tick |
| `duplicateCount` | Number of repeat submissions encountered through the last completed tick |
| `invariants` | Initial, waiting and admitted token counts, plus conservation and FIFO checks |

The fingerprint hashes compact UTF-8 JSON without a newline. In order, the object contains `schema`, `gateId`, `releaseSize`, `waiting`, `admitted` and `committed`. Waiting and admitted IDs are in queue and admission order. Committed commands are in commit order, each encoded in `tick`, `id` order. For the reference run, the exact fingerprint input is

```json
{"schema":1,"gateId":1,"releaseSize":2,"waiting":[5],"admitted":[1,2,3,4],"committed":[{"tick":2,"id":101},{"tick":4,"id":102}]}
```

Report field order and numeric encoding are culture invariant. The report excludes machine and build identity, timestamps, current culture and elapsed-time partitions. Tick counts and duplicate counts are compared as report fields independently of the final state fingerprint.

`--replay` accepts a schema 1 report or an object containing only `schema` and `input`. Replay uses the recorded command array. Input files are UTF-8 with an optional BOM and are limited to 32 KiB. Command ticks and IDs must be positive, with at most 128 commands in nondecreasing tick order and no tick above 10000. Generated input can also be regenerated exactly from the scenario, seed and tick count in a matching schema version.

`--expect` takes a full report and compares all JSON values, including the complete input. It accepts different JSON whitespace and object property order. A mismatch identifies the differing report fields on stderr and preserves an existing report file.

| Exit code | Meaning |
|---|---|
| 0 | Run, startup smoke check, diagnostics or help completed successfully |
| 1 | Invalid arguments or invalid/unreadable replay or expectation input |
| 4 | Fixture invariant or expected report assertion failed |
| 5 | Runtime failure or report output could not be written |

Failed replays leave stdout empty.
