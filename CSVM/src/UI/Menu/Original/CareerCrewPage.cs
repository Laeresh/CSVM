using System;
using System.Linq;
using CSVM.Session.Career;
using CSVM.UI.Campaign;
using CSVM.Utils;
using static CSVM.UI.Menu.Original.CareerCrewContent;

namespace CSVM.UI.Menu.Original;

/// <summary>
/// The crew's keys and presses, which <see cref="CareerCrewSpread"/> draws: FIRE after asking, a pilot's raise, HIRE and
/// the Articles. The rules are <see cref="CareerCrewContent"/>'s.
/// </summary>
internal sealed class CareerCrewPage : CareerActionPage
{
    public const string FireRowPrefix = "CW_FIRE_";

    /// <summary>A pilot's raise row, indexed by crew index times four plus the <see cref="PilotSkill"/>.</summary>
    public const string RaiseRowPrefix = "CW_RAISE_";
    public const string HireRowPrefix = "CW_HIRE_";

    /// <summary>An Articles choice, indexed by <see cref="ArticlesMode"/>.</summary>
    public const string ArticlesRowPrefix = "CW_ARTICLES_";

    /// <summary>The crew page of <paramref name="router"/>'s.</summary>
    public CareerCrewPage(OriginalLogbookScreen router, CareerFeature career, IOriginalScreenHost host)
        : base(router, career, host)
    {
    }

    /// <inheritdoc/>
    public override void Activate(OriginalRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (OriginalWidgets.Indexed(row.Key, FireRowPrefix) is { } fire)
        {
            AskFire(fire);
            return;
        }

        if (OriginalWidgets.Indexed(row.Key, RaiseRowPrefix) is { } raise && Career.Current is { } training
            && raise / Skills.Length < training.Hands.Crew.Count)
        {
            Career.RaiseSkill(training.Hands.Crew[raise / Skills.Length].Id, Skills[raise % Skills.Length]);
            return;
        }

        if (OriginalWidgets.Indexed(row.Key, ArticlesRowPrefix) is { } articles && articles < ArticlesModes.Length)
        {
            Career.SetArticles(ArticlesModes[articles]);
            return;
        }

        // Read afresh: a save or load rerolls the pool's candidates as new objects.
        if (OriginalWidgets.Indexed(row.Key, HireRowPrefix) is { } hire && Career.Current?.Voyage.Recruits.Candidates.ElementAtOrDefault(hire) is { } candidate)
        {
            Career.Hire(candidate);
        }
    }

    // FIRE asks first, as SCUTTLE does: a fired member is gone for good.
    private void AskFire(int index)
    {
        if (Career.Current?.Hands.Crew.ElementAtOrDefault(index) is not { } member)
        {
            return;
        }

        Host.RaiseDialog(
            Lines.Format("career_crew.fire_they_leave_the", member.Name),
            DialogIcon.Query,
            new OriginalDialogAnswer(OriginalShell.DialogYesKey, CampaignBoards.DialogLeftKey, Lines.Text("career_crew.fire"), () => Career.Fire(member.Id)),
            new OriginalDialogAnswer(OriginalShell.DialogNoKey, CampaignBoards.DialogRightKey, Lines.Text("career.keep"), null));
    }
}
