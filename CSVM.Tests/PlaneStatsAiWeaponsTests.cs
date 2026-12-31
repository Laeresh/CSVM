using System.Collections.Generic;
using System.IO;
using System.Linq;
using CSVM.Extraction;
using CSVM.Flight.Airframe;
using CSVM.Flight.Hangar;
using CSVM.Mech3.Files;
using CSVM.Session.Career;
using CSVM.Tooling;
using Xunit;

namespace CSVM.Tests;

/// <summary>
/// The AI armament half of the identity split: an AI load reads its own def's <c>weapons</c>
/// 5-tuples, a militia variant reads the variant's, and a player load reads none at all. The tuple's
/// field order is decoded in docs/org/aiPilot/aiWeapons.md; these cases pin it against the shipped
/// install rather than against numbers copied into the test.
/// </summary>
public class PlaneStatsAiWeaponsTests
{
    private static ZrdrSet ZrdrPath => TestZrdr.Root;

    // The Fury's three authored entries, in list order: two ordnance types then the gun. The gun's
    // 0.05 s over 1 to 900 m is only sensible one way round, which is what pins the field order.
    [ExtractedDataFact]
    public void AnAiLoadReadsItsOwnDefsWeaponTuples()
    {
        var s = PlaneStats.LoadForAi(ZrdrPath, "player_fury");

        Assert.Equal("fury", s.AiDefName);
        Assert.Equal(3, s.AiWeapons.Count);

        Assert.Equal("wep_04", s.AiWeapons[0].WeaponId);
        Assert.Equal(4, s.AiWeapons[0].Rounds);
        Assert.Equal(200f, s.AiWeapons[0].RefireSeconds, 3);
        Assert.Equal(30f, s.AiWeapons[0].MinRangeM, 3);
        Assert.Equal(800f, s.AiWeapons[0].MaxRangeM, 3);

        Assert.Equal("wep_07", s.AiWeapons[1].WeaponId);
        Assert.Equal(2, s.AiWeapons[1].Rounds);

        Assert.Equal("wep_130", s.AiWeapons[2].WeaponId);
        Assert.Equal(9000, s.AiWeapons[2].Rounds);
        Assert.Equal(0.05f, s.AiWeapons[2].RefireSeconds, 4);
        Assert.Equal(1f, s.AiWeapons[2].MinRangeM, 3);
        Assert.Equal(900f, s.AiWeapons[2].MaxRangeM, 3);
    }

    // A militia variant overrides the base def's whole block, which is the only way the Black Hat
    // Warhawk's eight torpedoes reach a session: the base warhawk carries rockets instead.
    [ExtractedDataFact]
    public void AMilitiaVariantFliesItsOwnFitRatherThanTheBaseDefs()
    {
        var militia = PlaneStats.LoadForAi(ZrdrPath, "player_warhawk", "bhatwarhawk");
        var stock = PlaneStats.LoadForAi(ZrdrPath, "player_warhawk");

        Assert.Equal("bhatwarhawk", militia.AiDefName);
        Assert.Equal("wep_14", militia.AiWeapons[0].WeaponId);
        Assert.Equal(8, militia.AiWeapons[0].Rounds);
        Assert.Equal(5f, militia.AiWeapons[0].RefireSeconds, 3);
        Assert.Equal(350f, militia.AiWeapons[0].MinRangeM, 3);
        Assert.NotEqual(stock.AiWeapons[0].WeaponId, militia.AiWeapons[0].WeaponId);
    }

    // The damage model follows the same name, so a militia variant is not an armament-only switch:
    // its armor/health pair is the one the plane flies with.
    [ExtractedDataFact]
    public void AMilitiaVariantAlsoCarriesItsOwnDamageModel()
    {
        var militia = PlaneStats.LoadForAi(ZrdrPath, "player_warhawk", "bhatwarhawk");

        Assert.NotNull(militia.VehicleHealth);
        Assert.NotNull(militia.VehicleArmor);
        Assert.Empty(militia.DestroyableParts);
    }

    // The guard against flying one airframe's def on another: nothing else stops a Fury's armament
    // and paint from being resolved onto a Warhawk.
    [ExtractedDataFact]
    public void ADefFromAnotherAirframeIsRefused()
    {
        Assert.Throws<System.ArgumentException>(
            () => PlaneStats.LoadForAi(ZrdrPath, "player_warhawk", "secfury"));
    }

