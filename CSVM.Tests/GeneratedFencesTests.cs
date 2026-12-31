using System;
using System.IO;
using System.Linq;
using CSVM.Mech3.Files;
using CSVM.Mech3.Generated;
using Godot;
using Xunit;

namespace CSVM.Tests;

/// <summary>The farm fences and cattle pens (<see cref="GeneratedFences"/>). Engine-free.</summary>
[Trait("Tier", "Quick")]
public class GeneratedFencesTests
{
    /// <summary>Every farmstead's fence opens at its lane on the front, the side its track runs. No fence or pen span
    /// crosses a model's footprint, a track or a tree. Some living farms keep a pen with its tank, rack and cattle.</summary>
    [Fact]
    public void FarmFencesOpenAtTheLaneAndKeepClear() => FencesHold(1);

    /// <summary><see cref="FarmFencesOpenAtTheLaneAndKeepClear"/> on seeds 1 to 3. Release tier: laying the fences costs
    /// about 3 s a world. Seed 1 alone has penned and unpenned living farms and derelict yards.</summary>
    [Fact]
    [Trait("Tier", "Release")]
    public void FarmFencesOpenAtTheLaneAndKeepClearOverManySeeds() => FencesHold(1, 2, 3);

    private static void FencesHold(params int[] seeds)
    {
        var plains = SeamTiles.Parse(File.ReadAllText(Path.Combine(TestData.RepoRoot, "CSVM", "data", "generated_tiles", "plains.json")), BiomeProfile.Named("plains"));
        Assert.Null(GeneratedFences.Create(new GameZ()));
        int pens = 0, fenced = 0;
        foreach (int seed in seeds)
        {
            var g = GeneratedWorld.Solve(plains, seed)!;
            var trees = GeneratedTrees.Place(g);
            var steads = GeneratedFences.Lay(g, trees);
            // Trees by 2 m cell: a scan of every tree per fence point was most of the test.
            var cells = trees.ToLookup(t => Cell(t.At.X, t.At.Z));
            bool TreeNear(Vector2 p)
            {
                var (cx, cz) = Cell(p.X, p.Y);
                for (int dz = -1; dz <= 1; dz++)
                {
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        if (cells[(cx + dx, cz + dz)].Any(t => new Vector2(t.At.X, t.At.Z).DistanceTo(p) < 1f))
                            return true;
                    }
                }
                return false;
            }
            Assert.Equal(g.Settlements.Count(s => s.Kind is GeneratedSettlements.Farm or GeneratedSettlements.Derelict or GeneratedSettlements.Base), steads.Count);
            var boxes = g.Objects.Where(o => o.Kind == SeamTiles.TileObject.ModelKind && GeneratedSettlements.Lays(o.Name)).Select(GeneratedFences.Footprint).ToList();
            foreach (var s in steads)
            {
                // The gate: the front line carries no rail within 6 m of the lane, and the lane meets the front.
                var front = s.Farm.Front;
                Assert.DoesNotContain(s.Spans, sp => MathF.Abs((sp.A - s.Gate).Dot(front)) < 6f && Across(sp, s.Gate, front) < 6f);
                Assert.True(s.Farm.Area.Grow(0.1f).HasPoint(s.Gate), $"seed {seed}: the gate at {s.Gate} is off the yard {s.Farm.Area}");
                foreach (var (a, b) in s.Spans.Concat(s.PenSpans))
                {
                    for (int k = 0; k <= 6; k++)
                    {
                        var p = a.Lerp(b, k / 6f);
                        Assert.False(GeneratedSettlements.TrackNear(g, p, 3.8f), $"seed {seed}: a fence on a track at {p}");
                        Assert.DoesNotContain(boxes, box => box.HasPoint(p));
                        Assert.False(TreeNear(p), $"seed {seed}: a fence on a tree at {p}");
                    }
                }
                if (!s.Derelict)
                {
                    fenced++;
                    float length = s.Spans.Sum(sp => sp.A.DistanceTo(sp.B)), round = 2f * (s.Farm.Area.Size.X + s.Farm.Area.Size.Y);
                    Assert.True(length > 0.75f * round, $"seed {seed}: the fence at {s.Farm.Centre} runs {length:0} m of {round:0}");
                }
                if (s.PenSpans.Count > 0)
                {
                    pens++;
                    Assert.Contains(s.Props, p => p.Kind == GeneratedFences.PropKind.Tank);
                    Assert.Contains(s.Props, p => p.Kind == GeneratedFences.PropKind.Rack);
                    Assert.InRange(s.Props.Count(p => p.Kind == GeneratedFences.PropKind.Cattle), 1, 5);
                }
            }
        }
        Assert.True(pens > 0 && pens < fenced, $"{pens} pens at {fenced} living farms");
    }

    private static (int, int) Cell(float x, float z) => ((int)MathF.Floor(x / 2f), (int)MathF.Floor(z / 2f));

    // How far along the front line a span's middle lies from the gate.
    private static float Across((Vector2 A, Vector2 B) sp, Vector2 gate, Vector2 front) =>
        MathF.Abs((((sp.A + sp.B) / 2f) - gate).Dot(new Vector2(front.Y, -front.X)));
}
