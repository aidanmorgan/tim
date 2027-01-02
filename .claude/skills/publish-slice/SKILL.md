---
name: publish-slice
description: Publish an approved tim slice to main and prove it arrived, from publish token to live page. Use whenever a slice, hotfix or rule change is ready to push, or someone asks to publish, land, ship or deploy.
---

# Publish a slice

One lane publishes at a time. Work in the slice's own worktree.

1. **Token.** Get the publish token from the coordinator. Without it, stop.
2. **Merge main.** `git fetch origin`, then merge `origin/main` if the lane does not already hold it. Never rebase or force-push. Keep both sides in shared documents. If you end the merge with `git commit`, run that in the background: its check [waits for the other lanes](../../../_bmad/custom/bmad-loop-protocol.md#one-code-check).
3. **Test the merge.** The merge hook ran the quick code checks on a merge without conflicts, and the push hook runs them again on the pushed commit; a fast-forward runs no hook. If either says that the checks did not run, stop. Then run what the Proportionate testing table in `AGENTS.md` requires for the merged change. Use the `full-round` skill only where the table asks for a full round.

   **The pack.** The commit check does not export the game's files. Check them here when the slice changes scenes, art, export settings, packages or the tools that write and check the parts list, that is, when this names a file, or when the slice adds a file or folder to the repository's root:

   ```sh
   git diff --name-only origin/main HEAD -- project.godot export_presets.cfg '*.gdignore' Directory.Build.props Directory.Packages.props nuget.config global.json CuriousContraptions.csproj 'CuriousContraptions.web/*.csproj' assets content elements scenes schemas engine ui tools/BundleElements CuriousContraptions.Bundle ':!engine/*.cs' ':!engine/*.cs.uid' ':!ui/*.cs' ':!ui/*.cs.uid'
   ```

   Then run this with `run_in_background`, about 3 minutes, with the toolchain of `global.json`:

   ```sh
   pack=CuriousContraptions.web/obj/twodog-web/godot.pck
   rm -f "$pack" &&
   dotnet build CuriousContraptions.web/CuriousContraptions.web.csproj --nologo -p:WasmBuildOnlyAfterPublish=true &&
   dotnet run --project tools/BundleElements -- --check-pack "$pack"
   ```

   It must end with `Exported pack: … holds every file its catalogue names`. Godot's exporter and importer [sometimes crash](../../../_bmad-output/implementation-artifacts/deferred-work.md#godot-exporter-crash) with code 139: add the crash to that entry and run the commands once more. Any other failure is a fault of the slice.
4. **Approve.** An independent reviewer gives SnapshotApproval on the exact merged commit.
5. **Push.** `git push origin HEAD:main`, fast-forward only. If it is refused, main has moved: go back to step 2 and merge again.
6. **Prove it landed.** `git fetch origin` and check that `git merge-base --is-ancestor <commit> origin/main` succeeds. For a rule, also read it back with `git show origin/main:<file>`.
7. **Update the launch checkout.** Fast-forward the primary checkout: `git -C <primary checkout> pull --ff-only`. If it has local changes, stop and ask; do not discard them.
8. **Return the token.** The coordinator then has every other open lane merge the new main ([Lanes stay current](../../../_bmad/custom/bmad-loop-protocol.md#lanes-stay-current)).
9. **Deployment.** For a change to the game, wait with Monitor for the Pages run of this commit, or of the newer commit that overtook it. Repair or rerun a failed one.
10. **Load the live page.** Open the deployed game in Chrome with Playwright. Using only a player's controls, check that it starts, place parts, run one machine that uses the change, and reset it. Then hand the commit to the reserved playtest lane for the full play. Once that has passed, and if the change touched engine or interface behaviour or added parts, the coordinator launches [new agents that try to break the live game](../../../docs/delivery-workflow.md#break-it).
11. **Clean up (owner decision 24be).** Once the slice's commit is on main and its playtest has passed, whoever published removes the slice's worktree, its review and measuring copies, its merged branch, and its scratch builds, logs and published bundles.
    - **Look first.** `git worktree remove` deletes git-ignored files, `.tools/` included, without asking. Look in `.tools/` and the other ignored folders (`git status --ignored`). Copy small text evidence, and everything that a record or another lane points to, to `~/.claude/plans/tim-evidence`. Only then remove.
    - **Never force.** Use `git worktree remove <path>` without `--force`, then `git branch -d`, never `-D`. Git then refuses a worktree with uncommitted files and a branch that is not merged. Look at what it refuses; do not force it.
    - A lane that starts its next slice at once keeps its worktree.

Steps 9 and 10 do not apply to a change that touches only documents or agent configuration; its clean-up follows step 8.

Report exactly one status, with the commit:

- **published, live playtest pending**: steps 1 to 8 are done, and the live playtest has not passed.
- **complete**: the live playtest passed on this commit, or the change touches only documents or agent configuration.
- **not published**: say which step stopped it.
