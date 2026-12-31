---
name: never-twice
description: Turn a mistake that was corrected before into a type, lint rule or test that blocks it. Use whenever the owner, a reviewer or a playtest corrects something that an earlier correction, rule or review already covered ("again", "I already said", "same as last time").
---

# Never correct it twice

A mistake that comes back after a correction needs a guard, not another reminder.

1. **Find the earlier correction.** Search the owner decisions, the slice records and `deferred-work.md`, `git log`, and the memory. If there is none, this is a first correction: fix it and stop here.
2. **Name the mistake** in one sentence that covers every form of it, not only the case in front of you.
3. **Choose the strongest guard that can see it**, in this order:
   1. **A type** that makes it impossible: an enum, a typed ID, a required parameter, a member that is no longer public.
   2. **A lint rule**, for what the syntax shows. For this project's own rules: ast-grep, in `tools/lint/rules/` with its cases in `tools/lint/tests/`. For a standard rule: `.oxlintrc.json` for TypeScript, `.editorconfig` for the C# analyzers. The [one code check](../../../_bmad/custom/bmad-loop-protocol.md#one-code-check) says what else runs and what a rule must meet.
   3. **A test.** For behaviour, a test through the defined interface ([testing guidance](../../../docs/testing-guidance.md)). For structure that needs types or build data, a guard test such as those in `CuriousContraptions.tests/CSharpStaticGateTests.cs`.
   4. **A written rule**, only when none of the three can see it. Say why, and use the `land-rule` skill.
4. **Prove it both ways.** The old mistake fails and correct code passes. Give a lint rule a case of each. Run a test on the code before the fix. Do not break working code to show it.
5. **Fix every present case** in the same change. Do not keep a list of files that may stay wrong unless the owner agreed to it. A file that is right to do it is named in the rule, with the reason.
6. **Publish it** with the `publish-slice` skill. Delete or shorten a written rule that the guard now replaces.

Report the mistake, the earlier correction, the guard and its place, and how many cases were fixed. Until it is on `origin/main`, say "written, not yet on main".
