# Workshop browser tests

Every suite runs with installed Chrome against the production preview: the bundle `dotnet publish CuriousContraptions.web` writes (no `PlaytestDiagnostics` property: every suite runs only against the production build; the PlaytestDiagnostics variant adds diagnostic recording and is never a gate). The read-only observations the suites decode (`CCGPU` acknowledgements, `CCGPU_RETAINED` energy and event commits, `CCGPU_CLOCK_RECALIBRATED` and `CCGPU_CLOCK_DERIVATION` telemetry, the `globalThis.Workshop*` read hooks) ship in the production build until Story 9A.24 replaces them with the typed observation port. Read-only observations supplement actual UI construction; they are not test control hooks.

## Playing the game: `playtest.ts`

`playtest.ts` plays the game as a person would, with pointer, wheel and keyboard on the visible controls only, and judges it from the screen. It needs macOS (its text recognition reads the canvas) and installed Chrome. It is not a suite: no required run includes it. It takes its parts and lessons from the shipped lists, reads the status line after every action, and exits 1 on any wrong result, fault text or console, page or network problem.

```sh
node tools/e2e/playtest.ts                                                 # publish this tree, serve it, play it (run `npm ci` once first)
node tools/e2e/playtest.ts --url https://aidanmorgan.github.io/tim/        # play the live site
node tools/e2e/playtest.ts --smoke --part cannon --bundle <AppBundle>      # the short check before a push, with a closer look at named parts
```

To check a returning player, run it with `--smoke --profile <directory>` just before a deployment and again, with the same directory, just after it. That also does one Shift+Reload.

Serving a bundle needs a built preview (`dotnet build tools/Preview`). The report and its pictures go to `.tools/playtest/<time>/`, or to `--out <directory>`. A person still judges motion from the pictures. `playtest-player.ts` is the player it uses.

## Running the suites: `tools/E2eRunner`

The runner consumes an explicit CI artifact (`--artifact <A>`), validates its receipt, bundle and applicable production source before starting Preview or Chrome, then runs each `tools/e2e/*.test.ts` file in its own `node --test` process with its own Chrome, against its own preview on a free port, and writes one summary. It never retries a failed file into green.

