# Dynatrace Davis AI — Coding Agent Context Skill

This skill provides grounding context for ADOm8 Coding Agents that receive work items
originating from Dynatrace Davis AI problems.

---

## What a Davis Problem Payload Represents

A Davis AI problem is an automatically correlated incident detected by Dynatrace's causal
AI engine. It is **not** a raw metric alert — Davis has already performed root-cause analysis
across distributed traces, logs, metrics, and topology before emitting the event.

Key fields and what they tell you:

| Field | Meaning for code investigation |
|---|---|
| `problemId` | Stable identifier; use it to look up the full Davis timeline at `problemUrl`. |
| `severity` | Category of the anomaly (see table below). |
| `impactLevel` | Blast radius: APPLICATION > SERVICE > INFRASTRUCTURE. |
| `rootCauseEntity` | The specific service or process Davis identified as the origin. **Start your code investigation here.** |
| `affectedEntities` | All downstream services impacted. Check their call paths from `rootCauseEntity`. |
| `startTime` | Epoch ms when Davis first detected the anomaly. Correlate with recent deployments. |
| `problemUrl` | Deep link to the full Davis analysis, topology graph, and correlated events. **Always include this URL in your PR description** so reviewers can see the live incident context. |
| `tags` | Environment, team, or feature flag labels applied in Dynatrace. Useful for scoping which code path to investigate. |

---

## Severity Levels and Likely Code Issues

### AVAILABILITY
Davis has detected that a service or endpoint is **completely unreachable or crashing**.

Likely root causes:
- Unhandled `NullReferenceException` or unguarded null dereference on a critical code path.
- Missing `try/catch` around infrastructure calls (DB, external HTTP) causing process crash.
- Deadlock or thread starvation causing the host to stop responding.
- OOM error caused by an unbounded collection or memory leak.

Investigation strategy: look for recent changes to startup code, middleware, or the
`rootCauseEntity`'s primary request handler. Check crash dumps and exception logs first.

### ERROR
Davis has detected a **statistically significant spike in error rate** for a specific operation.

Likely root causes:
- A new exception type being thrown (often after a dependency upgrade or config change).
- Failure to handle an edge-case input that has appeared in production for the first time.
- A broken retry policy causing cascading failures.
- Schema mismatch between a serialized payload and the current model (e.g. after a contract change).

Investigation strategy: filter application logs for the specific exception type during
`startTime` ± 15 minutes. Correlate with recent deploys to `rootCauseEntity`.

### PERFORMANCE
Davis has detected a **response-time degradation** exceeding the learned baseline.

Likely root causes:
- N+1 query: a loop calling a database or external API once per item instead of batching.
- Missing or invalidated cache causing expensive recomputation on every request.
- A slow regex, LINQ expression, or string operation inside a hot path.
- Lock contention on a shared resource introduced by recent code changes.

Investigation strategy: look for `rootCauseEntity`'s data-access layer. Search for
recently added loops over collections that call `await` or a repository method. Check
for removed `.ToList()` calls that previously materialized a query before iteration.

### RESOURCE_CONTENTION
Davis has detected **CPU, memory, or thread pool exhaustion** without a direct availability impact.

Likely root causes:
- Synchronous blocking (`Task.Result`, `.Wait()`) inside an async pipeline.
- A background job with an unbounded parallelism degree.
- Large object allocations causing GC pressure.
- Thread pool starvation from too many concurrent blocking I/O calls.

Investigation strategy: start conservative — do not refactor hot paths broadly. Focus on
the most recently changed code in `rootCauseEntity` and look for sync-over-async patterns
or runaway loops.

---

## How to Use `affectedEntities` for Code Scoping

Each entry in `affectedEntities` corresponds to a Dynatrace-monitored service or process.
Map entity names to the corresponding microservice repositories or project folders in the
monorepo. Investigate the call graph **from `rootCauseEntity` outward** to the affected
entities — this tells you the dependency chain to review.

---

## Referencing Davis Analysis in PRs

Always include the `problemUrl` prominently in the PR description, e.g.:

```
## Related Dynatrace Incident
Davis problem [P-12345](https://example.live.dynatrace.com/ui/problems/P-12345) —
AVAILABILITY / APPLICATION — detected 2024-11-15 14:23 UTC.
```

This allows reviewers to verify that the fix resolves the root cause Davis identified,
and provides audit linkage between the incident and the code change.

---

## Noise Reduction Tips

Not every Davis problem warrants a code change. Check these before writing any code:

1. **Status is RESOLVED** in the payload → Davis may have self-healed. Confirm before acting.
2. **Infrastructure impact only** (`impactLevel: INFRASTRUCTURE`) → likely a platform/infra issue, not a code bug. Escalate to ops.
3. **Duplicate `problemId`** → ADOm8 deduplication should prevent this, but check `sourceId` in existing work items.
4. **Tags indicate a non-prod environment** → adjust your urgency accordingly.
