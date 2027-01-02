---
title: 'The build takes exactly the tools and packages that the repository names'
type: 'chore'
created: '2027-01-02'
status: 'in-progress'
baseline_commit: '7f4fd976'
review_tier: 'one informed review'
---

# Contract

What builds and deploys the page is named in the repository, in one place each, and cannot change without a commit. Nothing in the game changes: every project resolves the same packages as before. No commit, build or test needs the network for a check of its own.

| What | The one rule | Where |
|---|---|---|
| GitHub's actions | Each is named by its commit, with its version in a comment | `.github/workflows/pages.yml` |
| Package versions | A project names the package only; a version there fails the restore | `Directory.Packages.props` |
| Package source | nuget.org, whatever a computer's own settings add | `nuget.config` |
| .NET SDK | 10.0.403 and no other | `global.json` |
| Node | 26.12.1 or a later 26, or npm refuses. GitHub and the full round use exactly 26.12.1 | `package.json`, `.npmrc` |
| npm packages | No script of a package runs at its installation. A new version is taken when it is a week old; a locked one at once | `.npmrc` |
| Known faults in packages | GitHub asks npm and NuGet and only reports: one line, a warning on the run when something was found or an audit could not run, and the complete report as an artifact. It runs after the page is uploaded. An audit without an answer after two minutes is ended and reported as not run | `tools/lint/audit.ts` |

Also: the checkout on GitHub keeps no credentials, and the deploy job ends after 15 minutes at the latest.

`upload-pages-artifact` goes from v3 to v4.0.0, because v3 names the action that it calls by a tag. v4.0.0 leaves out files whose name starts with a dot. In `AppBundle` these are three `.stamp` files of the .NET SDK, which nothing on the page reads, and were `.nojekyll`, which is deleted. Only main runs this action, so the live playtest shows it first.

# Deleted

- `CuriousContraptions.web/global.json`, a second and looser choice of the SDK. In that folder `dotnet --version` now finds the root file.
- The version on every `PackageReference`, and the comments that asked for the same version in five projects.
- NuGet's own audit in every restore (`NuGetAudit`). It was the one thing that made a restore fail without a network.
- `.nojekyll`, in the workflow and in what `tools/E2eRunner` asks of a published artifact: the upload leaves it out.

# Guards

In `CSharpStaticGateTests`: each action has a commit and a version, in whatever form its step is written; `nuget.config` and `Directory.Packages.props` equal their pinned copies; those two and `global.json` stand in the root only; no project chooses a version or source of its own; `global.json` names the one SDK and nothing else; and only the two steps of the audit follow the upload of the page, which they cannot stop and can delay by at most ten minutes. In `tools/E2eRunner.Tests`: `AuditTests`, with stand-ins for npm and .NET.

# Why no full round

This is the row "Tests, tools or build order only" of AGENTS.md. No compiled input of the game changes: two fresh trees, one with these files and one without, resolved the same packages in all 110 projects.

# Checks

- In two scratch trees: with the network refused, the restore failed only on NuGet's audit (NU1900), and passed with the audit off. `npm ci` with `.npmrc` passed with and without the network.
- `tools/lint/audit.ts` ran on a scratch tree: no known fault in either list. With the network refused it gave one warning with both reasons and ended with 0. The answers for a package with a known fault were taken from real ones: Newtonsoft.Json 12.0.1 and minimist 1.2.0.
- On the changed tree, before the merge of `74edcf9e`: the strict builds without a warning, `tools/LifecycleContract` with 474 checks and 0 failures, and the maintainability gate passed.
- On the tree merged with `e3e7204f`:
  - With every web address refused, `npm ci --offline` and both restores with `--force` passed.
  - The strict builds gave no warning, and `tools/LifecycleContract` made 474 checks with 0 failures.
  - `VerifyPolicy.cs --coupling`: 6,832 dependencies, 0 violations, canary passed. Its fixtures: 78 passed.
  - The chosen test classes, 75 in six test programs: Passed 2,494, Failed 0, Skipped 0. Chosen were all classes of the five tool test programs, and those of the game's tests that read a changed file, a build file or a `.ts` or `.js` file.
- On the tree merged with `539f6b3a`:
  - The strict builds gave no warning. `VerifyPolicy.cs --coupling`: 6,890 dependencies, 0 violations, canary passed.
  - All classes of `CodeGate.Tests` and `E2eRunner.Tests`, and the 28 classes of the game's tests that are in or read a file of that merge: Passed 2,116, Failed 0, Skipped 0.
  - The Release publish, and the pack check on the pack that it wrote. What came later changes nothing that the page is built from.
- On the tree merged with `1b39ec13` and repaired after the reviews: the strict builds gave no warning; `VerifyPolicy.cs --coupling` found 0 violations. `E2eRunner.Tests`: Passed 777, Failed 0, Skipped 0. `CodeGate.Tests` failed once, on the older guard named below; after its repair and fresh builds: Passed 402, Failed 0, Skipped 0.
- On the tree merged with `5412e302`: the strict builds gave no warning; `VerifyPolicy.cs --coupling`: 6,890 dependencies, 0 violations, canary passed. The test classes and the pack check run on the commit itself, before its approval.

# Review

Of `e4b10ad8`, one blind and one informed. Repaired together, with the merge of `1b39ec13`:

- The audit stood before the uploads without a limit, so a registry that stalls could use up the job. It now comes after them, and each audit has a limit. Its two new cases failed before the repair. The older guard that forbade `continue-on-error` in the whole workflow now forbids it everywhere but in the two steps of the audit.
- A project file could turn the central versions off or add a source, `global.json` was checked for its place only, and an action written as `- { uses: … }` was not seen. The patterns of the three guards were applied to texts with each defect and refused them all, and accepted the three controls. The tests themselves ran on the repaired tree only.
- `.nojekyll`, the two READMEs and the file list of `publish-slice`.

Of `5b543b5e`: both reviews passed, with two Low points, repaired in the merge of `5412e302`. A real check added behind the upload could have passed with `continue-on-error`, so the guard now allows the two steps of the audit there and no other. And the audit can delay the page, which waits for the whole build job, by the sum of its two limits.

That merge deletes `tools/Ownership/SourceInventory.cs`, which this slice had only told about the new settings files.

# Later

S8b, the lock files for NuGet. They are apart because they can stop a publication: the game project has two packages more in Debug than in Release. Still open, for the same slice: GitHub warns that the pinned actions target Node 20 and runs them on Node 24.

# Publication

Pushed as `bc0cc541` on 2 January 2027, 14:03, with SnapshotApproval.

- Tests on that commit: 72 classes, Passed 2,421, Failed 0, Skipped 0 (run `20270102T052125.5307950Z-60cf3958`); three scan classes, Passed 87, Failed 0, Skipped 0 (run `20270102T060010.2182400Z-b3ff79f6`).
- Pages run 53257652637 succeeded and deployed at 06:19:56 UTC, build mark 639344675510200525.
- `upload-pages-artifact` v4.0.0 and the audit worked at their first run there. The audit found no known vulnerability in the npm and NuGet packages.
- Live playtest: 28 of 28.