Build the runner incrementally once with `dotnet build tools/E2eRunner`; Preview is its project dependency and is copied beside the runner. Rebuild after runner/Preview source, dependencies or configuration change; `--no-build` requires matching outputs. Execution never builds Preview or publishes the app, and missing Preview outputs refuse. Keep artifact and run-output directories outside the checkout or under its `.anvil/` generated directory; untracked files at unknown checkout paths correctly refuse as possible production inputs even when local or global Git ignore rules hide them. Only audited build-output paths are exempt. Generated directory roots and their ancestors must be ordinary directories; their untracked contents are opaque (including npm's internal tool links). This does not authenticate local dependency caches. Source paths, exact generated-file outputs and the artifact tree reject symbolic links; tracked changes never receive generated-output exemptions. Download and extract the successful branch workflow artifact `browser-bundle-<SHA>` to `<A>` (containing `AppBundle/` and `artifact-receipt.json`). CI stamps it after static checks and includes hidden files. The receipt identifies source SHA, CI run/attempt and the existing bundle identity; it is trusted CI provenance, not cryptographic authentication. Obtain artifacts only from the trusted workflow.

Production freshness is default-deny across committed, index, worktree and untracked changes. Only the explicit harness/docs paths in `ArtifactSource` are exempt; unknown paths and symlinks refuse. Web export excludes docs, and `.gdignore` hides the tooling trees; changes to those guards are production changes. Harness identity is recorded separately. Production inputs and bundle identity are checked again at run end. No stale-artifact publish fallback exists.

```sh
dotnet run --project tools/E2eRunner --no-build -- full --artifact <A> --out <D>                 # Tier 3: every suite
dotnet run --project tools/E2eRunner --no-build -- select --diff <base>           # print the Tier 2 selection, one reason per suite
dotnet run --project tools/E2eRunner --no-build -- run --diff <base> --artifact <A> --out <D>    # run the Tier 2 selection (the full run when Mode: Full)
dotnet run --project tools/E2eRunner --no-build -- run --changed <list> --artifact <A> --out <D> # the same for an explicit list of repository paths
dotnet run --project tools/E2eRunner --no-build -- calibrate --artifact <A> --out <D>
```

- **Tier 2 selection.** A changed element selects its own suites, the suites that place it, the primary suite of each port partner and the smoke pair, each with a one-line reason. A changed element that no suite declares as its Primary is a typed `NoPrimarySuite` error. An unknown or shared change (the solver, workers, clock, wire, driver, runner, build files, the central interaction files, any unmatched path) selects the full run.
- **One suite.** `run --changed <list>` with a list holding the suite's own path (for example `tools/e2e/cat-049.test.ts`) runs that suite and the smoke pair `engine-core-2b1` and `engine-core-2a1`.
- **Output.** `<D>` must not exist: every run writes a fresh directory with `<suite>.tap`, `<suite>.log`, `<suite>.derivations.jsonl`, `preview.log`, `summary.txt` and `summary.json`. Exit codes: 0 Pass, 1 Fail, 2 any other verdict (`Incomplete`, `IdentityChanged`, `Aborted`) or a refusal.
- **Pass rule.** A file passes only when its exit code is 0, its TAP plan is complete, it ran at least one test, and it has no failed, cancelled, skipped or todo test and no `not ok` line. The exit code is authoritative: a session close finding raised in a hook fails the file even when its test lines are `ok`. A file that declares no test is `NoTests`. A file over its 15-minute wall limit is killed with its whole process tree (`TimedOut`), and the runner checks that no process it held survives.
- **Console lines.** `node --test` forwards each suite's console output into its TAP file as `#` comments, so the runner counts from the `.tap`; the `.log` holds the node runner's own output.
- **Identity.** The runner records HEAD, the porcelain status digest, the runner source digest and the suite source digest. The suite digest covers Git-listed `tools/e2e/**` sources, top-level `tools/*.ts`, `tools/E2eRunner/**`, `tools/runtime/wire-frame.ts`, both root npm manifests and the admitted generated wire modules. Retired nested npm manifests contribute only their presence. The runner also records the bundle identity: the SHA-256 of the sorted `path<TAB>sha256` manifest of every file under `<A>/AppBundle`. It refuses to start unless every served file is byte-identical to the disk (dot-files are listed as `NotServed`). A file watcher on the bundle stops the run at the first change, and the end-of-run re-hash, second served check and suite-source digest are authoritative: any difference is `IdentityChanged`.
- **Serial by default; parallel workers.** Every suite runs alone unless the catalogue marks it `Parallel`. `SerialAlone` suites run first, one at a time (Phase S); the Parallel ones then run on N workers, longest first when `--durations <summary.json>` names an earlier run (Phase P). N is the calibrated `MeasuredWorkers.Current` (`tools/E2eRunner/MeasuredWorkers.cs`, N = 2 on the 16-CPU development machine); with nothing calibrated every run is serial, a machine with a different CPU or memory fingerprint refuses parallel runs until it is recalibrated, and `--workers 1` is always allowed.
- **One runner at a time.** Every Chrome verb holds an exclusive lock on `<git common dir>/e2e-runner.lock`, shared by every worktree; a second runner is refused (`RunnerBusy`), so a SerialAlone file never shares the machine with another runner's Chrome. Before each SerialAlone file the runner waits up to 10 minutes for any foreign headless Chrome (another agent's ad-hoc run) to finish, then reports `Incomplete(ForeignChrome)` with the pids; it never kills foreign processes. It also samples the 1-minute load average before and after each SerialAlone file: above the calibrated `IdleLoad + 2` the observation is `Contended` and the file runs once more when the machine is quiet; both records are kept, and a contended failure is still a failure.

