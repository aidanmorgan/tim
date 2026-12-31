# Run log: complexity limits

Append-only. Nobody reads it fully; a prompt cites the entry it needs. The rule is [decision 24at](../../../docs/planning/elements/readiness/owner-decisions-2026-11-22.md).

## Entry 1 — terminal receipts (31 December 2026, playtest lane)

| Commit | Pages run | Build mark | Live playtest |
| :--- | :--- | :--- | :--- |
| `748a651fce099e57579c1a8f1fdb64bdebdc9305`, C# limits | 52900942316 | 639342892696592422 | Not needed: tools only |
| `41eac175022db05e3fe111400d824cfbd3d47a32`, TypeScript limits | 52904021411 | 639342903722811586 | PASS, 31 December 2026 |

The second change also touched the page's own scripts, so these were played, in Chrome with a player's controls only: a first visit, Run and Reset in the workshop, Save and Load, a reload while building and during a Run, a closed and reopened browser, a machine saved by an older version, a lost connection, and a tab left for 5 s and 20 s. Every machine came back, with no page or console error.
