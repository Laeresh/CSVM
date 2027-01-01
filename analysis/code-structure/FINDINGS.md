# Code structure: cycles, order, clusters

**Question.** Which types and namespaces of `CSVM/src` depend on each other in a circle, which references
point against the family order, and which parts of the largest classes share no state with the rest?

**Verdict.** At `daf6369d1`: 64 type cycles, the largest of 101 types in the career, 87 net messages and 48 types in
the original's menus. The largest in `Mech3` has 30, all in `Mech3.Generated`. None of the 10,234 pairs of types
that refer to each other across a namespace points upward. The clusters that share the least state have types of
their own, and "Clusters that stay in their class" says why the others do not.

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

`analyse.py` answers from those files. Its header lists the commands `cycles`, `upward`, `clusters` and
`users`. It reads the family ranks and the order inside the families out of
`CSVM.Tests/FamilyOrderTests.cs`. `clusters` needs `networkx`.

## Clusters that stay in their class

`clusters` counts the fields a cluster shares, not the methods and properties it calls on its class. With those
counted, most of what these clusters read is used by the rest of the class too. A type of their own would take most of
the class with it, or read it back member by member:

| Class | Cluster | Lines | Members of the class it reads | Of them used by the rest too |
|---|---|---|---|---|
| `AnimRuntime` | Target resolution, what is left beside its resolver type | 84 | 8 | 8 |
| `AnimRuntime` | Effect copies and their lifetimes | 142 | 17 | 15 |
| `AnimRuntime` | Mission triggers and hook seeds | 149 | 22 | 13 |
| `SceneBuilder` | Replacement art | 203 | 25 | 20 |
| `CampaignDirector` | Roster build, one long sequence | 230 | 16 | 15 |
| `WeatherRig` | Lightning | 154 | 41 | 26 |
| `WeatherRig` | Zone changes | 139 | 34 | 27 |
| `CareerDirector` | Relaunch and wire words | 150 | 31 | 24 |
| `CareerDirector` | Guests' start | 64 | 11 | 8 |
| `Launcher` | XR start and options | 85 | 10 | 7 |
| `OriginalShell` | Credits and dialogs, which set the shell's own focus | 34 | 16 | 12 |

The blend base of `AnimRuntime`'s hook seeds stays by
[ADR 0002](../../docs/adr/0002-types-of-their-own-inside-animruntime.md).

## What its answers are worth

- **Measured.** The references, the cycles, the line counts and the members' reads come from the compiler's
  binder. Both ends of a reference are folded to the outermost type.
- **Inferred.** `clusters` groups members by the state they share, with a modularity search. It does not see
  the order of calls inside a simulation step. State that more than 12 % of the members read is left out,
  and so are members of more than 170 lines and the build and step sequences.

## Instrument bugs

- A local, a parameter and a local function carry the containing type in Roslyn, so a filter on that alone
  counts them as members. The blast damage cluster then reads 84 fields instead of 13.
- Compiled metadata holds no read of a `const` or an enum member, because the compiler inlines both. Only the
  source shows them, which is why `FamilyOrderTests` reads it as well.
- A type the code uses without writing its name, as in `is { } stats`, has no reference here. The
  metadata has it, so `FamilyOrderTests` can list a pair that `upward` does not count.
- Godot's source generators do not run here, so names they generate do not bind and are missing.
