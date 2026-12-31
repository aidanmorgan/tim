---
title: 'Agents that try to break the live game, and the never-twice skill'
type: 'chore'
created: '2027-01-01'
status: 'in-review'
baseline_commit: '1e64e651'
review_tier: 'set by the coordinator'
---

# Contract

Owner decision 24bb, 31 December 2026. Documents and agent configuration only, so the commit hook is the only test run and no live playtest is needed.

| Row | Place |
|---|---|
| The rule, once | [Agents that try to break the live game](../../docs/delivery-workflow.md#break-it) |
| Owner words, our words and the coordinator's placing kept apart | 24bb in [owner decisions](../../docs/planning/elements/readiness/owner-decisions-2026-11-22.md) |
| Readers are led to it | The Reserved lane line of `AGENTS.md`; step 10 of `publish-slice` |
| The skill | `.claude/skills/never-twice/SKILL.md`, named in the Skills line of `AGENTS.md` |
| "No browser gate" cannot be read as "no live playtest" | The blind reviewers' card in `role-cards.md`; Reviewer duties in the loop protocol |

**Decided.**

- A batch stays complete when these agents find a fault: complete means that the live playtest passed (24ap). The fault is a repair of its own.
- No page is called the playability list. New findings are the entries of `deferred-work.md` whose destination is the playability lane; the lane's planned slices are in `spec-play-clear.md`. The rule links both.
- 24bb records both choices of the owner's one answer, so the skill has no number of its own.
- The skill lets a rule name a file that is right to do what the rule refuses, as the loop protocol does. A list of files that are still wrong needs the owner's agreement.

**Not changed.** `AGENTS.md` and the loop protocol agree on `bad_spec`: a missing or weak test is a patch in both.
