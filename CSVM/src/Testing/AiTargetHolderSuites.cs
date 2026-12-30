using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Extraction;
using CSVM.Flight.Ai;
using CSVM.Flight.Rigs;
using CSVM.Flight.Weapons;
using CSVM.Mech3.Files;
using CSVM.Session.InstantAction;
using CSVM.Session.Roster;
using Godot;

namespace CSVM.Testing;

/// <summary>The three-pilot limit on one target over real rigs, through the live acquisition. The scoring
/// half of the rule is unit-tested; who is counted, and the assigned target, need a roster
/// (docs/org/aiPilot.md "Three pilots to a target").</summary>
internal static class AiTargetHolderSuites
{
    private const string PlaneNode = "player_bhawk";

    [Suite("ai-target-holders",
        "no more than three AI pilots hold one target, over rigs standing in the air: the 'player' role, a name, the held pick and the sweep "
        + "each take a target two others hold and refuse one three others hold; a third holder keeps its own, a third team's pilot counts, "
        + "a refused 'player' goes to the next human and only then to the ranking, a third holder whose hold ends moves on, a place freed by a crash or by a change of target is taken on the next tick, a pilot held on the ground takes none, "
        + "and an order holds past the limit")]
    internal static void AiTargetHolders(TestContext ctx)
    {
        ctx.RequireData(ctx.Data.Planes, $"planes gamez");
        ctx.RequireData(ctx.Zrdr, $"zrdr archive");
        TextureSet texturesPath = ctx.ChapterTextures("C1");
        ctx.RequireData(texturesPath, $"C1 textures");

        var textures = new TextureArchive(texturesPath);
        ProjectilePool? pool = null;
        var built = new List<FlightController>();
        try
        {
            var live = new ProjectilePool(textures, null, null);
            pool = live;
            ctx.Host.AddChild(live);
            var roster = CampaignRosterSuites.Spawner(ctx, ctx.Planes, textures, live);

            FlightController Rig(Vector3 at, int team, bool human = false)
            {
                var rig = roster.SpawnAi(new AiSpawn(PlaneNode, at, at + Vector3.Forward,
                    AiPilot.HoldingCourse(at, at + Vector3.Forward), Team: team, AttackRating: 5))!;
                built.Add(rig);
                rig.PlaceHeld(at, at + Vector3.Forward); // ⚠ Not Held as well: a held pilot takes no place.
                if (human)
                {
                    rig.IsHumanPiloted = true;
                    rig.Pilot = null;
                }

                return rig;
            }

            var near = Rig(new Vector3(0f, 500f, -500f), AimAssist.PlayerTeam, human: true);
            var ally = Rig(new Vector3(0f, 500f, -900f), AimAssist.PlayerTeam);
            var wave = Enumerable.Range(0, 4).Select(i => Rig(new Vector3(100f * i, 500f, 0f), InstantActionRuntime.EnemyTeam)).ToList();
            var late = wave[3];

            AiGunner Gunner(FlightController rig) => rig.Pilot!.Gunner!;
            object? Tick(FlightController rig)
            {
                rig.Acquisition.Step(Gunner(rig), out _, out _, out _);
                return Gunner(rig).Target;
            }

            void Assign(string? primary)
            {
                foreach (var rig in wave)
                {
                    Gunner(rig).PrimaryTargetName = primary;
                    Gunner(rig).TakeTarget(null, default, 0.0);
                }
            }

            string Held() => string.Join(", ", wave.Select(r => TargetPool.TargetLabel(Gunner(r).Target)));

            // The assigned 'player': the first three take it, the fourth is refused and ranks.
            Assign(AiTargetRanking.PlayerRole);
            ctx.Check(wave.Take(2).All(r => ReferenceEquals(Tick(r), near)) && !late.Acquisition.IsFull(near) && ReferenceEquals(Tick(wave[2]), near),
                $"the third pilot takes the player two others hold: {Held()}");
            ctx.Check(late.Acquisition.IsFull(near) && ReferenceEquals(Tick(late), ally),
                $"the fourth is refused the player three others hold and ranks the wingman: {Held()}");
            ctx.Check(!wave[2].Acquisition.IsFull(near) && ReferenceEquals(Tick(wave[2]), near),
                $"the third holder does not count itself and keeps the player: {Held()}");

            // A second human in reach takes the role before the ranking does, though it stands farther out than the wingman.
            var far = Rig(new Vector3(0f, 500f, -1500f), AimAssist.PlayerTeam, human: true);
            ctx.Check(ReferenceEquals(Tick(late), far), $"with a second human in reach 'player' resolves to it mid-hold: {Held()}");
            far.DebugForceCrash(null);
            ctx.Check(ReferenceEquals(Tick(late), ally), $"with the second human down the fourth ranks again: {Held()}");

            // A pilot parked or rolling on its path takes no place until it flies.
            wave[0].Held = true;
            ctx.Check(ReferenceEquals(Tick(late), near), $"a third holder held on the ground leaves its place to the fourth: {Held()}");
            wave[0].Held = false;
            ctx.Check(ReferenceEquals(Tick(late), ally), $"and takes it back as it flies: {Held()}");

            // A place freed by a change of target, then one freed by a crash, each taken on the next tick.
            Gunner(wave[0]).PrimaryTargetName = null;
            Gunner(wave[0]).OrderTarget(ally);
            ctx.Check(ReferenceEquals(Tick(late), near) && wave.Count(r => ReferenceEquals(Gunner(r).Target, near)) == 3,
                $"a holder turned to another target frees its place mid-hold: {Held()}");
            Gunner(wave[0]).PrimaryTargetName = AiTargetRanking.PlayerRole;
            Gunner(wave[0]).TakeTarget(ally, default, 0.0);
            ctx.Check(ReferenceEquals(Tick(wave[0]), ally), $"the freed place is filled, so the pilot that left it stays off: {Held()}");
            wave[1].DebugForceCrash(null);
            ctx.Check(ReferenceEquals(Gunner(wave[1]).Target, near) && ReferenceEquals(Tick(wave[0]), near),
                $"a holder shot down frees its place with the player still on its gunner: {Held()}");

            // The same limit on a ranked pick, a third team's pilot making up the three from beyond the wave's own reach.
            wave.Remove(wave[1]);
            var third = Rig(new Vector3(0f, 500f, 2500f), InstantActionRuntime.EnemyTeam + 1);
            wave.Insert(0, third);
            Assign(null);
            Gunner(third).OrderTarget(near);
            Gunner(wave[1]).OrderTarget(near);
            ctx.Check(ReferenceEquals(Tick(late), near), $"the sweep takes the player two others hold, one of them of a third team: {Held()}");
            Gunner(late).TargetHoldUntil = 0.0;
            ctx.Check(ReferenceEquals(Tick(late), ally), $"and moves on to the next best as its hold runs out, its own share counted: {Held()}");
            ally.PlaceHeld(new Vector3(0f, 500f, -50000f), Vector3.Zero);
            Gunner(late).TakeTarget(near, default, -AiGunner.TargetHoldSeconds);
            ctx.Check(ReferenceEquals(Tick(late), near), $"with nothing else to rank it keeps the player: {Held()}");
            ally.PlaceHeld(new Vector3(0f, 500f, -900f), new Vector3(0f, 500f, -901f));
            Gunner(wave[2]).OrderTarget(near);
            ctx.Check(ReferenceEquals(Tick(late), ally), $"a third other holder makes it drop the player mid-hold: {Held()}");
            Gunner(late).OrderTarget(near);
            ctx.Check(ReferenceEquals(Tick(late), near), $"an order stands past the limit: {Held()}");

            // A by-name assignment, refused at three and taken back mid-hold.
            Assign(null);
            Gunner(late).PrimaryTargetName = ally.Name.ToString();
            foreach (var rig in wave.Take(3))
            {
                Gunner(rig).OrderTarget(ally);
            }

            ctx.Check(ReferenceEquals(Tick(late), near), $"a named target three others hold is refused and the player ranks: {Held()}");
            Gunner(wave[1]).OrderTarget(near);
            ctx.Check(ReferenceEquals(Tick(late), ally), $"and is taken back mid-hold once one of them leaves it: {Held()}");
            ally.Inert = true;
            Gunner(late).TakeTarget(null, default, 0.0);
            ctx.Check(ReferenceEquals(Tick(late), near), $"asleep, the named target leaves the ranking to choose: {Held()}");
            ally.Inert = false;
            ctx.Check(ReferenceEquals(Tick(late), ally), $"and is taken mid-hold as it wakes: {Held()}");
        }
        finally
        {
            pool?.Free();
            foreach (var rig in built)
            {
                rig.Free();
            }

            textures.Dispose();
        }
    }
}
