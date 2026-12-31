using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Flight.Airframe;
using CSVM.Flight.Hangar;
using CSVM.Flight.Hud;
using CSVM.Flight.Weapons;
using CSVM.Mech3;
using CSVM.Session.Career;
using CSVM.Spec;
using CSVM.UI.Menu.Original;
using CSVM.Utils;
using Godot;
using Xunit;
using Xunit.Abstractions;

namespace CSVM.Tests;

/// <summary>
/// What a career pilot's stats do to the plane a person flies: the factors a rating gives, the systems
/// under them, and who gets them. The hits themselves are the engine suite <c>pilot-stats-felt</c>'s.
/// </summary>
[Collection(nameof(CareerDecalTests))]
public sealed class PilotBonusTests : IDisposable
{
    private const float Dt = 1f / 60f;

    // A light fighter, a middling one and the heaviest bomber.
    private static readonly string[] Planes = { "player_fury", "player_bhawk", "player_balmoral" };

    private static readonly SettingContext Context = new(Det: true, Enhanced: false, Panes: 1);

    private static readonly CareerTunes Tunes = CareerTunes.Default;

    private readonly ITestOutputHelper _out;

    public PilotBonusTests(ITestOutputHelper output) => _out = output;

    public void Dispose() => PilotStatsSetting.Lookup.ResolveFrom(null, null, Context);

    [Fact]
    public void ARating_GivesItsShareOfTheFullBonus_AndNoneGivesTheOneNone()
    {
        Assert.Same(PilotBonus.None, CareerSorties.BonusOf(null, Tunes));
        Assert.Same(PilotBonus.None, Of(0));
        Assert.Equal(Tunes.Sortie.FullPilotBonus, Of(9));
        var half = CareerSorties.BonusOf(Enumerable.Repeat(3, 6).ToArray(), Tunes);
        Assert.Equal(1f + (0.15f / 3f), half.FireRate, 5);
        Assert.Equal(0.2f / 3f, half.Dodge, 5);

        // Each stat moves its own effects alone.
        var moved = new Dictionary<PilotSkill, string[]>
        {
            [PilotSkill.DeadEye] = new[] { "Scatter", "FlashSeconds" },
            [PilotSkill.QuickDraw] = new[] { "FireRate" },
            [PilotSkill.NaturalTouch] = new[] { "Turn", "TopSpeed" },
            [PilotSkill.SteadyHand] = new[] { "HitShake", "AimCatchup" },
            [PilotSkill.Constitution] = new[] { "NitroSeconds", "Injury", "SonicSeconds" },
            [PilotSkill.SixthSense] = new[] { "Dodge", "StatusStep" },
        };
        foreach (var skill in Enum.GetValues<PilotSkill>())
        {
            var ratings = new int[6];
            ratings[(int)skill] = 9;
            var bonus = CareerSorties.BonusOf(ratings, Tunes);
            Assert.Equal(
                moved[skill].Order(),
                typeof(PilotBonus).GetProperties().Where(p => !p.GetValue(bonus)!.Equals(p.GetValue(PilotBonus.None))).Select(p => p.Name).Order());
        }
    }

    [ExtractedDataFact]
    public void ThePlane_IsTheSameObjectWithoutABonus_AndACopyWithOne()
    {
        var stats = PlaneStats.Load(TestZrdr.Root, Planes[0]);
        var was = (stats.StickyBulletInaccuracy, stats.StickyBulletCatchupRate, stats.PitchTorque, stats.RollTorque, stats.RudderTorque, stats.EnginePower);

        Assert.Same(stats, stats.WithPilot(PilotBonus.None));
        var rated = stats.WithPilot(Of(9));

        Assert.Equal(was, (stats.StickyBulletInaccuracy, stats.StickyBulletCatchupRate, stats.PitchTorque, stats.RollTorque, stats.RudderTorque, stats.EnginePower));
        Assert.Equal(was.StickyBulletInaccuracy * 0.5f, rated.StickyBulletInaccuracy);
        Assert.Equal(was.StickyBulletCatchupRate * 1.5f, rated.StickyBulletCatchupRate);
        Assert.Equal(stats.FdSpeed, rated.FdSpeed);
    }

