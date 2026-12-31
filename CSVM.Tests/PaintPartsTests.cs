using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CSVM.Extraction;
using CSVM.Mech3.Files;
using CSVM.Mech3.Paint;
using CSVM.Spec;
using Xunit;

namespace CSVM.Tests;

/// <summary>The parts of the stock planes (<see cref="PaintParts"/>). Nothing saves a part, so a better division only moves
/// what an image or a text covers.</summary>
public class PaintPartsTests
{
    // Surfaces that are one part, a line for each part, and the lines of a plane are parts of their own.
    private static readonly Dictionary<string, string[]> Stock = new()
    {
        ["player_autogyro"] = new[]
        {
            "agyro_noglare/left-nose agyro_noglare/right-nose", "agyro_fusalage2/left-wing agyro_winglogo/left-wing-top agyro_winglogo/left-wing-bottom",
            "agyro_fusalage2/right-wing agyro_winglogo/right-wing-top agyro_winglogo/right-wing-bottom",
        },
        ["player_avenger"] = new[]
        {
            "hel_fusalage1/left-body hel_fusalage1/right-body", "hel_wing/left-wing-top hel_wing/left-wing-bottom", "hel_wing/right-wing-top hel_wing/right-wing-bottom",
            "hel_engine/left-pod-inner hel_engine/left-pod-outer", "hel_engine/right-pod-inner hel_engine/right-pod-outer", "hel_wing/left-tail-top hel_wing/left-tail-bottom",
            "hel_wing/right-tail-top hel_wing/right-tail-bottom", "hel_wing/left-fin-inner hel_wing/left-fin-outer", "hel_wing/right-fin-inner hel_wing/right-fin-outer",
        },
        ["player_balmoral"] = new[]
        {
            "bal_fuslage/left-body bal_fuslage/right-body bal_fuslage/nose", "bal_wing/left-wing-top bal_wing/left-wing-bottom bal_flap/left-aileron-top",
            "bal_wing/right-wing-top bal_wing/right-wing-bottom bal_flap/right-aileron-top", "bal_fuslage/left-pod-inner bal_fuslage/left-pod-outer",
            "bal_fuslage/right-pod-inner bal_fuslage/right-pod-outer", "bal_flap/left-elevator-top bal_flap/left-elevator-bottom",
            "bal_flap/right-elevator-top bal_flap/right-elevator-bottom", "bal_taillogo/left-fin bal_taillogo/right-fin bal_flap/left-rudder_1",
        },
        ["player_bhawk"] = new[]
        {
            "blo_fusalagebottom/body blo_fusalagebottom/nose blo_fusalagetop/body-outer blo_fusalagetop/body-top", "blo_wing/left-wing-top blo_wing/left-wing-bottom",
            "blo_wing/right-wing-top blo_wing/right-wing-bottom", "blo_fin/left-fin blo_fin/right-fin",
        },
        ["player_brigand"] = new[]
        {
            "bri_fuselage/left-body bri_fuselage/right-body bri_engine/left-nose-top", "bri_wingtop/left-wing-top bri_wingbottom/left-wing bri_flap/left-aileron-top",
            "bri_wingtop/right-wing-top bri_wingbottom/right-wing bri_flap/right-aileron-top", "bri_wingtop/left-fin-inner bri_wingtop/left-fin-outer",
            "bri_wingtop/right-fin-inner bri_wingtop/right-fin-outer", "bri_flap/left-elevator-top bri_flap/left-elevator-bottom",
        },
        ["player_pfighter"] = new[]
        {
            "dev_fusalage/left-body dev_fusalage/right-body dev_fusalage/left-nose dev_engine/left-tail", "dev_wing/left-wing-top dev_wing/left-wing-bottom-2",
            "dev_wing/right-wing-top dev_wing/right-wing-bottom-2", "dev_wing/left-wing-top-2 dev_wing/left-wing-bottom dev_winglogo/left-wing",
            "dev_wing/right-wing-top-2 dev_wing/right-wing-bottom dev_winglogo/right-wing", "dev_wing/left-elevator-top dev_wing/left-elevator-bottom",
            "dev_wing/right-elevator-top dev_wing/right-elevator-bottom", "dev_wing/left-fin-inner dev_wing/left-fin-outer", "dev_wing/right-fin-inner dev_wing/right-fin-outer",
        },
        ["player_fbrand"] = new[]
        {
            "fir_fusalage/body fir_fusalage/right-nose fir_fusalagebot/body", "fir_wing/left-wing-top fir_wing/left-wing-bottom", "fir_wing/right-wing-top fir_wing/right-wing-bottom",
            "fir_tail/left-rudder-inner fir_tail/left-rudder-outer", "fir_tail/right-rudder-inner fir_tail/right-rudder-outer",
        },
        ["player_fury"] = new[]
        {
            "fur_fusalage1/left-body fur_fusalage1/right-body", "fur_wing/left-wing-top fur_wing/left-wing-bottom fur_wing/left-aileron",
            "fur_wing/right-wing-top fur_wing/right-wing-bottom fur_wing/right-aileron-top", "fur_wing/left-tail-top fur_wing/right-tail-top fur_wing/left-tail-bottom",
            "fur_taillogo/left-fin", "fur_taillogo/right-fin",
        },
        ["player_kestrel"] = new[]
        {
            "kes_fuselage/left-body-inner kes_fuselage/left-body-outer", "kes_fuselage/right-body-inner kes_fuselage/right-body-outer",
            "kes_wingtop/left-wing kes_wingbottom/left-wing-bottom kes_flap/left-aileron-bottom", "kes_wingtop/right-wing kes_wingbottom/right-wing-bottom kes_flap/right-aileron-top",
            "kes_wingtop/left-tail-top kes_wingtop/right-tail-top kes_wingtop/left-tail-bottom",
        },
        ["player_peacemaker"] = new[]
        {
            "pea_fuslage/left-body-inner pea_fuslage/left-body-outer", "pea_fuslage/right-body-inner pea_fuslage/right-body-outer", "pea_cowlingback/nose pea_cowling/nose-bottom-2",
            "pea_wing/left-wing-top pea_wing/left-wing-bottom pea_flap/left-aileron-top", "pea_wing/right-wing-top pea_wing/right-wing-bottom pea_flap/right-aileron-top",
            "pea_wing/left-fin-outer pea_taillogo/left-fin", "pea_wing/right-fin-outer pea_taillogo/right-fin", "pea_wing/left-elevator-top pea_wing/right-tail-top",
        },
        ["player_warhawk"] = new[]
        {
            "war_fusalage1/left-body war_fusalage1/right-body", "war_wing/left-wing-top war_wing/left-wing-bottom", "war_wing/right-wing-top war_wing/right-wing-bottom",
            "war_fusalage1/left-pod-inner war_fusalage1/left-pod-outer", "war_fusalage1/right-pod-inner war_fusalage1/right-pod-outer",
            "war_wing/left-tail-top war_wing/left-tail-bottom", "war_wing/right-tail-top war_wing/right-tail-bottom", "war_taillogo/left-rudder", "war_taillogo/right-rudder",
        },
    };

