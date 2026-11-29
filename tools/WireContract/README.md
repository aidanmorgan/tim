# P0-005 design fixtures

Read the [current engine contract](../../docs/design/worker-transport-and-lifecycle.md) before using these frozen fixtures. Historical F64 layouts and byte sizes are not the current production ABI; P0-016 owns canonical half-bit codecs and actual C#/WGSL/JS boundaries. Original fixtures remain evidence of their design revision, not GPU qualification.

Standalone .NET10 executable; the game excludes tools/**/*.cs and never references this project.
It validates the frozen design's envelope schema subset, enum routes, exact integer byte goldens,
length arithmetic, stable-ID versus local-slot maps and timed application ordering.
It is not the P0-016 production codec, transport implementation or runtime replay system.

```sh
dotnet build tools/WireContract/WireContract.csproj -c Release
dotnet tools/WireContract/bin/Release/net10.0/WireContract.dll
```

Exit0 means all enumerated design fixtures passed; exit1 means a fixture failed.
The JSON result uses the Oracle enum's explicit source-defined numeric case identities.
RuntimeQualified is always false. Full lifecycle/duplicate/ack oracles are hand-derived in
[the contract](../../docs/work-orders/P0-005/replay.md), not falsely reported as exercised worker code.
P0-016 independently implements/tests exact C#/JS codecs; P0-032 attacks real workers and replay.

R2 adds32 focused descriptor/budget/identity/window controls (82 total). Exact R1 originals and
its independent Fail are retained. New controls are design models, not worker execution evidence.

R3 adds18 range, sample-incarnation and query-stamp controls (100 total); existing capacity
fixtures now use26-byte instance-stamped samples and32-byte query-result prefixes. R2 originals
and independent Fail remain retained. Sample/ack models do not claim actual worker proof.

R4 adds9 focused query-terminal and early/late wavefront controls (109 total). Wire sizes and
admission budgets are unchanged; all earlier proof remains bound to its original snapshot.

Story 9A.1 (21 Oct 2026; owner: no format versioning) removes the design header's version field and
its UnknownVersion control (108 total), so every later Oracle number is one lower than in earlier results.