The runner gives every suite an explicit environment: `PATH`, `HOME` and `TMPDIR` from the shell, `E2E_PREVIEW_URL`, a per-suite `CLOCK_DERIVATION_LOG`, `CLOCK_EVIDENCE_SCREENSHOT` in the run's output directory, and new `CAT015B_EVIDENCE_DIR`, `PRELOAD_EVIDENCE_DIR` and `SPRING_EVIDENCE_DIR` directories under `.anvil/e2e-runs/<runId>/` (the suites create the leaf and refuse an existing one). Every other variable of the shell (`E2E_SLOWMO`, `E2E_HEADED` and the rest) is dropped.

## The timing catalogue and declaring a suite

`tools/E2eRunner/SuiteCatalogue.cs` declares every suite file: its `SuiteId`, its timing (`Parallel` or `SerialAlone`) with typed reasons, its primary element, the parts it places, the levels it selects, the domains it wires and the Workshop areas it exercises. A new suite needs a `SuiteId` member, its `FileName` arm and its declaration; the runner refuses to start while any `tools/e2e/*.test.ts` file is undeclared. `TimingDeclarationTests` (in `dotnet test`) checks, on the real tree:

- the catalogue and the suite files are a bijection;
- no Parallel suite, or any module it imports, has a timing-detector hit: R1 a busy-wait loop (a wall-clock condition with no `await` in the loop), R2 a reassigned or redefined clock or `page.clock`/`context.clock`, R3 a child process or thread, R4 a stored, returned, logged or asserted wall-clock difference (`now() - x` that is not a direct operand of `<`, `<=`, `>` or `>=`);
- no suite passes page code as a string (R0), which cannot be scanned;
- every SerialAlone suite carries a justified reason with a line, and every detector rule it hits is declared; a rate assertion (a lower bound on samples over a wall-clock window) and the owner-named suites are declared reasons;
- each literal `selectTool`, `stackUnderLiftedBall` and `selectLevel` call is declared in `Places` or `Levels`, and each driver call that exercises a Workshop area is declared in `Areas`.

