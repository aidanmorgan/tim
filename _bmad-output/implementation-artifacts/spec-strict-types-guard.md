---
title: 'Strict type checking cannot be switched off and cannot miss a file'
type: 'chore'
created: '2027-01-01'
status: 'in-review'
baseline_commit: 'ca531ecf'
review_tier: 'one informed review'
---

# Contract

Owner, 31 December 2026: "Can we also add checks to make sure that we are always using strict types".

**Behaviour.** `npm run lint:check` runs `tools/lint/strict-types.ts`, so the commit hook, a full round and a publication run it. It fails and names the file when a TypeScript file belongs to no project, a project lacks or overrides a strict option, a `tsconfig` is not in the list of checked projects, or a `.js`, `.jsx` or `.tsx` file exists. TypeScript's own parsed configuration and program give the options and files. Left out: `.agents/`, `.claude/skills/`, `_bmad/`, `_bmad-output/`, and what the repository's `.gitignore` files name.

**One owner of the options.** `tools/strict-options.json` holds the eight options that all three projects shared; the three extend it. The guard names the options itself, so a line deleted there is a finding.

**Not here.** Parts 2 and 3 of the plan. No option that reports something today was turned on. `verbatimModuleSyntax` and `isolatedModules` report nothing in the runtime project but could change the emitted modules, so they stay out of it.

# Named gap: nothing required compiles `tools/e2e`

The guard checks the options and the file list of `tools/e2e/tsconfig.json`, but only `TypeCheckTests` compiles the project, and that class is deferred to the browser phase. A type error there passes every required run. There was none on 1 January 2027.

**Conditions for closing it**, in the later slice for which the owner has approved a locked `playwright` package:

- That package replaces the Homebrew path in the project's `tsconfig`, which a machine need not have.
- The project imports the generated modules in `tools/e2e/.wire` and `.enums`. The commit hook runs `lint:check` before its builds, in a copy of the staged files without them, and `tsc` fails there. So the hook must generate them first, or compile this project after its builds.

# Acceptance

The guard tests itself on each run, with real files in a temporary folder that uses the real options file.

| Row | Proof |
|---|---|
| A sound folder with an ignored build output gives no finding | `checkItself`, case 1 |
| A file in no project | case 2 |
| A strict option missing from the options file, for each project | case 3 |
| An option overridden, a part of `strict` overridden, checking switched off | cases 4 to 6 |
| A project that nothing checks | case 7 |
| A stray `.js` | case 8 |
| A `.tsx` file, also when a project holds it | case 9 |
| A stray `.js` that only the person's own ignore file names | case 10 |
| A file outside `tools/e2e/` that only a `tools/e2e` file imports | case 11 |
| An entry for a file that is gone | case 12 |
| A changed options file rebuilds the runtime | input of `BuildRuntimeTypeScript`, pinned in `CSharpStaticGateTests` |

# Fixtures of E2eRunner.Tests

| File | Decision |
|---|---|
| close-finding, crash, env, fail, hang, no-tests, pass, wait | Checked by `tools/lint/tsconfig.json`. `env` and `wait` read three environment variables with brackets now |
| import-error | Wrong on purpose: it imports a module that does not exist |

# Deleted

- The 21 `docs/*.playwright.js`, approved by the owner on 31 December. Nothing runs them. Their recorded results (`docs/general-*-qualification-results.json`) and decision 24at still name them, as records.
- `allowJs` and `checkJs` in `tools/e2e/tsconfig.json`: no JavaScript file is left there.
- The assertion on `strict` in `TypeCheckBoundaryTests`: the guard covers it.

# Review

One informed review of `acdffd8b`, 1 January 2027: Fail, narrowly. The design, the options and the deletions were confirmed. Repairs, each with a case that failed first where it concerns the guard:

1. `.tsx` is refused like `.jsx`: the suppression search and the complexity limits do not read it (case 9).
2. A person's own ignore file no longer hides a file (case 10). The case plants a `.gitconfig` in a temporary home folder. A setting local to the planted folder would test nothing, because the guard asks a separate, empty repository.
3. A file outside `tools/e2e/` no longer counts as checked through that project, which no required run compiles (case 11).
4. The loop protocol names the `tools/e2e` exception.

Re-review of `964a70de`: the four repairs close their findings. Case 9 did not prove its row, because without a `jsx` option TypeScript left the `.tsx` file out of the project. The planted project has the option now; `tsc --listFiles` on the same planted files names the file with it and not without it.

# Run log

- Before the commit: `tsc` on the three projects, no errors; the emitted runtime files are the same as before; the resolved options of the runtime and lint projects are the same, apart from `allowImportingTsExtensions` in lint.
- The guard passed in the checkout and in a copy of the staged files that is not a repository, with the hook's Git variables set.
- `acdffd8b`: the hook passed. `tools/TestRound`, seven classes: 275 passed, 13 failed, 0 skipped. All 13 are in `CSharpStaticGateTests` and `WireSchemaGuards` and say that `CSHARP_STATIC_GATE_BINLOGS` is not set: the run was started without the five compiler logs. The runs after the repairs have them.
- `964a70de` (repairs) and `e6a8bf71` (merge of main `ba91b74b`): the hook passed on each. `CSharpStaticGateTests` and `WireSchemaGuards` on each: 154 passed, 0 failed, 0 skipped. `npm run lint:check` passed on the merge.
- Not run again after `acdffd8b`: `WorkshopWireBuildTests`, `TypeCheckBoundaryTests`, `SuiteProcessTests`, `IdentityTests`, `BrowserDeferralTests`. They read neither the files of the repairs nor what main brought.
- The commit of the last repair: `WireSchemaGuards` reads every `.ts` file, so it runs again there. The hook runs `CSharpStaticGateTests` and `lint:check`.
