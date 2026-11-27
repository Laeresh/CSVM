using System.Collections.Generic;
using System.Linq;
using CSVM.Extraction;
using CSVM.Flight.Modes;
using CSVM.Mech3;
using CSVM.Session.Career;
using Godot;
using Xunit;
using Xunit.Abstractions;

namespace CSVM.Tests;

/// <summary>The gang's zeppelin at its world's mooring (decision 13). The mooring is a Pandora
/// record, else a friendly one, else any, nearest the mission starts. A sortie whose every objective
/// lies within the radius has the zeppelin, outside the opposition budget. A farther one has none.</summary>
public class CareerMooringTests
{
    private readonly ITestOutputHelper _out;

    public CareerMooringTests(ITestOutputHelper output) => _out = output;

    [Fact]
    public void TheMooring_PrefersThePandora_ThenAFriend_ThenTheNearestToTheStarts()
    {
        var starts = new[] { new SpawnPoint(new Vector3(0f, 300f, 0f), 0f) };
        var far = new ZeppelinSite(new Vector3(9000f, 500f, 0f), 0f, "A", SiteCatalogue.PandoraNode, "M02");
        var near = new ZeppelinSite(new Vector3(100f, 500f, 0f), 0f, "B", "cargozep1", "M01");
        var ally = new ZeppelinSite(new Vector3(5000f, 500f, 0f), 0f, "C", "cargozep2", "M03", "ally");
        var nearPandora = far with { Position = new Vector3(2000f, 500f, 0f), Mission = "M04" };

        Assert.Equal(far, Catalogue(starts, near, ally, far).Mooring);
        Assert.Equal(nearPandora, Catalogue(starts, far, nearPandora).Mooring);
        Assert.Equal(ally, Catalogue(starts, near, ally).Mooring);
        Assert.Equal(near, Catalogue(starts, ally with { Team = null }, near).Mooring);
        Assert.Null(Catalogue(starts).Mooring);
    }

    [Fact]
    public void ASortie_IsNearOnlyWhenEveryObjectiveLiesWithinTheRadius()
    {
        var mooring = new Vector3(0f, 500f, 0f);
        var spec = Spec(new Vector3(1000f, 400f, 0f), new[] { new TargetPlacement("supply_dump", 5900f, 0f, 0) },
            new[] { Enemy(new Vector3(0f, 2000f, -5900f), EnemyWave.Initial), Enemy(new Vector3(-20000f, 400f, 0f), EnemyWave.Reserve) });

        // Height is ignored and the reserve, which flies in to the centre, does not count.
        Assert.True(CareerDirector.NearMooring(spec, mooring));
        Assert.False(CareerDirector.NearMooring(spec with { Targets = new[] { new TargetPlacement("supply_dump", 6100f, 0f, 0) } }, mooring));
        Assert.False(CareerDirector.NearMooring(spec with { Centre = new Vector3(0f, 0f, 6001f) }, mooring));
        Assert.False(CareerDirector.NearMooring(spec, mooring, radius: 5000f));
    }

    [Fact]
    public void ANearSortie_CarriesTheMooring_OutsideTheBudget_AndAFarOneHasNone()
    {
        var nets = new List<AiNet>
        {
            new()
            {
                Id = 1,
                Name = "Route",
                Nodes = Enumerable.Range(0, 4).Select(i => new AiNetNode(new Vector3(i * 500f, 400f, 0f), new float[0])).ToList(),
                Edges = Enumerable.Range(0, 3).Select(i => (i, i + 1)).ToList(),
            },
        };
        var pandora = new ZeppelinSite(new Vector3(750f, 500f, 0f), 0f, "Net", SiteCatalogue.PandoraNode, "M01");
        var contract = new Contract(1, JobType.Patrol, EmployerKind.Militia, 3, 1000, 0, 5, 7, "C3");

        var near = CareerDirector.Generate("C3", contract, SiteCatalogue.Build(nets, new SpawnPoint[0], new[] { pandora }), 1)!;
        Assert.Equal(pandora, near.Zeppelin);
        Assert.Equal(near.Enemies.Sum(e => e.Value) + near.Targets.Sum(t => t.Value), near.Spent);

        var away = pandora with { Position = new Vector3(20000f, 500f, 0f) };
        var far = CareerDirector.Generate("C3", contract, SiteCatalogue.Build(nets, new SpawnPoint[0], new[] { away }), 1)!;
        Assert.Null(far.Zeppelin);
        Assert.Equal(near.Spent, far.Spent);
        Assert.Null(CareerDirector.Generate("C3", contract, SiteCatalogue.Build(nets, new SpawnPoint[0], new ZeppelinSite[0]), 1)!.Zeppelin);
    }