| SerialAlone suite | Reasons |
|---|---|
| clock-master | injects stalls, tampers with clocks, measures wall time; owner-named |
| cat-017 | measures wall time; asserts a wall-clock sample rate; owner-named |
| cat-023b | owner-named (4000 ms negative windows) |
| cat-037 | measures wall time (`s.t < 2200`, `s.t < 400`) |
| cat-014 | measures wall time (paces by elapsed wall time) |
| anim-1a, anim-1b, anim-1c, cat-023a | assert a wall-clock sample rate |
| capacity-9r | owner-named (coordinator, 20 Oct 2026): a new suite starts SerialAlone until calibration qualifies it; the 2,305-collider scene debt-faulted before Story 9R.2's broadphase fix |
| cat-062 | owner-named (coordinator, 20 Oct 2026): test 4 timed out with no failed assertion on a Parallel worker under N=2 AOT workers (`_bmad-output/implementation-artifacts/evidence-9r-3/full-run-1`); Parallel returns only through Story F.1's recalibration |
| cat-051-own-supply | owner-named (coordinator, 20 Oct 2026, Story 9R.3): a new suite starts SerialAlone until calibration qualifies it; it samples blade and ball poses over wall-clock windows after each in-run supply toggle |
| cat-052-two-plates | owner-named (coordinator, 20 Oct 2026, Story 9R.4): a new suite starts SerialAlone until calibration qualifies it; it samples both blades' poses over wall-clock windows after each Run |
| cat-052-lamp | owner-named (coordinator, 20 Oct 2026, Story 9R.5): a new suite starts SerialAlone until calibration qualifies it; it samples blade and ball poses and the lamp's cosmetic over wall-clock windows after each Run |
| tube-snapping | owner-named (coordinator, 20 Oct 2026, Story 9R.6): a new suite starts SerialAlone until calibration qualifies it; it samples the ball's pose publications over wall-clock windows through four snapped tube joints |
| cat-050-joined | owner-named (coordinator, 21 Oct 2026, Story 9R.7): a new suite starts SerialAlone until calibration qualifies it; it samples the ball's pose publications over wall-clock windows through the joined pipe and bend |
| pkg-1 | owner-named (coordinator, 21 Oct 2026, PKG-1): a new suite starts SerialAlone until calibration qualifies it; it holds a 1.5 s wall-clock Run window before each exact Reset check |
| pkg-3 | owner-named (coordinator, 21 Oct 2026, PKG-3): a new suite starts SerialAlone until calibration qualifies it; it holds a 3.5 s wall-clock Run window (the drop and the Delay's 1 s duration) before each exact Reset check |
| arch-9a-catalogue | owner-named (coordinator, 21 Oct 2026, Story 9A.14): a new suite starts SerialAlone until calibration qualifies it; it holds a 1.5 s wall-clock Run window on a bench of every element before each exact Reset check, and compares palette screenshots byte for byte with `tools/e2e/baselines` |
| cat-020 | owner-named (coordinator, 20 Oct 2026): a boot-time clock recalibration under N=2 AOT workers (`_bmad-output/implementation-artifacts/evidence-9r-1/full-run-parallel`); Parallel returns only through Story F.1's recalibration |

Every other suite is Parallel. Rewriting a SerialAlone suite to measure simulated time instead belongs to the story that owns it.

## Exact Run/Reset snapshots (Story 9R.1)

`tools/e2e/run-reset-snapshot.ts` is the one comparison authority for Reset restoration. `driver.captureSnapshot({ bodies })` saves through the Workshop menu in Build mode and flattens the committed read of the Save acknowledgement the driver consumed, plus the authored construction in the IndexedDB slot, into an ordered `path → value` list: every f32 is its raw IEEE-754 bit pattern, so −0 and every NaN payload are distinct. Only the advancing identity paths `read.sequence`, `read.revision`, `read.publication`, `read.epoch`, `read.capture`, `read.session`, `read.master_generation`, `read.cadence` and `read.projection` are excluded. `bodies` is the bench's committed (dynamic) body count. `driver.expectRunAdvanced(s0)` pauses through the menu and requires the Pause acknowledgement's committed read to be past tick 0 and to differ from S0; `driver.expectResetMatches(s0)` re-snapshots after `reset()`, asserts bit-equality (naming the first differing path and both values) and that no goal solved since the Reset. A Load leg compares with `assertLoadRestores`, which also ignores the reloaded page's restarted `saved.construction.revision`.

Its browserless unit checks live in `tools/e2e/unit/` (outside the runner's `tools/e2e/*.test.ts` catalogue): `node --import <tsx 4.23.15>/dist/loader.mjs --test tools/e2e/unit/run-reset-snapshot.test.ts`. They need the browser-suite toolchain (tsx; the `flatbuffers` runtime is pinned in the root `package.json`, installed by `npm ci`), so they are on the deferral list below.

## Session faults and close findings

Every suite fails when its session raises a fault: `WorkshopDriver.close()` records a finding for each `CCGPU_DEBT_FAULT` (simulation debt beyond the 100 ms bound stopped the world), each `CCGPU_CLOCK_REPLY_REJECTED` (a malformed clock reply) and, unless the probe launched with `allowClockRecalibrations: true`, each `CCGPU_CLOCK_RECALIBRATED` (the counted continue path of a clock lapse, never normal operation), and for a browser that fails to close. A test that deliberately provokes exactly one session fault declares it with `closeExpecting(SessionFault.<fault>)`, which fails the test at once unless that fault occurred and no other did (`clock-master.test.ts`, the 600 ms block while Running). `close()` never throws, because suites close in `finally`: the root `afterEach`/`after` hooks of `tools/workshop-close-findings.ts` fail the test (or the file, for a close in a suite's `after` hook) with every finding, and a test that already failed keeps its own error. A suite's `after` hook closes with `closeAfterSuite()`, which fails that suite directly. A `CCGPU_CLOCK_RENEWED_LATE` record (a mapping that lapsed only because the requester's own event loop stalled, renewed by a consistent fresh exchange) is counted in `clockLateRenewals` and reported at close ("Session clock late renewals"), never a failure. The driver keeps the Simulation's typed `CCGPU_CLOCK_DERIVATION` records in `clockDerivations` for evidence.

The driver prints `E2E_OBSERVED <signal> <record>` for each debt fault, recalibration, rejected reply, late renewal, wide startup offset and `SimulationUnresponsive` transport failure; the runner counts them per file (`debtFaults`, `recal`, `rejected`, `renewedLate`, `wideOffset`, `unresponsive`), with `closeFindings` and `lateRenewalsReported` from the close-finding and late-renewal report lines.

`clock-master.test.ts` writes its retired-session screenshot to the required `CLOCK_EVIDENCE_SCREENSHOT` file path, which the runner places in the run's output directory: never committed evidence, never the repository root.

The shipped C# physics engine's numerical laws are stepped natively in `CuriousContraptions.tests` (`WorkshopPhysicsEngineTests` and the `WorkshopPhysicsLaw*Tests` files): most step `WorkshopPhysicsEngine` directly on the admitted world bytes, and the scene tests run the production `WorkshopSimulation` through the worker's `BrowserGpuTransport`. The required local solution run also covers the runner's own tests in `tools/E2eRunner.Tests`, which use the browserless inputs under `Fixtures/`.

`NodeHarnessTests` discovers strict TypeScript sources matching `tools/*.test.ts` and `tools/runtime/**/*.test.ts`, using the browser deferral list to exclude the suite-support files. In the required local run, pinned Node v26.12.1 runs a separate `node --experimental-vm-modules --test` process for each emitted `.js` file under `.runtime-build/`. A harness passes with exit code 0, a complete TAP plan, at least one test, and no failures, cancellations, skips, todos or `not ok` lines. Missing emitted files and processes that exceed the five-minute wall limit fail the check. The game-system proof covers the C# solution's test projects and these runtime harnesses. Vendored tooling tests are outside that scope under AGENTS.md.

## Deferred browser tests

Browser/E2E tests are disabled until the post-catalogue browser phase under the AGENTS.md browser exception. The single list in `tools/E2eRunner/BrowserDeferral.cs` gives each test's reason, re-enable gate and owner. It covers the Chrome suites (`tools/e2e/*.test.ts`), the Run/Reset snapshot unit checks above, `tools/workshop-close-findings.test.ts`, `tools/workshop-console.test.ts` and the 15 named `tools/E2eRunner.Tests` methods that need the browser-suite toolchain. That toolchain uses tsx 4.23.15, TypeScript 6.0.3 and @types/node 26.0.1 from the npx cache, Playwright types from the Homebrew Playwright MCP, and the pinned `flatbuffers` runtime from the root `package.json`, installed by `npm ci`.

After the [matching local builds](../../docs/delivery-workflow.md#reproducible-local-verification), use the generated filter for the required local solution tests:

```sh
local_deferred_filter=$(dotnet run --project tools/E2eRunner --no-build -c Debug -- deferred-filter)
dotnet test CuriousContraptions.slnx -c Debug -f net10.0 --no-build --no-restore --nologo -noAutoResponse \
  --filter "$local_deferred_filter" -- RunConfiguration.TreatNoTestsAsError=true
```

`BrowserDeferralTests` checks the list entries and the generated filter. It accounts for every test file of the game system outside the C# test projects as a `NodeHarnessTests` runtime harness or a deferral-list entry. Its named `OutsideTheSystemProof` scope identifies vendored tooling, evidence and runner fixtures. The required full local solution round executes the C# test projects and the admitted runtime harnesses with the generated filter. CI builds and deploys production and supplies artifacts for the post-catalogue browser phase.
