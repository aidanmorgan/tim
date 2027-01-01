---
title: 'The commit check no longer runs Godot'
type: 'chore'
created: '2027-01-02'
status: 'in-progress'
baseline_commit: '49272c4d'
review_tier: 'set by the coordinator'
---

# Contract

The web build of the commit check also exported the game's files with Godot. [That exporter sometimes crashes](deferred-work.md#godot-exporter-crash), and then a sound commit is refused, in any lane.

- **No export where only the compiler is wanted.** The commit check, the full round, the maintainability gate and the documented commands build the web host with `-p:TwoDogExportPack=false`. Each C# file is compiled as before.
- **The pack is checked before a publication that can change it.** `publish-slice` builds and checks it when scenes, art, export settings or packages change. Until now only GitHub checked it, after the push; the commit check made a pack and never looked into it.
- **GitHub is unchanged.** It needs the pack for the page, and checks it before the upload.

**What is lost:** an export that fails is no longer seen at the commit, but at the pack check or on GitHub.

**Next in this branch, not in this part:** the C# limits in the commit check; the staged files in `pre-merge-commit`; `tools/Preview` on a used port.

# Acceptance

| Row | Proof |
|---|---|
| The commit check builds the web host without the export | `CSharpStaticGateTests.TheCodeCheckOfACommitStartsEveryToolAndEveryStepOfTheCSharpGate` |
| The full round and the maintainability gate do the same | `CSharpStaticGateTests.TheWebBuildsOfTheRoundAndTheGateRunNoExport` |
| The documented commands do the same | By reading: no test reads documents |
| `publish-slice` names every folder that goes into the pack | By reading the exporter's list of stored files: `assets`, `elements`, `engine`, `scenes`, `ui` and the project file. `engine` and `ui` hold only C# there, which is why their `.cs` and `.cs.uid` files do not ask for the check |
| GitHub still builds as before and checks the published pack | `CSharpStaticGateTests.CiKeepsTheSameRestoreAndBuilds`, `.ThePublishedPackIsCheckedBeforeItIsUploaded` |
| No compiler call is lost or changed | Measured, below |
| The commands in `publish-slice` make a pack and check it | Run in the lane, below |

# Measurements, 2 January 2027

**Compiler calls.** One tree, `49272c4d`, every build from scratch without a compiler server. Every word of every call was compared, with a hash of every file that it names.

| Web build | Compiler calls | Pack | Time | Load at the end |
|---|---|---|---|---|
| Without the export | 93 | none | 213 s | 34 |
| With the export | 93 | made | 155 s | 29 |
| Without the export, again | 93 | none | 144 s | 41 |

All 93 calls are the same with and without the export, and the same as in the finished commit check of `49272c4d`. The times differ more by load than by the export, so they show no saving. The export's target alone, with everything that it depends on, took 63 s in the tree already built.

**The pack check** of `publish-slice`, in the lane's worktree, which had no pack: 177 s, load 49 at the end, "holds every file its catalogue names and nothing from outside the game's folders". It changed no tracked file.
