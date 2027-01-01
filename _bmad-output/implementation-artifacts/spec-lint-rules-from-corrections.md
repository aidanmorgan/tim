---
title: 'Lint rules for the mistakes that recurred in two months of corrections'
type: 'chore'
created: '2026-12-31'
status: 'done'
baseline_commit: 'e018a413fe75711a967e68fa789f552fcadf4c61'
review_tier: 'engine tier; three review passes and the closing check are used, one reviewer approves the exact merge (coordinator, 31 December 2026)'
---

# Contract

Owner, 31 December 2026: "can we add more ast-grep and oxc rules for common mistakes based on the last 2 months of session logs and corrections", "async void is an antipattern and we need to find a better way to implement it [...] we should never accept async void as it causes race conditions that are hard to diagnose".

**Behaviour.** `npm run lint:check`, the after-edit hook and the compiler refuse these mistakes when the code is written, not at review. The game plays as before.

**Required now**
1. Every new ast-grep rule has cases that it accepts and cases that it refuses in `tools/lint/tests`.
2. Code that broke a new rule is repaired, not exempted. The only exemptions are two test files that need the refused words for their work, each named with its reason in its rule: `HalfPrecisionGuardTests.cs` spells them as its patterns, and `WorkshopWireBuildTests.cs` sets file times.
3. No `async void` in the tree. `Workshop._Ready` and `MachineWorld._ExitTree` keep the task they start, in `Startup` and `Disposal`. A start that fails is still shown to the player, at once or later.
4. The stand-in program of the test round still gives the round a process that never ends by itself, and one that ends with code 0 before it reports its end. It returns from `Main` and awaits, because `Environment.Exit` and `Thread.Sleep` are now refused.

**Not in this slice.** Strict types for the page and worker TypeScript, the one check command, the other analyzer packages and unused usings: each has its own slice.

# Where each deleted check is covered

| Deleted | Covered by |
|---|---|
| `WorkshopHandlerBoundaryTests.EveryAsyncVoidUiHandlerIsACatchingBoundaryOverItsTaskMethod` | The rule `no-async-void` refuses every `async void` in C#, so no handler is left whose shape could be checked. That a failed start is caught and shown: `WorkshopStartupRefusalTests` |
| `WorkshopHandlerBoundaryTests.TheEngineKeepsOnlyItsAuditedAsyncVoidOverride` | The same rule: the one audited `async void` in `engine/` is gone. That leaving the tree disposes the world: `BasketballResourceTests` |

# Run log

- 31 December 2026: three review passes and the closing check on the slice without main's test round. Pass.
- 31 December 2026: put onto `e018a413`. New since the closing check: `tools/TestRound.StandIn/Program.cs` (item 4) and this record.
- 31 December 2026: merged `021f595e` (element batch 3 and the playtest tool). The rules reported nothing in the new parts and eight places in the playtest tool. Seven `replace` calls with a global pattern became `replaceAll`, with the same result. The eighth was a false alarm: `unicorn/no-array-method-this-argument` cannot see types and took the tool's own `find(label, region)` for the array method, so that rule is not used.
- 31 December 2026, checks on `4de93794`: lint, policy fixtures, five builds and maintainability pass; the affected classes 1,970 passed, 0 failed, 0 skipped. The Release page in Chrome: it starts and runs; leaving during a Run ends both workers without an error, and the page starts and runs again after coming back; a start without its simulation worker tells the player why.
- 31 December 2026, one reviewer on `4de93794`: Pass. Item 2 corrected after it; only this record changed.

# Terminal receipt — 1 January 2027

- **Published:** commit `3aeda2753d75ab5f27616d876a06f29fee48a184`, Pages run 52977706146 success, build mark 639343238446347347 on the live page.
- **Live playtest: PASS**, 1 January 2027, in Chrome through Playwright with a player's controls only. The game plays as before: the page starts, parts are placed, whole Runs end by themselves, Back to building restores the bench, and leaving the page during a Run and coming back works. No crash and no page or console error.
- **Not tested:** a start that fails, on the live page.
