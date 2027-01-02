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
| Known faults in packages | GitHub asks npm and NuGet and only reports: one line, a warning on the run when something was found or an audit could not run, and the complete report as an artifact | `tools/lint/audit.ts` |

Also: the checkout on GitHub keeps no credentials, and the deploy job ends after 15 minutes at the latest.

`upload-pages-artifact` goes from v3 to v4.0.0, because v3 names the action that it calls by a tag. v4.0.0 leaves out files whose name starts with a dot. In `AppBundle` these are `.nojekyll` and three `.stamp` files of the .NET SDK; nothing on the page reads them. Only main runs this action, so the live playtest shows it first.

# Deleted

- `CuriousContraptions.web/global.json`, a second and looser choice of the SDK. In that folder `dotnet --version` now finds the root file.
- The version on every `PackageReference`, and the comments that asked for the same version in five projects.
- NuGet's own audit in every restore (`NuGetAudit`). It was the one thing that made a restore fail without a network.

# Guards

In `CSharpStaticGateTests`: each action has a commit and a version; `nuget.config` and `Directory.Packages.props` equal their pinned copies; those two and `global.json` stand in the root only. In `tools/E2eRunner.Tests`: `AuditTests`, with stand-ins for npm and .NET.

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

# Later

S8b, the lock files for NuGet. They are apart because they can stop a publication: the game project has two packages more in Debug than in Release.