    [ExtractedDataFact]
    public void ANaturalTouch_FliesFasterByItsShare_AndTurnsQuicker()
    {
        foreach (string plane in Planes)
        {
            var stats = PlaneStats.Load(TestZrdr.Root, plane);
            var flown = new[] { 0, 5, 9 }.Select(r => stats.WithPilot(Of(r))).Select(s => (Speed: FlightModel.LevelTopSpeed(s, aiForcePath: false), Roll: Turned(s, roll: true), Loop: Turned(s, roll: false))).ToArray();
            _out.WriteLine($"{plane}: " + string.Join(" | ", flown.Select(f => FormattableString.Invariant($"{f.Speed:0.00} m/s, roll {f.Roll:0.00} s, loop {f.Loop:0.00} s"))));
            Assert.Equal(1f + (0.05f * 5f / 9f), flown[1].Speed / flown[0].Speed, 0.002f);
            Assert.Equal(1.05f, flown[2].Speed / flown[0].Speed, 0.002f);
            Assert.True(flown[2].Roll < flown[1].Roll && flown[1].Roll < flown[0].Roll, plane);
            Assert.True(flown[2].Loop < flown[1].Loop && flown[1].Loop < flown[0].Loop, plane);
        }
    }

    [Fact]
    public void AQuickDraw_FiresMoreInTenSeconds_GunsAndRocketsAlike()
    {
        var fired = new[] { 0, 5, 9 }.Select(r => TenSeconds(Of(r).FireRate)).ToArray();
        _out.WriteLine(string.Join(" | ", fired));

        Assert.Equal((101, 47), fired[0]);
        Assert.InRange(fired[1].Guns, 107, 110);
        Assert.InRange(fired[2].Guns, 114, 116);
        Assert.InRange(fired[1].Rockets, 50, 52);
        Assert.InRange(fired[2].Rockets, 54, 56);
    }

    [Theory]
    [InlineData(4, "")]
    [InlineData(5, "AP ~50%  HP ~100%")]
    [InlineData(6, "AP ~50%  HP ~75%")]
    [InlineData(7, "AP ~40%  HP ~70%")]
    [InlineData(8, "AP ~35%  HP ~70%")]
    [InlineData(9, "AP 32%  HP 67%")]
    public void ASixthSense_ReadsAnEnemysDamage_FromFiveUp_AndFinerEachPoint(int rating, string line)
    {
        const int own = AimAssist.PlayerTeam;
        int step = Of(rating).StatusStep;
        var at = new AimCandidate { Team = own + 1, Live = true, Source = new object() };
        string Read(TargetRef target) => TargetHud.Reading(target, own, step) is { } read ? TargetHud.ReadingLine(read, step) : "";

        var fury = TargetRef.ForAircraft(at, TargetClass.Enemy, "ai1", "Fury", health: 0.67f, armor: 0.32f);
        Assert.Equal(line, Read(fury));
        Assert.Equal(line.Length == 0 ? "" : line[(line.IndexOf("  ", StringComparison.Ordinal) + 2)..], Read(TargetRef.ForStructure(at, TargetClass.Enemy, "engine", category: "Destroy", categoryId: CategoryId.Destroy, health: 0.67f)));

        // A friend, a site to protect and a gun with no health figure say nothing.
        var friend = new AimCandidate { Team = own, Live = true, Source = new object() };
        Assert.Equal("", Read(TargetRef.ForAircraft(friend, TargetClass.Ally, "ai2", "Fury", health: 0.67f, armor: 0.32f)));
        Assert.Equal("", Read(TargetRef.ForStructure(at, TargetClass.Enemy, "ship", category: "Protect", categoryId: CategoryId.Other, health: 0.67f)));
        Assert.Equal("", Read(TargetRef.ForTurret(at, TargetClass.Enemy, "gun")));

        // Under a box it takes the free third slot, and off screen it stands above the clock line.
        var lines = new List<string>();
        TargetHud.LabelLines(fury, null, lines, reading: line);
        Assert.Equal(line.Length == 0 ? new[] { "", "Fury" } : new[] { "", "Fury", line }, lines);
        lines.Clear();
        TargetHud.LabelLines(fury, "4 o'clock", lines, keepSlots: false, line);
        Assert.Equal(line.Length == 0 ? new[] { "Fury", "4 o'clock" } : new[] { "Fury", line, "4 o'clock" }, lines);
    }

    [Fact]
    public void AnEnemyWithLittleLeft_NeverReadsAsGone()
    {
        var at = new AimCandidate { Team = AimAssist.PlayerTeam + 1, Live = true, Source = new object() };
        foreach (int step in Tunes.Sortie.SixthSenseStatusSteps.Where(s => s > 0))
        {
            Assert.Equal((0, step), TargetHud.Reading(TargetRef.ForAircraft(at, TargetClass.Enemy, "ai1", health: 0.004f, armor: 0f), AimAssist.PlayerTeam, step));
            Assert.Equal((100, 100), TargetHud.Reading(TargetRef.ForAircraft(at, TargetClass.Enemy, "ai1", health: 1f, armor: 1f), AimAssist.PlayerTeam, step));
            Assert.Equal((50, 50), TargetHud.Reading(TargetRef.ForAircraft(at, TargetClass.Enemy, "ai1", health: 0.5f, armor: 0.50001f), AimAssist.PlayerTeam, step));
        }
    }

