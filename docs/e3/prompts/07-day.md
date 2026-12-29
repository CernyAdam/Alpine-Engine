# E3-07 · Allocate the last seat and replay a full day

Work in the existing Alpine Engine Git root. Execute E3-07 only. Read applicable repository instructions and docs/e3/STATUS.md. Inspect git status and relevant code. Preserve unrelated work. Do not initialize a repository, edit SkiGame, commit, push or begin E4. Verify E3-06 in the checkout. Reuse working code on reruns. If a prerequisite is missing, complete independent checks and report the blocker.

Read the conformance scenario in docs/engine/01-sdk.md, docs/engine/03-ecs.md and A07 in 14-quality.md. Use E3-06 in a display-free synthetic scenario. Keep party, seat and currency rules in fixture code outside reusable engine APIs. Preserve the existing gate scenario and report format.

1. Through the public session API spawn one stopped vehicle with three seats. Enqueue four agents in ID order 40, 20, 30, 10 with equal priority and arrival tick. Submit the same departure ID twice at tick 10. At ticks 11 and 20 require one accepted departure, agents 10, 20 and 30 seated in that order, agent 40 waiting and one committed event with the original ID. Reverse producer order with two workers. Leave the reload leg to E3-10.
2. Extend the fixture to a seeded full day with multiple stations, competing parties, limited seats, closures, rerouting and nonzero integer charges. Pin the tick interval, schedule, seeds, initial state and ordered commands. Specify the policy for a party too large to fit. Include a hand-calculated tie for the last seat.
3. Merge private requests by resource, policy, arrival tick and stable ID. Assign once per station. Order settlement by tick, station, dispatch and party. Check conservation, capacity, unique dispatch IDs, eligibility and balanced journal entries throughout. Quantize branch inputs. Exclude worker IDs, row order and display time from outcomes.
4. Add a reproducible Headless command and versioned report. Compare one worker with several actual workers, reversed completion and irregular frames. Compare ordered party and seat assignments, dispatch IDs, events, currency totals and canonical state at checkpoints. Locate the first divergent tick, resource and event on mismatch.

Run the full day in separate processes. Record inputs, actual counts, totals and elapsed time. Demonstrate a nonzero failure with a deliberately altered expected seat winner even when totals agree. Keep the compact expected case reviewable and raw traces in ignored storage. Provide a fast case for routine tests.

Run the baseline in docs/e3/STATUS.md, update the E3-07 row and append a dated entry with changed files, commands, results, open checks and the next action.