    // The nine-slot pilot vector and the voice accent are def facts too: Black Hat's Warhawk flies
    // at 6 across most slots with a steady hand of 1, which is the pilot the militia authored.
    [ExtractedDataFact]
    public void AMilitiaVariantCarriesItsOwnPilotSkills()
    {
        var militia = PlaneStats.LoadForAi(ZrdrPath, "player_warhawk", "bhatwarhawk");

        Assert.Equal(6, militia.AiPilotSkills.DeadEye);
        Assert.Equal(6, militia.AiPilotSkills.QuickDraw);
        Assert.Equal(6, militia.AiPilotSkills.DareDevil);
        Assert.Equal(1, militia.AiPilotSkills.SteadyHand);
        Assert.NotNull(militia.AiAccentId);
    }

    // A plain airframe def authors no rating of its own, and the basic_airplane it derives from names
    // the P_Wingman record. The career values a scenario flight's open ratings at the same two numbers.
    [ExtractedDataFact]
    public void ADefThatAuthorsNoRatingFliesItsPilotRecord()
    {
        const int own = ScenarioMission.OwnRating;
        var record = new AiSkillVector
        {
            DareDevil = own,
            NaturalTouch = own,
            SixthSense = own,
            DeadEye = own,
            QuickDraw = ScenarioMission.OwnQuickDraw,
            SteadyHand = own,
            StunRecovery = own,
            Talker = own,
            Constitution = own,
        };
        Assert.Equal((4, 2), (record.DeadEye, record.QuickDraw));
        Assert.Equal(11, StockAirframes.Nodes.Count);
        Assert.All(StockAirframes.Nodes, node => Assert.Equal(record, PlaneStats.LoadForAi(ZrdrPath, node).AiPilotSkills));
    }

    // The parent def "probe" authors a flat 5. The variant's own key beats the record it names, and
    // that record beats everything the parent has.
    [Fact]
    public void ADefsOwnRatingOutranksItsPilotRecordAndBothOutrankTheParent()
    {
        static List<object?> L(params object?[] items) => new(items);
        var synthetic = SyntheticZrdr.Root();
        var vehicle = synthetic.LoadFile("vehicle.json");
        ((List<object?>)vehicle[0]!).AddRange(L(
            "probevariant", L("kind_of", L("probe"), "pilot", L("Nearest"), "dead_eye", L(7f))));
        var zrdr = new ZrdrSet("test", synthetic.Files.Where(f => f.Name != "vehicle.zrd").Concat(new[]
        {
            new ZrdrFile("vehicle.zrd", null, vehicle),
            new ZrdrFile("pilots.zrd", null, L(
                L(0f, "Other", 1f, 1f, 1f, 1f, 1f, 1f, 1f, 1f, 1f),
                L(1f, "Nearest", 3f, 3f, 3f, 3f, 2f, 3f, 3f, 3f, 4f))),
        }).ToList());

        var skills = PlaneStats.LoadForAi(zrdr, "probe_plane", "probevariant").AiPilotSkills;

        Assert.Equal(7, skills.DeadEye);
        Assert.Equal(3, skills.DareDevil);
        Assert.Equal(2, skills.QuickDraw);
        Assert.Equal(4, skills.Constitution);
        Assert.Equal(5, PlaneStats.LoadForAi(zrdr, "probe_plane").AiPilotSkills.DareDevil);
    }

    [ExtractedDataFact]
    public void APlayerLoadReadsNoPilotSkillsEither()
    {
        var s = PlaneStats.Load(ZrdrPath, "player_warhawk");

        Assert.Null(s.AiPilotSkills.DeadEye);
        Assert.Null(s.AiAccentId);
    }

    // player_airplane authors a weapons block of its own, the 39-id buyable catalogue. Reading it as
    // a fit would arm the player's plane with every weapon in the game.
    [ExtractedDataFact]
    public void APlayerLoadReadsNoWeaponsBlockAtAll()
    {
        var s = PlaneStats.Load(ZrdrPath, "player_fury");

        Assert.Null(s.AiDefName);
        Assert.Empty(s.AiWeapons);
    }

    // The same catalogue carries each gun's refire, which paces the player's guns in place of
    // FIRE_RATE (docs/org/weaponFire.md). An AI load takes its refire from its own fit instead.
    [ExtractedDataFact]
    public void APlayerLoadReadsItsGunsRefireFromTheCatalogue()
    {
        var s = PlaneStats.Load(ZrdrPath, "player_fury");

        Assert.Equal(0.1f, s.GunRefireSeconds["wep_30"], 4);
        Assert.Equal(0.11f, s.GunRefireSeconds["wep_40"], 4);
        Assert.Equal(0.125f, s.GunRefireSeconds["wep_50"], 4);
        Assert.Equal(0.143f, s.GunRefireSeconds["wep_60"], 4);
        Assert.Equal(0.166f, s.GunRefireSeconds["wep_70"], 4);
        Assert.Empty(PlaneStats.LoadForAi(ZrdrPath, "player_fury").GunRefireSeconds);
    }
}
