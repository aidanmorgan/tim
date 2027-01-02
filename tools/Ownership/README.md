# Current owners

A library with one job: it reads which work IDs the current planning documents declare as owners. [Coverage](../Coverage/README.md) uses it to check the owner of each requirement. It has no program of its own.

`CurrentOwnerMembership.Read(root)` reads seven documents in `docs/planning/invest`: `engine`, `current-consumers`, `gpu-physics`, `refinements`, `decisions`, `scope-corrections` and `campaign`. `Documents` is the one list of their names; Coverage reads the source clauses from the same documents.

- **What declares an owner:** a heading of level 2 or 3 that starts with a work ID, a cell of the P0 disposition table, and a row of the fixture table, which declares its fixture and its proof. An ID in prose declares nothing.
- **Repeats:** an owner that several documents declare counts once. A fixture has one row only.
- **Refused:** a missing, repeated or malformed table, a malformed ID, a proof whose catalogue owner has no heading, and a document without an owner heading. The `InvalidDataException` names the cause.
- **Limits:** a declared owner says nothing about evidence or approval, and no similar spelling stands for another. A heading with an unknown prefix, such as `GAP-18` or the misspelling `LEVL-070`, is ignored without a message.

The tests are `CurrentOwnerMembershipTests` in `tools/Coverage.Tests`.

The state ownership records of P0-004, in `docs/work-orders/P0-004/ownership`, are evidence of that work. The program that made and checked them is deleted; Git history holds it.