    /// <summary>Every world authors the Pandora in its campaign missions, so every mooring is a
    /// Pandora record its mission's file reads. Every world flies near patrols, C1 nothing else in 40 seeds.</summary>
    [ExtractedDataTheory]
    [InlineData("C1", "M04")]
    [InlineData("C1B", "M03")]
    [InlineData("C1C", "M01")]
    [InlineData("C2", "M02")]
    [InlineData("C2B", "M04")]
    [InlineData("C3", "M04")]
    [InlineData("C4", "M02")]
    [InlineData("C5", "M04")]
    public void EachWorld_MoorsThePandora(string chapter, string mission)
    {
        var harvested = CareerDirector.HarvestSites(chapter, TestZrdr.Root, TestZrdr.Chapter(chapter), TestZrdr.Mission);
        var mooring = harvested.Mooring;
        Assert.NotNull(mooring);
        var m = mooring.Value;
        Assert.Equal((SiteCatalogue.PandoraNode, mission), (m.Node, m.Mission));
        var record = Zeppelins.Load(TestZrdr.Mission(chapter, m.Mission)).Single(d => d.Node == m.Node);
        Assert.Equal(m.Position, record.Position);

        int near = 0;
        const int seeds = 40;
        for (ulong seed = 1; seed <= seeds; seed++)
        {
            var patrol = new Contract(0, JobType.Patrol, EmployerKind.Broker, 3, 0, 0, 0, seed, chapter);
            near += CareerDirector.Generate(chapter, patrol, harvested, 1)!.Zeppelin != null ? 1 : 0;
        }

        _out.WriteLine($"{chapter}: mooring {m.Node} from {m.Mission} at ({m.Position.X:0},{m.Position.Y:0},{m.Position.Z:0}) yaw {m.YawDeg:0}; {near} of {seeds} patrols near");
        Assert.True(near > 0);
    }

    // B13: IA1 lists none of pzep_hookup.zrd. The hookup, the launch doors and the crane come in
    // through the admit, compiled from the mooring's mission with their SI scripts, one copy each.
    [ExtractedDataFact]
    public void TheMooringsMission_AdmitsTheHookupCompiled_WithItsScripts()
    {
        const string chapter = "C3";
        string extracted = TestData.ExtractedRoot!;
        AnimProgram Load(AnimArchive? from) => AnimProgram.Load(TestZrdr.Root, TestZrdr.Chapter(chapter),
            TestZrdr.Mission(chapter, CareerDirector.HostMission),
            AnimArchive.Load(SessionPaths.ChapterAnim(extracted, chapter), "cam_anim"),
            AnimArchive.Load(SessionPaths.MissionAnim(extracted, chapter, CareerDirector.HostMission), "mis_anim"),
            CareerDirector.HookupAnims, from);

        var readerOnly = Load(null).ByAnimName("hooked_to_klondike").Single();
        Assert.Null(readerOnly.Archive);

        var program = Load(AnimArchive.Load(SessionPaths.MissionAnim(extracted, chapter, "M04"), "mis_anim"));
        var film = program.ByAnimName("hooked_to_klondike").Single();
        Assert.NotNull(film.Archive);
        Assert.All(Enumerable.Range(0, film.SiScriptIds.Length), slot => Assert.NotNull(program.ScriptFor(film, slot)));
        foreach (string name in CareerDirector.HookupAnims)
        {
            Assert.Single(program.ByAnimName(name));
        }
    }

    private static SiteCatalogue Catalogue(SpawnPoint[] starts, params ZeppelinSite[] zeppelins) =>
        SiteCatalogue.Build(new AiNet[0], starts, zeppelins);

    private static EnemyFlight Enemy(Vector3 at, EnemyWave wave) => new(0, SkillTier.Rookie, at, 0f, null, wave, 100);

    private static MissionSpec Spec(Vector3 centre, TargetPlacement[] targets, EnemyFlight[] enemies) => new()
    {
        Job = JobType.Strike,
        Threat = 3,
        Seed = 1,
        Centre = centre,
        PlayerStart = Vector3.Zero,
        PlayerHeadingDeg = 0f,
        WingmanSeats = 1,
        Enemies = enemies,
        Targets = targets,
        Objectives = new[] { new MissionObjective(ObjectiveKind.DestroyTargets, true) },
        ReserveTrigger = ReserveTrigger.FirstTargetDestroyed,
        ReserveDelaySeconds = 0,
        Budget = 0,
        Spent = 0,
    };
}
