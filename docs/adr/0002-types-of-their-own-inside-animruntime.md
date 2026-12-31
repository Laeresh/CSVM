# Types of their own inside AnimRuntime

Supersedes [ADR 0001](0001-dispatch-axis-families-for-animruntime.md), which cut `AnimRuntime` on the
event-kind axis only.

`AnimRuntime` stays the one entry point for its callers. Its inside may be cut along any line on which a
group of members keeps fields that the rest does not touch, whether or not the group is an event kind. The
first two are the `IF` and `ELSEIF` conditions (`AnimConditions`) and the roster-spawned rigs that answer
for a library vehicle (`SpawnedVehicles`).

What 0001 says about the types inside still holds. Each is an internal class of `Mech3.Anim`, constructed
with the dependencies it needs, with no host interface and no registry. What a caller configures stays a
public member of the runtime, and a public entry whose body moved forwards to it. The router keeps its
explicit `switch (ev.Kind)`, and `_rest` stays on the runtime.

## Evidence

- **Fields.** `analysis/code-structure/analyse.py clusters AnimRuntime` groups members by the fields they
  use. Conditions and vehicle parts share no field with the rest. Target resolution shares three.
- **Callers.** `analyse.py users AnimRuntime` counts 69 types that use 147 members, and 82 members with one
  user. `WorldSession` uses 34 members, `WorldEffectsFactory` 26, `Probes` 16, `CrashRigBuild` 15,
  `CutsceneController` 13 and `DestructibleDamage` 12.

## Considered options

- **Interfaces per caller**, the mode-axis split 0001 declined. The census still speaks against it: no two
  large callers use the same slice, and most members have one user, so each interface would have one
  implementation and one reader.
- **Handing the inner types to callers.** A caller would then have to know which of them owns a member, and
  every later cut would change callers.

## Consequences

Callers and suites do not change with a cut. A member that only an inner type reads may become internal to
`Mech3.Anim`'s assembly, as `WorldPos` and `IsSelfNodeRef` are.
