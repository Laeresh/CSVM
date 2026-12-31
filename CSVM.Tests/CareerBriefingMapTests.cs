using System;
using System.IO;
using System.Linq;
using CSVM.Mech3.Files;
using CSVM.Session.Career;
using CSVM.UI.Campaign;
using CSVM.UI.Menu;
using Xunit;

namespace CSVM.Tests;

/// <summary>The career briefing places its marks through the chapter pause screen's world window,
/// moved onto the whole map sheet the briefing draws.</summary>
public class CareerBriefingMapTests
{
    /// <summary>Every C3 mission's pause flags land, through the crop's offset, within a pixel of
    /// the same flags its briefing script authors on the whole sheet. So one sheet, one window.</summary>
    [ExtractedDataFact]
    public void ThePauseCropOffsetLandsEachFlagOnItsBriefingFlag()
    {
        var escape = EscapeDialog.Load(TestZrdr.Root, EscapeDialog.CampaignFile);
        var briefing = BriefingDialog.Load(TestZrdr.Root);
        int compared = 0;
        foreach (var mission in CampaignSequence.Load(TestZrdr.Root).Where(m => m.ChapterFolder == "c3"))
        {
            var pause = escape.Find(EscapeDialog.CampaignKey(mission.Campaign, mission.Mission))!;
            var brief = briefing.Find(mission.Campaign, mission.Mission)!;
            Assert.Equal(pause.Map!.Bitmap, brief.Background);
            var pins = EscapeDialog.Settled(brief.Steps).Elements.Where(e => e.Id.StartsWith("OBJPIN", StringComparison.Ordinal)).ToDictionary(e => e.Id);
            foreach (var flag in EscapeDialog.Settled(pause.Steps).Elements.Where(e => e.Id.StartsWith("OBJPIN", StringComparison.Ordinal)))
            {
                var on = pins[flag.Id].At;
                Assert.InRange(flag.At.X - pause.Map.Position.X + pause.Map.Clip.X0 - on.X, 0f, 1f);
                Assert.InRange(flag.At.Y - pause.Map.Position.Y + pause.Map.Clip.Y0 - on.Y, 0f, 1f);
                compared++;
            }
        }

        Assert.True(compared >= 10, $"{compared} flags compared");
    }

    /// <summary>Over twenty contracts of each job, the chosen sheet shows every strike target and
    /// part of every patrol's first wave. The chapter's sheets stop 1 km short of its eastern
    /// routes, so a patrol mark out there draws nothing, as the original's own icons do.</summary>
    [ExtractedDataFact]
    public void TheChosenSheetShowsEveryTargetAndPartOfEachPatrol()
    {
        var harvested = CareerSorties.HarvestSites("C3", TestZrdr.Root, TestZrdr.Chapter("C3"), TestZrdr.Mission);
        var catalogue = CareerLandSites.Load(Path.Combine(TestData.RepoRoot, "CSVM", "data", "career_land_sites.json")).OnLand("C3", harvested);
        for (ulong seed = 1; seed <= 40; seed++)
        {
            var contract = new Contract(0, seed % 2 == 0 ? JobType.Strike : JobType.Patrol, EmployerKind.Broker, 3, 0, 0, 0, seed);
            var mission = MissionGenerator.Generate(contract, catalogue, 1)!;
            var sheet = CareerSortieDraft.OnSheet(CareerSortieDraft.MapFor(TestZrdr.Root, "C3", mission)!);

            var marks = CareerSortieDraft.Marks(mission);
            int shown = marks.Count(m => sheet.TryProject(m.X, m.Z, out _));
            Assert.True(contract.Job == JobType.Strike ? shown == marks.Count : shown > 0, $"seed {seed} {contract.Job}: {shown} of {marks.Count} marks on {sheet.Bitmap}");
        }
    }
}