    [Fact]
    public void AToughPilot_BoostsLonger_OnTheSameTankAndRefill()
    {
        float plain = BoostSeconds(1f);
        Assert.Equal(9.5f, plain, 0.1f);
        Assert.Equal(1.3f, BoostSeconds(Of(9).NitroSeconds) / plain, 0.01f);
        Assert.Equal(1f + (0.3f * 5f / 9f), BoostSeconds(Of(5).NitroSeconds) / plain, 0.01f);
    }

    [Fact]
    public void AToughPilot_IsHurtLessOften_OverTheWholeRoll()
    {
        const int rolls = 10000;
        int Hurt(bool bailed, bool heavy, float share) =>
            Enumerable.Range(0, rolls).Count(i => Hands.InjuryOf(i / (double)rolls, bailed, heavy, captain: false, Tunes, share) != InjuryOutcome.Unhurt);
        foreach (bool bailed in new[] { false, true })
        {
            foreach (bool heavy in new[] { false, true })
            {
                int plain = Hurt(bailed, heavy, 1f);
                Assert.InRange(Hurt(bailed, heavy, Of(9).Injury), (plain * 0.7) - 2, (plain * 0.7) + 2);
            }
        }
    }

    [Fact]
    public void TheSwitchedOnSortie_GivesEachPersonTheirSeatsPilot_AndNoOneElse()
    {
        var sortie = Seated() with { PilotStats = true };

        Assert.Equal(Enumerable.Repeat(9, 6), sortie.FeltRatings(0));
        Assert.Equal(Enumerable.Repeat(4, 6), sortie.FeltRatings(1));
        Assert.Null(sortie.FeltRatings(2)); // a guest on a loaner, which names no pilot
        Assert.Null(sortie.FeltRatings(3)); // a seat nobody sits in
        Assert.Null((sortie with { PilotStats = false }).FeltRatings(0));

        // The sortie, a Legends act and a race hold it in three places, and a plain launch in none.
        var cli = SessionSpec.Parse(new[] { "--mute" });
        Assert.Same(PilotBonus.None, Felt(cli, 0));
        foreach (var spec in new[] { cli.WithCareerSortie(sortie), cli.WithCareerRace(true, wing: sortie) })
        {
            Assert.Equal(Of(9), Felt(spec, 0));
            Assert.Equal(Of(4), Felt(spec, 1));
            Assert.Same(PilotBonus.None, Felt(spec, 2));
        }
    }

    [Fact]
    public void TheHostsSwitch_ReachesAGuest_WhateverTheirOwnSays()
    {
        PilotStatsSetting.Lookup.ResolveFrom(PilotStatsSetting.Off, null, Context);
        foreach (bool on in new[] { true, false })
        {
            var word = CareerCoop.Read(CareerCoop.Write(new CareerCoopWord("C3", 14136, Seated() with { PilotStats = on })))!;
            var guest = CareerCoop.GuestSpec(SessionSpec.Parse(new[] { "--mute" }), word, 1)!;
            Assert.Equal(on ? Of(4) : PilotBonus.None, Felt(guest, 1));
        }
    }

    [Theory]
    [InlineData("--career-captain-skill=9", 9)]
    [InlineData("--career-captain-skill=0", 0)]
    public void CareerCaptainSkill_RatesTheSeedCaptain_AndTurnsTheStatsOn(string flag, int rating)
    {
        var world = CareerSorties.SeatFreshGang(SessionSpec.Parse(new[] { "--career-seed=7", flag }), () => null).World;

        Assert.Equal(Enumerable.Repeat(rating, 6), world.FeltRatings(0));
        Assert.Null(CareerSorties.SeatFreshGang(SessionSpec.Parse(new[] { "--career-seed=7" }), () => null).World.FeltRatings(0));
    }

    [Theory]
    [InlineData("--career-captain-skill=10")]
    [InlineData("--career-captain-skill=x")]
    public void CareerCaptainSkill_OutsideTheRatings_IsIgnored(string flag)
    {
        var spec = SessionSpec.Parse(new[] { "--career-seed=7", flag });

        Assert.Null(spec.World.CareerCaptainSkill);
        Assert.Contains(spec.Warnings, n => n.Message.Contains("--career-captain-skill", StringComparison.Ordinal));
    }

