# E3-06 · Revisioned routing

`RouteGraph` in `Alpine.Runtime` owns the current immutable `RouteGraphSnapshot`. A new graph starts at tick and revision 0 with no nodes or edges. The owner calls `TryPublish` with the full graph at the Availability barrier on each tick with an accepted edit. Each successful publication advances the revision once. Publications require strictly increasing ticks, positive and unique IDs within each kind, existing endpoints and nonnegative integer edge costs. A rejected edit leaves the same snapshot current and can be corrected at the same tick. `AcquireSnapshot` gives a read lease whose lifetime follows its reference. Workers and other readers can retain it while the owner publishes another revision.

`FindPath` and `FindReachable` take a maximum number of node expansions and an optional caller filter. Reachability includes the origin and returns node IDs in ascending order. Its reverse mode follows incoming edges to find every node that can reach the specified destination in one search. Filters see the original directed edge in either mode, and closed edges are excluded before the filter runs. Callers supply costs at publication and keep permissions, prices and policy in their own code. A filter must use stable inputs for the duration of a query.

Dijkstra expands the lowest accumulated cost first, with ascending node ID resolving ties. It visits outgoing or incoming edges in ascending edge ID and keeps the first predecessor on equal-cost arrivals. This rule produces the same path for reversed or shuffled input. Strict improvements replace tentative labels, and obsolete queue entries consume no expansions. The predecessor of a settled node was expanded earlier, which keeps zero-cost cycles out of reconstructed paths. One expansion counts the destination when it is reached, including a zero-edge path from a node to itself. Path costs use `UInt128` to hold exact sums of signed 64-bit nonnegative edge costs.

| Result | Meaning |
|---|---|
| Complete | The ordered edge sequence and cost are available, or the reachable set is available. |
| Unreachable | An endpoint is absent or the frontier ran out without finding the destination. |
| Stale | The expected revision differs from the queried snapshot revision. The result reports the queried revision and zero expansions. |
| Deferred | The search ran out of budget with work remaining or was cancelled. The result reports the expansions already spent and contains no partial answer. |

A caller may query an older lease by using its revision. In Decisions, each worker captures a lease and calls `Propose` with a caller-assigned request ID, the world-qualified entity handle (including its generation), and endpoints. The worker stages the immutable result with `SystemWork.Propose`. The owner commits those results in logical key order. At Allocation, resolve the live caller and its current request, then call `CheckTraversal` before using the path. Use a fresh request ID for each replacement while that entity generation is live. A missing caller, recycled generation or superseded request discards the delayed result. A revision mismatch or a deferred search signals retry. An unreachable result on the current revision signals waiting. A ready path may then pass the caller's current admission rules before starting traversal. Recheck at later admission points if the route spans multiple ticks.

## Fixture version 1

The [replay inputs and expected paths](examples/route-graph-v1.json) use seed 41006, one-second ticks and six nodes. Node 1 is the origin and node 5 the destination. Edges 101 and 103 form one approach to node 4, while 102 and 104 form the other. Edge 105 is the bottleneck and the only incoming edge to node 5. Edge 106 leads from 2 back to 1. Edge 107 leads one way from 3 to 2. Node 6 is isolated.

The two simple routes through node 4 cost `2 + 2 + 1 = 5`. The route through edge 107 costs `2 + 1 + 2 + 1 = 6`. From node 1, nodes 2 and 3 both have distance 2, so node 2 is expanded first and gives node 4 predecessor 103. The saved open and reopened paths are therefore `[101, 103, 105]`. Filtering 101 leaves `[102, 104, 105]` at cost 5. Closing 105 leaves node 5 with no incoming edge, and no search from node 1 can reach node 6. Starting at node 5 cannot reach node 4. With budget 4, the open query expands `1, 2, 3, 4` and defers before expanding 5.

| Availability tick | Event time (ms) | Revision | Change |
|---|---:|---:|---|
| 1 | 0 | 1 | Publish all seven edges open. |
| 2 | 1000 | 2 | Close edge 105. The departure is due at the same time. |
| 3 | 2000 | 3 | Reopen edge 105. |

The session check submits the timed events through `ScheduleEvent`, publishes in an Availability owner commit, and stages two worker-local route results in Decisions. Allocation accepts both open routes at tick 1, admits neither on the departure tick, and accepts both fresh routes at tick 3. The old proposal signals retry at tick 2 while its revision 1 path remains readable. The seed also fixes the insertion shuffles in the direct query checks.

After a locked restore and Release build, run the focused replay and graph controls from the Git root.

```sh
dotnet test Alpine.slnx --configuration Release --no-build --filter 'FullyQualifiedName~RouteGraphTests' \
  -- RunConfiguration.TreatNoTestsAsError=true
```
