using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Mech3.City;
using CSVM.Mech3.Files;
using CSVM.Session.Career;
using Godot;
using Xunit;

namespace CSVM.Tests;

/// <summary>
/// Where a chapter world's career dump and its loose crate stand (D31, <see cref="ClearGround"/>). Both keep off painted
/// rails, roads, water and the city's streets. The dump moves within its reach, the crate round its dump or not at all.
/// </summary>
public sealed class ClearGroundTests
{
    private static readonly CareerTunes Tunes = CareerTunes.Default;

    [Theory]
    [InlineData("gantry_tracks2.tif", true)]
    [InlineData("rr_tracks.tif", true)]
    [InlineData("croad03.tif", true)]
    [InlineData("tarmac_road01.tif", true)]
    [InlineData("bridgeroad.tif", true)]
    [InlineData("wtr00000.tif", true)]
    [InlineData("water1.tif", true)]
    [InlineData("river2.tif", true)]
    [InlineData("terpat03.tif", false)]
    [InlineData("crop04.tif", false)]
    [InlineData("cblock1.tif", false)]
    [InlineData("tarmac01.tif", false)]
    [InlineData("shore2.tif", false)]
    [InlineData("terpat02_trans1.tif", false)]
    [InlineData("zep_broadmark1.tif", false)]
    public void ARailARoadOrWater_IsBareGround_ByItsTexture(string texture, bool bare) =>
        Assert.Equal(bare, ClearGround.Bare(texture));

    [Fact]
    public void APenIsClear_OnlyWithNoBareLayerOnTop_AndOffTheStreets()
    {
        // Grass over a wide square with a rail strip laid on it at x 40..44. A river runs 3 m under the grass at z < -100.
        // A street runs along x at z = 200, 16 m each side.
        var street = new CityTraffic.Run(new Vector2(-500f, 200f), Vector2.Right, Vector2.Down, 1000f, 16f, new[] { 0f, 0f });
        var clear = ClearGround.Of(Square(-500f, -500f, 500f, 500f, 0f, false).Concat(Square(40f, -500f, 44f, 500f, 0.02f, true))
            .Concat(Square(-500f, -500f, 500f, -100f, -3f, true)), new[] { street });

        Assert.True(clear.Clear(0f, 0f, SupplyDump.PenReach));
        Assert.False(clear.Clear(30f, 0f, SupplyDump.PenReach));
        Assert.True(clear.Clear(70f, 0f, SupplyDump.PenReach));
        Assert.True(clear.Clear(0f, -150f, SupplyDump.PenReach));
        Assert.False(clear.Clear(0f, 190f, SupplyDump.PenReach));
        Assert.True(clear.Clear(0f, 140f, SupplyDump.PenReach));
    }

    [Fact]
    public void AChapterDump_MovesToTheNearestClearGround_OrStaysWhereNoneIsNear()
    {
        var dump = new PlacedTarget(MissionGenerator.TargetPrefabs[0], new Vector3(42f, 0f, 0f), 0f, 1);
        var flak = new PlacedTarget(MissionGenerator.FlakPrefab, new Vector3(42f, 0f, 300f), 0f, 1);
        var railed = ClearGround.Of(Square(-500f, -500f, 500f, 500f, 0f, false).Concat(Square(40f, -500f, 44f, 500f, 0.02f, true)), Array.Empty<CityTraffic.Run>());
        bool Pen(ClearGround g, float x, float z) => g.Clear(x, z, SupplyDump.PenReach);

        var moved = SupplyDump.Settle(new[] { dump, flak }, (x, z) => Pen(railed, x, z), new Flat(), Tunes, ClearGround.DumpReach, spaced: true);
        float off = new Vector2(moved[0].Position.X - dump.Position.X, moved[0].Position.Z - dump.Position.Z).Length();
        Assert.True(Pen(railed, moved[0].Position.X, moved[0].Position.Z) && off is > 0f and <= ClearGround.DumpReach, $"moved {off:0} m");
        Assert.Equal(flak, moved[1]);

        // Rails every 30 m leave no clear pen within reach: the dump keeps its drawn spot.
        var yard = ClearGround.Of(Square(-500f, -500f, 500f, 500f, 0f, false)
            .Concat(Enumerable.Range(-16, 33).SelectMany(k => Square((k * 30f) - 2f, -500f, (k * 30f) + 2f, 500f, 0.02f, true))), Array.Empty<CityTraffic.Run>());
        Assert.Equal(dump, SupplyDump.Settle(new[] { dump }, (x, z) => Pen(yard, x, z), new Flat(), Tunes, ClearGround.DumpReach, spaced: true)[0]);
    }

