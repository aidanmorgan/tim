---
paths:
  - "**/*.cs"
---

# C#

For all C#, also in `tools/` and the tests. The files for the engine, the interface, the parts and the tests add to it.

**Waiting**
- Make a method that waits asynchronous, and its callers too, up to `async Task<int> Main`, the test method or the handler that starts the work. Do not block in the middle because a caller is synchronous: change the caller.
- Code that runs on a timer or a callback cannot be awaited there. Put the Task it starts in a field. The owner awaits that field in `DisposeAsync` and reports its failure, but an exception thrown there replaces the error already in flight: keep the failure in a property and report it where the result is written.
- Write `_ = StartAsync()` nowhere. If nobody can await the Task, its failure is lost.
- If a thread really has to stand still, as in a finalizer, wait on an event and not on a Task, and say why beside it.
- When you turn a wait into an `await`, ask what can now run in between. If the order matters, assert it.
- Follow the project you are in for `ConfigureAwait`: `tools/E2eRunner` and `tools/TestRound` write `ConfigureAwait(false)`, the tests and the other tools do not.

**A switch over an enum**
- Name every value, also those that do nothing, and let `_` or `default` throw an `ArgumentOutOfRangeException` with the value's name. A new value then shows itself at once.
- Never let `_` stand for "the others". Write `A or B => false`, so that the reader sees which ones you thought of.

**Text from outside**
- Turn an argument, a file name or a program's output into an enum, a typed ID or a record in the method that reads it. Everything behind that method takes the type.

**What C# makes for Godot**
- C# holds a style, mesh, material, font, texture or input event that it makes until the call that hands it over has returned: a field for what is exchanged while playing, `using var` for the rest.
- The binding keeps nothing alive during the call. Without an owner the garbage collector can free the resource in that moment, and the program ends with code 139.

**When the build refuses something**
- Repair the cause, also when that means changing many callers. Write no `#pragma`, no `SuppressMessage`, and no cast or discard that only silences.
- If the analyzer is wrong, show it with one real line of ours and propose to turn the rule off for everybody, with that line as the reason in `.editorconfig`.

**Copy these**
- [WorkerAotGuard/Program.cs](../../tools/WorkerAotGuard/Program.cs): words to enum in one table, a switch that names every value, an awaited entry point.
- [ProcessTable.cs](../../tools/E2eRunner/ProcessTable.cs): `ProcessSampler` keeps the Task that its timer starts, its disposal awaits it, and `Failure` says what ended it.
