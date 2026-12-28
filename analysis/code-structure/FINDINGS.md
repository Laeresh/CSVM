# Code structure: cycles, order, clusters

**Question.** Which types and namespaces of `CSVM/src` depend on each other in a circle, which references
point against the family order, and which parts of the largest classes share no state with the rest?

**Verdict.** 55 type cycles, the largest of 87 net messages and 73 types in `Mech3`. 26 of 9,297 references
between namespaces point upward, all of them out of `FlightController`. The clusters, the tables and what follows from them are in
[`docs/PLAN-code-structure.md`](../../docs/PLAN-code-structure.md).

## Running it

Build the game first, because the extractor binds against its `GodotSharp.dll`. From the repo root:

```
dotnet build CSVM/CSVM.sln
dotnet run --project analysis/code-structure -- .
python analysis/code-structure/analyse.py upward
```

The extractor takes about 45 s on four cores and writes to `.scratch/code-structure/`, `Testing/` left out:

| File | Columns |
|---|---|
| `types.tsv` | type, namespace, lines, first place |
| `deps.tsv` | from, to, references, first place |
| `uses.tsv` | from, to, member, references |
| `consts.tsv` | from, to, constant, place |
| `methods.tsv` | method, type, lines, place, longest first |
| `members.tsv` | per member of a type of 1,000 lines and more: lines, place, the state it reads, the members it calls |

`analyse.py` answers from those files. Its header lists the commands `cycles`, `upward`, `clusters`, `users`
and `parts`. It reads the family ranks and the order inside the families out of
`CSVM.Tests/FamilyOrderTests.cs`. `clusters` needs `networkx`.

## What its answers are worth

- **Measured.** The references, the cycles, the line counts and the members' reads come from the compiler's
  binder. Both ends of a reference are folded to the outermost type.
- **Inferred.** `clusters` groups members by the state they share, with a modularity search. It does not see
  the order of calls inside a simulation step. State that more than 12 % of the members read is left out,
  and so are members of more than 170 lines and the build and step sequences.
- **Assumed.** `parts` sorts `Mech3` by the names of its types, `Mech3.Anim` apart.

## Instrument bugs

- A local, a parameter and a local function carry the containing type in Roslyn, so a filter on that alone
  counts them as members. The blast damage cluster then reads 84 fields instead of 13.
- Compiled metadata holds no read of a `const` or an enum member, because the compiler inlines both. Only the
  source shows them, which is why `FamilyOrderTests` reads it as well.
- A type the code uses without writing its name, as in `is { } stats`, has no reference here. The
  metadata has it, so `FamilyOrderTests` can list a pair that `upward` does not count.
- Godot's source generators do not run here, so names they generate do not bind and are missing.