    [Fact]
    public void ASitesFlak_FollowsItsNearestDumpsMove_AndAnotherSitesStays()
    {
        var dump = new PlacedTarget(MissionGenerator.TargetPrefabs[0], new Vector3(0f, 0f, 0f), 0f, 1);
        var other = new PlacedTarget(MissionGenerator.TargetPrefabs[0], new Vector3(1000f, 0f, 0f), 0f, 1, Site: 1);
        var gun = new PlacedTarget(MissionGenerator.FlakPrefab, new Vector3(0f, 0f, 200f), 0f, 1);
        var far = new PlacedTarget(MissionGenerator.FlakPrefab, new Vector3(1000f, 0f, 200f), 0f, 1, Site: 1);
        var drawn = new[] { dump, other, gun, far };
        var settled = new[] { dump with { Position = new Vector3(300f, 0f, 0f) }, other, gun, far };

        var followed = SupplyDump.Follow(drawn, settled, new Flat(), Tunes);
        Assert.Equal(new Vector3(300f, 0f, 200f), followed[2].Position);
        Assert.Equal(far, followed[3]);
        Assert.Equal(settled[0], followed[0]);
        Assert.Equal(drawn.ToList(), SupplyDump.Follow(drawn, drawn, new Flat(), Tunes));
    }

    [Fact]
    public void TheCrate_TakesTheDumpsHeading_ThenOtherBearings_ThenFurtherOut_ElseNone()
    {
        var dump = new PlacedTarget(MissionGenerator.TargetPrefabs[0], Vector3.Zero, 0f, 1);
        var placed = new[] { dump };
        var along = new Vector2(0f, 1f);

        Assert.Equal(new Vector2(0f, Tunes.Sortie.CrateOffset), ClearGround.CrateSpot(Vector2.Zero, along, (_, _) => true, new Flat(), placed, Tunes)!.Value, new Near());

        // The heading's side is bare: another bearing at the same offset.
        var turned = ClearGround.CrateSpot(Vector2.Zero, along, (_, z) => z < 10f, new Flat(), placed, Tunes)!.Value;
        Assert.Equal(Tunes.Sortie.CrateOffset, turned.Length(), 2);
        Assert.True(turned.Y < 10f);

        // Bare out to 40 m: a further ring.
        var further = ClearGround.CrateSpot(Vector2.Zero, along, (x, z) => new Vector2(x, z).Length() > 40f, new Flat(), placed, Tunes)!.Value;
        Assert.InRange(further.Length(), 40f, 2f * Tunes.Sortie.CrateOffset);

        // Water or bare ground everywhere within twice the offset: no crate.
        Assert.Null(ClearGround.CrateSpot(Vector2.Zero, along, (_, _) => false, new Flat(), placed, Tunes));
        Assert.Null(ClearGround.CrateSpot(Vector2.Zero, along, (_, _) => true, new Flat(water: true), placed, Tunes));

        // Another target standing on the heading's spot turns the crate away from it.
        var beside = ClearGround.CrateSpot(Vector2.Zero, along, (_, _) => true, new Flat(), new[] { dump, dump with { Position = new Vector3(0f, 0f, 40f) } }, Tunes)!.Value;
        Assert.True(beside.DistanceTo(new Vector2(0f, 40f)) >= GroundPlacer.Footprint(dump.Prefab, Tunes) + ClearGround.CrateReach);
    }

    // career-worlds-c1-c1b's C1 dump was drawn on gantry_tracks2 laid over terpat03. career-crate-hook's C3 dump was drawn on
    // shore2 under the wtr00000 sheet. The probe reads both as plain ground.
    [ExtractedDataTheory]
    [InlineData("C1", -5242f, -6157f, -5222f, -6157f)]
    [InlineData("C3", -11558f, -10524f, -11510f, -10534f)]
    public void TheDrawnDumps_OnARailAndInTheShallows_AreNotClear(string chapter, float x, float z, float nearX, float nearZ)
    {
        var clear = ClearGround.Of(GameZ.Load(CSVM.Extraction.SessionPaths.ChapterGamez(TestData.ExtractedRoot!, chapter)), Array.Empty<CityTraffic.Run>());
        Assert.False(clear.Clear(x, z, SupplyDump.PenReach));
        Assert.True(clear.Clear(nearX, nearZ, 0f));
    }

    // Two triangles over a square at height y.
    private static IEnumerable<(Vector3, Vector3, Vector3, bool)> Square(float x0, float z0, float x1, float z1, float y, bool bare)
    {
        yield return (new Vector3(x0, y, z0), new Vector3(x1, y, z0), new Vector3(x1, y, z1), bare);
        yield return (new Vector3(x0, y, z0), new Vector3(x1, y, z1), new Vector3(x0, y, z1), bare);
    }

    private sealed class Flat : IGroundProbe
    {
        private readonly bool _water;

        public Flat(bool water = false) => _water = water;

        public GroundSample? Sample(float x, float z) => new GroundSample(0f, _water);

        public bool Occupied(float x, float z, float radius) => false;
    }

    private sealed class Near : IEqualityComparer<Vector2>
    {
        public bool Equals(Vector2 a, Vector2 b) => a.DistanceTo(b) < 0.01f;

        public int GetHashCode(Vector2 v) => 0;
    }
}
