using System;
using System.IO;
using System.Linq;
using CSVM.Flight.Hangar;
using CSVM.Flight.Weapons;
using CSVM.Session.Career;
using CSVM.Spec;
using Godot;
using Xunit;

namespace CSVM.Tests;

/// <summary>A career sortie's launch and its briefing, engine-free. <c>--career-seed=</c> flies the
/// first offer of a board seeded with its value, on Hawaii's Instant Action folder. One seed is
/// always one contract. A menu sortie keeps its contract's generator inputs through the spec. The
/// briefing reads a spec's job, bearing, waves, targets and objectives.</summary>
public class CareerSortieTests
{
    [Fact]
    public void CareerSeed_FliesTheBoardsFirstOfferOnHawaii()
    {
        var spec = SessionSpec.Parse(new[] { "--career-seed=7" });
        Assert.Equal(7UL, spec.World.CareerSeed);
        Assert.True(spec.World.Career);
        Assert.Equal(SessionMode.Fly, spec.Kind.Mode);

        var resolved = CareerSorties.SeatFreshGang(CareerSorties.ResolveSpec(spec), () => null);
        Assert.Equal((CareerSorties.ChapterOf(ContractBoard.FirstOffer(7)), CareerDirector.HostMission), (resolved.World.Chapter, resolved.World.Mission));
        var (contract, wingmen) = CareerSorties.ContractFor(resolved.World)!.Value;
        Assert.Equal(ContractBoard.FirstOffer(7), contract);
        Assert.Equal(CareerSorties.SeedWingmen, wingmen);
        Assert.Same(resolved, CareerSorties.SeatFreshGang(resolved, () => throw new InvalidOperationException("seated twice")));
    }

    [Fact]
    public void CareerSeed_SeatsAFreshGang_TheCaptainInTheFirstPlane()
    {
        var spec = CareerSorties.SeatFreshGang(SessionSpec.Parse(new[] { "--career-seed=7", "--plane=player_bhawk" }), () => null);
        var seats = spec.World.CareerSortie!.Value.Seats!;

        Assert.Equal(CareerTunes.Default.Sortie.StartingAirframes, seats.Select(s => s.Build.Airframe).ToArray());
        Assert.Equal(new[] { 0, 1 }, seats.Select(s => s.Plane).ToArray());
        Assert.Equal(StockAirframes.Node(seats[0].Build.Airframe), spec.Aircraft.PlaneName);
        Assert.Same(seats[0].Build, spec.Aircraft.MenuCustomPlanes[0]);
        var plane = new PlaneInstance(seats[0].Build);
        Assert.Equal(
            Enum.GetValues<ArmourZone>().Select(z => (int)Math.Round(plane.ZoneCapacity(z) * CareerTunes.Default.StartingWear)).ToArray(),
            seats[0].ZoneDamage.ToArray());
        // career-loop decision 36: slug in every gun, and no rockets, since a new hold has none.
        Assert.All(seats, s => Assert.Null(s.Fit!.GunAmmoFor(1)));
        Assert.All(seats, s => Assert.Equal(LoadoutChoice.None, s.Fit!.PylonFor(1)));

        // The captain flies seat 0 with no skills; the starting pilot flies the wingman's with theirs.
        Assert.Equal(new[] { 0, 1 }, seats.Select(s => s.Pilot!.Id).ToArray());
        Assert.All(seats[0].Pilot!.Skills, s => Assert.Equal(0, s));
        Assert.All(seats[1].Pilot!.Skills, s => Assert.InRange(s, CareerTunes.Default.Crew.StartingSkill.Min, CareerTunes.Default.Crew.StartingSkill.Max));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(9)]
    public void CareerWingmanSkill_SetsTheSeedWingmansNineStats_AndLeavesTheCaptain(int rating)
    {
        var flag = "--career-wingman-skill=" + rating.ToString(System.Globalization.CultureInfo.InvariantCulture);
        var seats = CareerSorties.SeatFreshGang(SessionSpec.Parse(new[] { "--career-seed=7", flag }), () => null).World.CareerSortie!.Value.Seats!;

        Assert.Equal(Enumerable.Repeat(rating, 6), seats[1].Pilot!.Skills);
        Assert.Equal(new HiddenStats(rating, rating, rating), seats[1].Pilot!.Hidden);
        Assert.All(seats[0].Pilot!.Skills, s => Assert.Equal(0, s));
        Assert.Equal(1, seats[1].Pilot!.Id);
    }