    [GameFilesFact]
    public void EveryFaceOfEveryStockPlaneHasThePartAPlayerWouldName()
    {
        var planes = GameZZbd.Load(GameFilesData.Source, GameData.PlanesPath)!;
        planes.ApplyPolygonPatches("planes", File.ReadAllText(Path.Combine(TestData.RepoRoot, "CSVM", "data", "polygon_patches.json")), new List<string>());
        Assert.Equal(AirframeRegistry.Stock.Select(p => p.Node).Order(StringComparer.Ordinal), Stock.Keys.Order(StringComparer.Ordinal));
        foreach (var (node, lines) in Stock)
        {
            var surfaces = PlaneSurfaces.For(planes, planes.FindByName(node)!);
            var divided = surfaces.Textures.Where(t => surfaces.Of(t) != null).ToDictionary(t => t, t => surfaces.Of(t)!);
            var parts = PaintParts.Of(divided.Select(d => (d.Key, d.Value)), out var faces);

            Assert.All(divided, d => Assert.Equal(d.Value.Faces.Count(), parts[d.Key].Length));
            Assert.All(parts.Values.SelectMany(p => p), p => Assert.InRange(p, 0, faces.Count - 1));
            bool On(string side, int part) => faces.Any(f => f.Part == part && f.Face.Path.Contains(side, StringComparison.OrdinalIgnoreCase));
            Assert.DoesNotContain(faces.Select(f => f.Part).Distinct(), p => On("leftwing", p) && On("rightwing", p));

            // The part of most of a surface.
            int PartOf(string name)
            {
                string[] at = name.Split('/');
                return divided[at[0]].Faces.Zip(parts[at[0]]).Where(f => f.First.Surface == at[1])
                    .GroupBy(f => f.Second).MaxBy(g => g.Sum(f => f.First.Face.Normal.Length()))!.Key;
            }

            var found = lines.Select(l => l.Split(' ').Select(PartOf).Distinct().ToArray()).ToArray();
            for (int i = 0; i < lines.Length; i++)
                Assert.True(found[i].Length == 1, $"{node}: {lines[i]} is {string.Join(' ', found[i])}");
            Assert.True(found.Select(f => f[0]).Distinct().Count() == lines.Length, $"{node}: {string.Join(' ', found.Select(f => f[0]))}");
        }
    }
}