    [Fact]
    public void TheSwitchedOffTags_PromiseNoEffect()
    {
        Assert.All(Enumerable.Range(0, 6), s => Assert.Equal((2, 3), (CareerCrewContent.CaptainTip(s).Length, CareerCrewContent.SkillTip(s).Length)));
        // The captain page's card cuts a longer line off.
        Assert.All(Enumerable.Range(0, 6), s => Assert.InRange(CareerCrewContent.PlayerTip(s)!.Length, 1, 50));
        string felt = CareerCrewContent.PlayerTip(0)!;

        PilotStatsSetting.Lookup.ResolveFrom(PilotStatsSetting.Off, null, Context);

        Assert.Null(CareerCrewContent.PlayerTip(0));
        Assert.Equal("Off in the game options", CareerCrewContent.CaptainTip(0)[1]);
        Assert.DoesNotContain(CareerCrewContent.SkillTip(0), l => l.Contains(felt, StringComparison.Ordinal));
    }

    // As the roster makes it, whose own policy asks the engine for its display.
    private static PilotBonus Felt(SessionSpec spec, int seat) => CareerSorties.BonusOf(spec.World.FeltRatings(seat), Tunes);

    private static PilotBonus Of(int rating) => CareerSorties.BonusOf(Enumerable.Repeat(rating, 6).ToArray(), Tunes);

    // A captain rated 9, a guest in a wingman's seat rated 4 and a guest on a loaner.
    private static CareerSortieSpec Seated()
    {
        CareerSeatSpec Seat(int plane, int? rating, int? guest) => new(plane, new CustomPlaneDef { Name = "Plane " + plane, Airframe = 5, Engine = 1 }, new int[9], 0, null, Guest: guest)
        {
            Pilot = rating is { } r ? new CareerPilotSpec(plane, Enumerable.Repeat(r, 6).ToArray(), 0) : null,
        };
        return CareerSorties.SortieOf(CareerSorties.DirectContract(JobType.Patrol, 7, "C3"), 1) with { Seats = new[] { Seat(0, 9, null), Seat(1, 4, 1), Seat(2, null, 2) } };
    }

    // Seconds a full stick takes to bring the plane once round, in a roll or a loop, from level flight at its rated speed.
    private static float Turned(PlaneStats stats, bool roll)
    {
        var model = new FlightModel(stats);
        model.Reset(new Vector3(0f, 1500f, 0f), Basis.Identity, stats.FdSpeed, 1f);
        float angle = 0f;
        int steps = 0;
        for (; angle < Mathf.Tau && steps < 60 * 60; steps++)
        {
            model.Step(new FlightInput { Throttle = 1f, Roll = roll ? 1f : 0f, Pitch = roll ? 0f : 1f }, Dt);
            angle += Mathf.Abs(roll ? model.BodyRates.Z : model.BodyRates.X) * Dt;
        }

        return steps * Dt;
    }

    private static (int Guns, int Rockets) TenSeconds(float rate)
    {
        var fire = new FireControl(new[] { new Slot(10f) }, new[] { new Slot(5f) }, autoFireRockets: true, infiniteAmmo: true, 0, null) { RateFactor = rate };
        int guns = 0, rockets = 0;
        for (int i = 0; i < 601; i++)
        {
            var o = fire.Step(Dt, new FireInputs { FireHeld = true, RocketHeld = true });
            guns += o.GunShots.Count;
            rockets += o.RocketPylon >= 0 ? 1 : 0;
        }

        return (guns, rockets);
    }

    private static float BoostSeconds(float length)
    {
        var nitro = new NitroSystem { Installed = true, BoostLength = length };
        int ticks = 0;
        do
        {
            nitro.BeginStep();
            nitro.HumanCommand(ticks == 0, false, Dt);
            nitro.Advance(Dt, false);
            ticks++;
        }
        while (nitro.Boosting && ticks < 60 * 60);
        return ticks * Dt;
    }

    private sealed class Slot : IGunSlot, IPylonSlot
    {
        public Slot(float rate) => Weapon = new WeaponDef { Id = "wep", Name = "wep", FireRate = rate };

        public WeaponDef Weapon { get; }

        public int Ammo { get; set; } = 1000;

        public int Capacity => 1000;

        public int MuzzleCount => 1;

        public float RefireSeconds => 0f;
    }
}