    [Theory]
    [InlineData("--career-wingman-skill=10")]
    [InlineData("--career-wingman-skill=x")]
    public void CareerWingmanSkill_OutsideTheRatings_IsIgnored(string flag)
    {
        var spec = SessionSpec.Parse(new[] { "--career-seed=7", flag });

        Assert.Null(spec.World.CareerWingmanSkill);
        Assert.Contains(spec.Warnings, n => n.Message.Contains("--career-wingman-skill", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(9)]
    public void PilotSkills_SetTheOriginalStatsByTheTable(int rating)
    {
        var tunes = CareerTunes.Default;
        // Each stat at its own value, so a stat read off the wrong one shows.
        var skills = Enumerable.Range(0, 6).Select(i => Math.Abs(rating - i)).ToArray();
        var v = CareerSorties.SkillsOf(new CareerPilotSpec(1, skills, (int)PilotTraits.None, Hidden: new HiddenStats(rating, 9 - rating, 6)), tunes);

        Assert.Equal(skills.Select(s => (int?)s), new[] { v.Constitution, v.QuickDraw, v.DeadEye, v.SteadyHand, v.NaturalTouch, v.SixthSense });
        Assert.Equal(new int?[] { rating, 9 - rating, 6 }, new[] { v.DareDevil, v.StunRecovery, v.Talker });

        // Four grouped ratings, as a rolled ace keeps, fly the table they always fed.
        var four = CareerSorties.SkillsOf(new CareerPilotSpec(1, CrewMember.FromFour(new[] { rating, 9 - rating, rating, 4 }), (int)PilotTraits.None), tunes);
        Assert.Equal(new int?[] { rating, rating }, new[] { four.DeadEye, four.QuickDraw });
        Assert.Equal(new int?[] { 9 - rating, 9 - rating, 9 - rating }, new[] { four.NaturalTouch, four.SteadyHand, four.DareDevil });
        Assert.Equal(new int?[] { rating, rating, rating }, new[] { four.SixthSense, four.StunRecovery, four.Constitution });
        Assert.Equal(tunes.Crew.PilotTalker, four.Talker);
    }

    [Fact]
    public void Gunslinger_AimsBetterAndOpensFireWider_CappedAtNine()
    {
        var tunes = CareerTunes.Default;
        int[] skills = { 5, 5, 5, 5, 5, 5 };
        var plain = CareerSorties.SkillsOf(new CareerPilotSpec(1, skills, (int)PilotTraits.None), tunes);
        var gunslinger = CareerSorties.SkillsOf(new CareerPilotSpec(1, skills, (int)(PilotTraits.Gunslinger | PilotTraits.Careful)), tunes);

        Assert.Equal(5 + tunes.GunslingerDeadEyeBonus, gunslinger.DeadEye);
        Assert.Equal(5 + tunes.GunslingerQuickDrawBonus, gunslinger.QuickDraw);
        Assert.Equal((plain.NaturalTouch, plain.SixthSense, plain.Constitution), (gunslinger.NaturalTouch, gunslinger.SixthSense, gunslinger.Constitution));

        var ace = CareerSorties.SkillsOf(new CareerPilotSpec(1, new[] { 5, 9, 9, 5, 5, 5 }, (int)PilotTraits.Gunslinger), tunes);
        Assert.Equal((9, 9), (ace.DeadEye!.Value, ace.QuickDraw!.Value));
    }

    [Fact]
    public void FewerSeatsThanWingmen_FlyFewerWingmen()
    {
        var contract = new Contract(4, JobType.Strike, EmployerKind.Militia, 3, 5000, 2, 6, 99);
        var seat = CareerSorties.SeatOf(new PlaneInstance(new CustomPlaneDef { Airframe = 10 }), 0, null);
        SessionSpec Flying(params CareerSeatSpec[] seats) => SessionSpec.FromCareer(SessionSpec.Parse(Array.Empty<string>()),
            "C3", CareerSorties.SortieOf(contract, 3) with { Seats = seats }, new[] { "player_bhawk" });

        Assert.Equal(0, CareerSorties.ContractFor(Flying().World)!.Value.Wingmen);
        Assert.Equal(1, CareerSorties.ContractFor(Flying(seat, seat).World)!.Value.Wingmen);
        Assert.Equal(3, CareerSorties.ContractFor(Flying(seat, seat, seat, seat, seat).World)!.Value.Wingmen);
    }

    [Fact]
    public void ASeat_CarriesItsPlanesDamage()
    {
        var plane = new PlaneInstance(new CustomPlaneDef { Airframe = 4, ArmourNose = 2, ArmourTail = 2, ArmourLeftWing = 2, ArmourRightWing = 2 })
        {
            DamagedParts = PlaneParts.Gun2 | PlaneParts.Engine,
        };
        plane.SetZoneDamage(ArmourZone.LeftWing, 7);
        var fit = new LoadoutChoice();

        var seat = CareerSorties.SeatOf(plane, 3, fit);

        Assert.Equal((3, plane.Build, (int)(PlaneParts.Gun2 | PlaneParts.Engine), fit), (seat.Plane, seat.Build, seat.DamagedParts, seat.Fit));
        Assert.Equal(new[] { 0, 0, 7, 0 }, seat.ZoneDamage.ToArray());
    }

    // F57: the stock Devastator a career starts with flies all three gun groups, none damaged, each on slug.
    [Fact]
    public void AFreshStockPlane_FliesEveryGunGroupLoaded()
    {
        var stock = StockLoadouts.Load(Path.Combine(TestData.RepoRoot, "CSVM", "data", "stock_loadouts.json"));
        var seat = CareerSorties.FreshGangSeats(stock)[0];
        var flown = seat.Fit!.ApplyTo(CustomPlaneBuild.LoadoutFor(seat.Build, stock.ForModel(StockAirframes.Node(seat.Build.Airframe))!));

        Assert.Equal(0, seat.DamagedParts);
        Assert.Equal(new[] { 1, 2, 3 }, flown.Guns.Where(g => !g.Turret).Select(g => g.Slot).ToArray());
        Assert.All(flown.Guns, g => Assert.Equal("slug", g.Ammo, ignoreCase: true));
        Assert.All(flown.Guns, g => Assert.Null(g.Rounds));
    }

    // F57: a wreck's every fix mended, as the shop's queue does, leaves no part for the sortie to carry.
    [Fact]
    public void ARepairedPlane_CarriesNoDamagedGun()
    {
        var stock = StockLoadouts.Load(Path.Combine(TestData.RepoRoot, "CSVM", "data", "stock_loadouts.json"));
        var airframe = CareerTunes.Default.Sortie.StartingAirframes[0];
        var plane = new PlaneInstance(CareerState.Starter(airframe, 0, stock.ForModel(StockAirframes.Node(airframe))));
        plane.Wreck();
        Assert.Contains(plane.Fixes(CareerTunes.Default), f => f.Part == PlaneParts.Gun3);

        foreach (var fix in plane.Fixes(CareerTunes.Default))
        {
            plane.Mend(fix);
        }

        var seat = CareerSorties.SeatOf(plane, 0, null);
        Assert.False(plane.NeedsRepair);
        Assert.Equal(0, seat.DamagedParts);
        Assert.All(seat.ZoneDamage, d => Assert.Equal(0, d));
    }

    // F57: a muzzle 0.9 m or less off the centreline is the nose's. The Devastator's Upper Inner Wing Guns sit
    // 0.998 m out, a wing pair, so a nose breach leaves them firing. The Kestrel's group 3 and the Peacemaker's
    // centre guns stay in the nose.
    [Theory]
    [InlineData(-0.9981f, "leftwing")]
    [InlineData(0.9982f, "rightwing")]
    [InlineData(-0.8459f, "nose")]
    [InlineData(0.8513f, "nose")]
    [InlineData(-0.6357f, "nose")]
    [InlineData(1.1650f, "rightwing")]
    public void AGunMuzzle_SitsInTheZoneOfItsOffset(float x, string zone) => Assert.Equal(zone, GangFlight.ZoneOfMuzzle(x));

    // F58: a part's chance is the zone's structure lost, none at full and certain at none left.
    [Theory]
    [InlineData(100f, 100f, 0f)]
    [InlineData(0f, 100f, 1f)]
    [InlineData(25f, 100f, 0.75f)]
    [InlineData(-5f, 100f, 1f)]
    public void APartsBreakChance_IsTheShareOfStructureLost(float hp, float maxHp, float chance) =>
        Assert.Equal(chance, GangFlight.BreakChance(hp, maxHp), 5);

    [Fact]
    public void APartRoll_NeverBreaksAtFullStructure_AlwaysAtNone_AndAtItsShareBetween()
    {
        var dice = new Random(58);
        Assert.DoesNotContain(true, Enumerable.Range(0, 1000).Select(_ => GangFlight.Breaks(dice, 0f)));
        Assert.DoesNotContain(false, Enumerable.Range(0, 1000).Select(_ => GangFlight.Breaks(dice, 1f)));
        int broken = Enumerable.Range(0, 10000).Count(_ => GangFlight.Breaks(dice, 0.3f));
        Assert.InRange(broken, 2800, 3200);
    }

    // Each muzzle and the engine roll on their own: at an even chance a zone's four parts split rather than break together.
    [Fact]
    public void AZonesParts_EachRollOnTheirOwn()
    {
        var dice = new Random(58);
        var splits = Enumerable.Range(0, 200).Select(_ => Enumerable.Range(0, 4).Count(part => GangFlight.Breaks(dice, 0.5f))).ToList();
        Assert.Contains(splits, n => n is > 0 and < 4);
    }

    [Theory]
    [InlineData("wep_30", 0, AmmoKind.Slug)]
    [InlineData("wep_51", 2, AmmoKind.DumDum)]
    [InlineData("wep_62", 3, AmmoKind.ArmourPiercing)]
    [InlineData("wep_73", 4, AmmoKind.Magnesium)]
    public void AGunWeaponId_NamesItsStockLine(string id, int calibre, AmmoKind kind) =>
        Assert.Equal(new AmmoLine(calibre, kind), AmmoLine.OfWeapon(id));

    [Theory]
    [InlineData("wep_06")]
    [InlineData("wep_34")]
    [InlineData("wep_74")]
    [InlineData("wep_x")]
    [InlineData("gun_30")]
    public void AnyOtherWeaponId_NamesNoLine(string id) => Assert.Null(AmmoLine.OfWeapon(id));

    [Fact]
    public void OneSeed_IsOneContract()
    {
        Assert.Equal(ContractBoard.FirstOffer(7), ContractBoard.FirstOffer(7));
        Assert.NotEqual(ContractBoard.FirstOffer(7).Seed, ContractBoard.FirstOffer(8).Seed);
    }

    [Fact]
    public void ACareerSeedThatIsNoNumber_IsIgnored()
    {
        var spec = SessionSpec.Parse(new[] { "--career-seed=abc" });
        Assert.False(spec.World.Career);
        Assert.Null(CareerSorties.ContractFor(spec.World));
        Assert.Equal(spec, CareerSorties.ResolveSpec(spec));
    }

    [Fact]
    public void AMenuSortie_CarriesItsContractsGeneratorInputs()
    {
        var contract = new Contract(4, JobType.Strike, EmployerKind.Militia, 3, 5000, 2, 6, 99, "C1");
        var seat = CareerSorties.SeatOf(new PlaneInstance(new CustomPlaneDef { Airframe = 10 }), 0, null);
        var spec = SessionSpec.FromCareer(SessionSpec.Parse(new[] { "--ia=x.json" }), CareerSorties.ChapterOf(contract),
            CareerSorties.SortieOf(contract, 2) with { Seats = new[] { seat, seat, seat } }, new[] { "player_bhawk" });

        var (back, wingmen) = CareerSorties.ContractFor(spec.World)!.Value;
        Assert.Equal((contract.Job, contract.Threat, contract.Seed, 2, "C1"), (back.Job, back.Threat, back.Seed, wingmen, back.Chapter));
        Assert.Equal(("C1", "IA1", SessionMode.Fly), (spec.World.Chapter, spec.World.Mission, spec.Kind.Mode));
        // The session's resolve keeps the world the launch named.
        Assert.Equal(spec, CareerSorties.ResolveSpec(spec));
        Assert.Null(spec.World.IaPath);
    }

    [Fact]
    public void OtherMenuLaunches_DropACommandLineCareerSeed()
    {
        var cli = SessionSpec.Parse(new[] { "--career-seed=7" });
        Assert.False(SessionSpec.FromMenu(cli, "C1", new[] { "player_bhawk" }, MenuMode.Free).World.Career);
        Assert.False(SessionSpec.FromCampaign(cli, "pilot", 0, new[] { "player_bhawk" }, 1).World.Career);
    }

    [Fact]
    public void Briefing_OfAStrike()
    {
        var spec = Spec(JobType.Strike, centre: new Vector3(0f, 0f, -3000f), ReserveTrigger.FirstTargetDestroyed,
            new[] { new MissionObjective(ObjectiveKind.DestroyTargets, true), new MissionObjective(ObjectiveKind.DestroyWave, false) },
            Enemy(EnemyWave.Initial), Enemy(EnemyWave.Initial), Enemy(EnemyWave.Reserve));

        Assert.Equal(
            new[]
            {
                "Strike contract, threat 3 of 5.",
                "The area lies 3.0 km north of your start, bearing 000.",
                "2 enemy aircraft defending the targets.",
                "A reserve of 1 aircraft comes in once the first target is destroyed.",
                "Targets: 2 supply dumps, guarded by 1 flak battery.",
                "Primary: destroy every ground target.",
                "Secondary: shoot down the enemy fighters.",
            },
            CareerBriefing.Lines(spec));
    }

    [Fact]
    public void Briefing_OfAPatrol()
    {
        var spec = Spec(JobType.Patrol, centre: new Vector3(-1000f, 0f, 1000f), ReserveTrigger.TimeElapsed,
            new[] { new MissionObjective(ObjectiveKind.DestroyWave, true), new MissionObjective(ObjectiveKind.DestroyWave, false, EnemyWave.Reserve) },
            Enemy(EnemyWave.Initial), Enemy(EnemyWave.Reserve), Enemy(EnemyWave.Reserve));

        Assert.Equal(
            new[]
            {
                "Patrol contract, threat 3 of 5.",
                "The area lies 1.4 km southwest of your start, bearing 225.",
                "1 enemy aircraft on the patrol route.",
                "A reserve of 2 aircraft comes in 120 seconds after the start, or as soon as the first wave is down.",
                "Primary: shoot down the enemy fighters.",
                "Secondary: shoot down the reserve fighters.",
            },
            CareerBriefing.Lines(spec));
    }

    private static EnemyFlight Enemy(EnemyWave wave) => new(0, SkillTier.Regular, Vector3.Zero, 0f, null, wave, 1000);

    private static MissionSpec Spec(JobType job, Vector3 centre, ReserveTrigger trigger, MissionObjective[] objectives, params EnemyFlight[] enemies) => new()
    {
        Job = job,
        Threat = 3,
        Seed = 1,
        Centre = centre,
        PlayerStart = new Vector3(0f, 300f, 0f),
        PlayerHeadingDeg = 0f,
        WingmanSeats = 1,
        Enemies = enemies,
        Targets = job == JobType.Patrol ? Array.Empty<TargetPlacement>() : new[]
        {
            new TargetPlacement("supply_dump", 0f, -3000f, 0),
            new TargetPlacement("supply_dump", 50f, -3000f, 0),
            new TargetPlacement(MissionGenerator.FlakPrefab, 200f, -3000f, 5000),
        },
        Objectives = objectives,
        ReserveTrigger = trigger,
        ReserveDelaySeconds = 120,
        Budget = 30000,
        Spent = 8000,
    };
}
