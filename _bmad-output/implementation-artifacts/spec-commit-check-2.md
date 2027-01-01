---
title: 'The commit check no longer exports the game with Godot'
type: 'chore'
created: '2027-01-02'
status: 'in-progress'
baseline_commit: '49272c4d'
review_tier: 'set by the coordinator'
---

# Contract

Two builds of the commit check also ran Godot: the solution build imports the game's files, and the web build exported them. [Both sometimes crash](deferred-work.md#godot-exporter-crash), and then a sound commit is refused, in any lane. This part removes the export. **The import stays, so a crash there can still refuse a sound commit.**

- **No export where only the compiler is wanted.** The commit check, the full round, the maintainability gate and the documented commands build the web host with `-p:TwoDogExportPack=false`. Each C# file is compiled as before.
- **No import in the maintainability gate.** It builds the solution with `-p:TwoDogAutoImport=false`, because it reads only compiled assemblies and compiler output.
- **The commit check, the full round and the documented commands keep the import.** They run test classes of `CuriousContraptions.tests`, and every class there first waits for one shared start of the Workshop (`NativeSceneFixture`), which loads imported icons. Tried in a fresh copy without the import: the compiler calls were the same, but all 192 test cases of the two gate classes failed at that start. To leave it out, the gate classes would have to move to a project without that start.
- **The pack is checked before a publication that can change it.** `publish-slice` builds and checks it when scenes, art, export settings, packages or the tools that write and check the parts list change. Until now only GitHub checked it, after the push; the commit check made a pack and never looked into it.
- **GitHub is unchanged.** It imports and exports as before, needs the pack for the page, and checks it before the upload.

**What is lost:** an export that fails is no longer seen at the commit, but at the pack check or on GitHub.

**Not in this part, next on `commit-check-3`:** the C# limits in the commit check; the staged files in `pre-merge-commit`; `tools/Preview` on a used port.

# Acceptance

| Row | Proof |
|---|---|
| The commit check builds the web host without the export | `CSharpStaticGateTests.TheCodeCheckOfACommitStartsEveryToolAndEveryStepOfTheCSharpGate` |
| The full round's web build runs no export, and no build of the maintainability gate runs Godot | `CSharpStaticGateTests.TheBuildsThatWantOnlyTheCompilerRunNoGodot` |
| The documented web build runs no export | By reading: no test reads documents |
| `publish-slice` asks for the check after every change that can alter the pack | In a throwaway clone, with staged scratch changes. It named a moved scene, new files in `schemas`, `tools/BundleElements` and `CuriousContraptions.Bundle`, a `.csv` in `engine` and in `ui`, an added and a deleted `.gdignore`. It did not name a `.cs` or `.cs.uid` file in `engine` or `ui`, nor a document |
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

**The import.** A fresh copy of this change was built without the import, then again in the same copy with it. All compiler calls are the same: 110 in the solution build, 2 in the playtest build, 93 in the web build and 1 for each of the two tools. Only the second solution build ran Godot, and it left 98 files in the folder of imported files, which had been empty.

**The pack check** of `publish-slice`, in the lane's worktree, which had no pack: 177 s, load 49 at the end, "holds every file its catalogue names and nothing from outside the game's folders". It changed no tracked file.
