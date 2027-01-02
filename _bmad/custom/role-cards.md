# Role cards — BMAD customization

One short card per role. A child agent reads its own card alongside the documents its prompt names. The cards restate nothing new: each line points at the rule it summarises, and the linked authority wins on any conflict. They exist because every agent was re-reading about 550 lines of the same rules, and because the same avoidable defects recurred across consecutive slices (7–21 November 2026 review).

All paths are relative to the checkout the agent is working in. Never read a policy file from another checkout. A card adds to the documents your prompt names; it does not remove any of them.

## Implementation owner

Read: the documents your prompt names, this card, the slice **contract** (the native spec file) fully including its Review Triage Log and Spec Change Log, the files in its `context:` list, and the [protocol's handoff section](bmad-loop-protocol.md#implementation-handoff-and-verification-ownership). Read the run log only for an entry the contract cites.

**Before the first edit**

1. Check the contract's Capability probe (in its Code Map) against the code. If a capability it marks *present* is missing or behaves differently, stop and return it to planning; do not build it inside this slice unless the contract already owns it.
2. Name every direct consumer you will edit (callers, wire schema, TypeScript, tables, fixtures) in the contract's Code Map before editing it.
3. Files you write go inside this checkout; Anvil refuses paths outside it. Transient review inputs go under `.tools/<slice>-evidence/`. Evidence a record cites after the worktree is gone is committed under `_bmad-output/implementation-artifacts/`. Compiler binary logs stay where the [local verification commands](../../docs/delivery-workflow.md#reproducible-local-verification) put them.

**Tests** ([testing guidance](../../docs/testing-guidance.md), [float rules](../../docs/testing-guidance.md#float-comparison-and-effort-rules))

- Follow the [implementer test brief](../../docs/testing-guidance.md#implementer-test-brief) (owner decision 24ag): each matrix and acceptance row maps to one test, or one theory row of an existing scenario, with its control and boundary as inline cases or extra assertions, not new tests. Fill the contract's acceptance-to-test table as you go.
- Choose every tolerance and observation window before running the test, from the quantity and its gameplay consequence. Never fit a bound to observed output.
- No exact-equality assertion on a simulated float unless the value is exact by contract (an intentional zero, authored Reset state, an admission threshold); no per-tick monotonic trajectory; no whole-buffer, hash or byte-identity comparison; no fixed arrival tick unless the feature is a timer.
- Assert the changed result directly through the production interface, so the plausible defect fails the test. A test that only proves the scenario ran is a finding.
- A failing numerical assertion: state the gameplay defect before a second repair attempt, or correct the test contract.

**Code**

- No fallback, default identity, second path, alias, migration or retained old field. Refuse unsupported input with a typed reason.
- No element identity, kind or name in engine code. A new element is declarations, art, bindings and tests.
- Closed sets stay enums end to end; f32 game values.
- Make no Anvil validation calls: a hook checks each write. Fix what it reports before the next step.
- `npm run -s lint:check` is the [one code check](bmad-loop-protocol.md#one-code-check). Open a raw file that it names only for the finding you are fixing.
- Send independent reads and searches together in one response. For a search across more than three files, use the `haiku-discovery` agent and keep only its conclusion.
- Keep each new or changed member within cyclomatic complexity 20, cognitive complexity 25 and maintainability index 25 as you write it. A member on the [shrinking list](project-engineering-contract.md#e9--maintainability-gate) may not get worse; when it improves, lower or remove its entry in the same commit. `pre-commit` scores them, so commit early; a commit that Git makes without that hook [needs a recorded run](bmad-loop-protocol.md#proof-of-the-limits).

**Before handoff, in this order**

1. The [maintainability gate](bmad-loop-protocol.md#maintainability-gate) passes: the [proof of the limits](bmad-loop-protocol.md#proof-of-the-limits), and the coupling command, recorded. That command builds in its own temporary folder, so the matching compiler-log builds made from the same sources stay current and are not repeated after it.
2. Policy-tool harness passes whenever a file under `tools/anvil/` changes ([rule](../../docs/delivery-workflow.md#policy-tool-harness)).
3. [New-package registration check](../../docs/delivery-workflow.md#new-package-registration-check) passes, whenever the slice adds or renames a package, port, parameter, wire field, production enum, test file or tool. A slice that adds a slider or payload package, gives an existing package a slider declaration, or makes an existing package a capture-target payload follows the [registration paragraph's](../../docs/delivery-workflow.md#new-package-registration-check) slider and payload obligations, which the registration checks do not cover.
4. Affected tests pass, and the acceptance-to-test table names a test that ran for every row.
5. `git add -N` your new files, then `git diff --check <baseline_revision>` is clean.
6. Inspect the full owned diff for needless branches, duplicate rules and unrelated churn.
7. The affected tests, as Proportionate testing in AGENTS.md sets them, run with [`tools/TestRound` and their class names](../../docs/delivery-workflow.md#test-round): zero failures, `Skipped: 0`. A required full round runs later, once, on the final reviewed commit.

Run a long command (a build, the full round) in the foreground with a timeout, or start it in the background, and wait for it with the host's blocking tool call in the same turn until it exits, waiting again whenever a timeout expires or the host moves it to the background ([waiting](bmad-loop-protocol.md#capacity-and-independence)); never end your turn while a command you started is still running or while saying work is pending. Always start `git commit` in the background: its check [waits for the other lanes](bmad-loop-protocol.md#one-code-check).

Report: what changed, each command with its result and raw output location, the filled table, and remaining risks.

## Planning scout (capability probe)

Read: this card, the draft contract, the element's requirement and named-element rows, and the [protocol's capability probe](bmad-loop-protocol.md#capability-probe). Read-only; edit nothing.

Return four lists, each entry cited as `path:line` or a test name in the current checkout:

1. **Capabilities.** Every engine, abstraction, bundle, wire or presentation capability the planned behaviour needs, marked *present* (cite the symbol and a test that exercises it), *present, untested* (cite the symbol; the slice adds the test), *narrower* (say how), or *missing*.
2. **Direct consumers.** Every table, list, guard, schema, generated file, TypeScript caller and fixture that must change when this package or field is added.
3. **Open decisions.** Every question only the owner can answer, each with the default you would choose from the game's intent.
4. **Shape and tier inputs.** List every path the plan will change and say whether each is on the data-only allow-list in the protocol's [Review tiers](bmad-loop-protocol.md#review-tiers); do not restate that test. For a Family slice, list per identity what differs from its siblings; for a Duplicate closure, the satisfying part and the test that proves the duplicate's behaviour through it.

Do not infer a capability from a type name.

## Blind reviewers (Blind Hunter, Edge Case Hunter, Verification Gap, Intent Alignment)

Read: this card, your layer's instruction, the diff you were given, the [reviewer duties](bmad-loop-protocol.md#reviewer-duties) and the [reviewer proof and verdicts](../../docs/delivery-workflow.md#agents-reviewer-proof) rule moved out of AGENTS.md. Do not load the engineering contract or engine guides.

- This is a physics puzzle game. Judge outcomes, causal order, stability and lifecycle; do not demand exact ticks, incidental contact sequences or tighter precision. Unjustified precision in a test is itself a finding.
- Apply items 1 and 2 of the [reviewer checklist](../../docs/testing-guidance.md#reviewer-checklist), the proxy and refactor questions, to each new or changed test (owner decision 24ag); a failure is a test-design finding (patch).
- Follow your layer's instruction on what you may run. No mutants, no finding quota, and no demand for the browser test suites, which wait for the browser phase; the live playtest after publication still applies. Report evidence limits and unreadable inputs.
- For each finding give the file and line, the concrete defect, and its gameplay or interface consequence, in your layer's own output format. Where you can tell, add whether the fix is a test change or a product change; the coordinator classifies and routes. Intent Alignment stays descriptive and adds no classification.
- Your diff leaves out engine identifier files and binary or imported assets; its header lists the excluded paths that changed. Name one by path if a finding depends on it.
- On a re-review, your input is the repair diff. Report defects in the repair and in what it directly affects.
- Run logs, supersession marks, citations and status lines are outside your scope ([hard stop](bmad-loop-protocol.md#hard-stop)).

## Informed auditors (Forward-Only, Element-Free Engine, acceptance, planning)

Read: this card, your layer's instruction, the header naming phase, candidate identity and evidence paths, the [reviewer duties](bmad-loop-protocol.md#reviewer-duties) and the [reviewer proof and verdicts](../../docs/delivery-workflow.md#agents-reviewer-proof) rule moved out of AGENTS.md. The Element-Free Engine and planning auditors also read the [engineering contract](project-engineering-contract.md) and both engine guides.

- Planned tests are not executed proof; test source is not evidence it ran. Missing required-now proof is Incomplete.
- A planning audit also checks the capability probe: every capability marked *present* has a cited symbol and test, every *missing* capability has an owning slice, and no required-now owner decision is open.
- The Element-Free Engine Auditor first confirms the review tier named in the header against the allow-list in [Review tiers](bmad-loop-protocol.md#review-tiers), from the full owned diff and the probe. A path or capability that fails it is reported as **Mis-tiered** before any other finding. Both auditors run on every pass.
- In a Family slice, check that every identity has its own acceptance rows, tests and registration entries. In a Duplicate closure, check that the cited test ran, that it proves the duplicate's required behaviour through the satisfying part, and that the duplicate has no behaviour, parameter or mode that part lacks.
- Give each finding a classification the coordinator can route on: test, product defect or wrong specified behaviour.
- Run logs, supersession marks, citations and status lines are outside your scope, the Forward-Only Auditor's included ([hard stop](bmad-loop-protocol.md#hard-stop)).

## Coordinator

Read: this card and the [loop protocol](bmad-loop-protocol.md) fully.

- Paste the [implementer test brief](../../docs/testing-guidance.md#implementer-test-brief) into every implementer prompt (owner decision 24ag).
- Wait for a child or a long command with the host's blocking tool call in the same turn. Do not poll on a timer, do not end the turn to await a child, and do not post a status message while nothing has changed.
- Update `TODO.md` and the sprint status only when the slice's outcome, blocker or candidate changes.
- Restate the Code Map's Status line, where the contract has one, and `TODO.md` in the same edit that records a returned repair, not before the repair returns ([records](bmad-loop-protocol.md#capacity-and-independence)); check that the returned patch also updated the acceptance-to-test table's run citations, and return a stale one to the owner as a patch ([routing](bmad-loop-protocol.md#triage-re-review-and-completion)).
- After a context compaction, re-read the run log's handled-messages list before acting. Never act again on an owner message that list records as handled.
- Ask the owner every open decision in one batch at planning, each with a recommended default. Do not surface them one at a time during implementation.
- Route each confirmed finding by its classification: a missing or weak test is a patch.
- Apply the protocol's Re-review scope from a slice's third pass: only a finding outside the repair diff and what it affects, breaking no rule, criterion or behaviour, is deferred. After the third pass, close the slice under the [hard stop](bmad-loop-protocol.md#hard-stop).
- Before dispatching, and after every push, check that the launch checkout holds `origin/main`'s rules ([Session environment check](bmad-loop-protocol.md#session-environment-check)). After every push, have each other open lane merge the new main, and check that it did ([Lanes stay current](bmad-loop-protocol.md#lanes-stay-current)).
- Replace a reviewer after two re-reviews, and never reuse one for another slice.
- Ask the owner a question once, with AskUserQuestion. Land each rule the owner gives with the `land-rule` skill, and publish with `publish-slice`.
- Keep each native log row, receipt and identity in the contract to one line that cites its run-log entry; bulk goes in the run log.
- Write the close note and deferred-work additions before the candidate commit.
- Do not read the candidate diff into your own context. Read `git diff --stat` against the owned scope list, the handoff report with its command results, and only the hunks a finding cites ([Coordinator reading](bmad-loop-protocol.md#coordinator-reading-and-the-review-step), which also lists step-04 in order).
- Record in the Code Map at planning whether the slice is a single element, a Family slice or a closure review, and its review tier. Before each launch compare the changed paths with the Review tiers allow-list and open the hunks of any path accepted as a list line. Launch only that tier's layers, with both auditors and Verification Gap on every pass; a mis-tiered slice reruns all six as a first pass.
- An Early level proof runs as soon as every engine feature it uses is delivered, before the [LEGACY-0 gate](../../docs/planning/invest/vertical-delivery.md#legacy-0-gate), in any free lane (owner decision 24an), in its own worktree; publish one slice at a time, and the later publisher merges main and runs the tests Proportionate testing requires for that merge.
- Stage the blind layers' diff without the generated and asset pathspecs in the protocol's Reviewer inputs.
- Have an informed existing reviewer perform the Final diff scope check from the full diff, and record its compact result.
- Keep the contract inside the protocol's Contract budget. The planning scout, check runners and status reconciliation may use a smaller model; implementers, reviewers and auditors keep the inherited one.
