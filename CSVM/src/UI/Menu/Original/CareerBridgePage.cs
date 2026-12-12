using System;
using System.Globalization;
using System.Linq;
using CSVM.UI.Campaign;
using CSVM.Utils;

namespace CSVM.UI.Menu.Original;

/// <summary>
/// The bridge's keys and presses, which the Chart and the Timeline draw: WAIT A DAY, the skip to the next event and
/// the event sortie. A pending event stands over the screen as the shell's message box, and SCUTTLE asks
/// first. Its words are those of <see cref="CareerBridgeContent"/>.
/// </summary>
internal sealed class CareerBridgePage : CareerActionPage
{
    public const string WaitKey = "CB_WAIT";
    public const string SkipKey = "CB_SKIP";

    /// <summary>The bridge's row that flies the pending event sortie, under the skip row.</summary>
    public const string EventSortieKey = "CB_EVENT_SORTIE";

    /// <summary>The Chart's FLY under the skip row while a contract is taken: CONTRACTS' FLY.</summary>
    public const string FlyKey = "CB_FLY";

    /// <summary>The running Legends act's FLY THE ACT, onto its next mission's briefing, and its GIVE UP THE ACT (C22).</summary>
    public const string ActKey = "CB_ACT";
    public const string GiveUpKey = "CB_GIVE_UP";

    // An event's message box buttons for its three choices; two take the outer pair.
    private static readonly (string Key, string Layout)[] EventSlots =
    {
        (OriginalShell.DialogYesKey, CampaignBoards.DialogLeftKey),
        (OriginalShell.DialogOkKey, CampaignBoards.DialogCenterKey),
        (OriginalShell.DialogNoKey, CampaignBoards.DialogRightKey),
    };

    /// <summary>The bridge of <paramref name="router"/>'s.</summary>
    public CareerBridgePage(OriginalLogbookScreen router, CareerFeature career, IOriginalScreenHost host)
        : base(router, career, host)
    {
    }

    /// <inheritdoc/>
    public override void Activate(OriginalRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        switch (row.Key)
        {
            case WaitKey:
                Career.Wait();
                AskEvent();
                break;
            case SkipKey when FightRaiders() || Career.ContinueTravel():
                break;
            case SkipKey:
                Career.SkipToNextEvent();
                AskEvent();
                break;
            case EventSortieKey when Career.TakeEventSortie():
                // As the base defence: a gang that cannot fly it lands on CONTRACTS, where ABANDON declines it.
                FlyOrContracts();
                break;
            case FlyKey when Career.Current is { Jobs.CanFlyContract: true }:
                Router.OpenSortie(CareerSortieDraft.Open(Career, Host.Data));
                break;
            case ActKey when row.Enabled && Career.Current is { } state && CareerBridgeContent.Act(state) != null:
                Router.OpenSortie(CareerSortieDraft.OpenLegends(Career, Host.Data, Host.MenuStrings));
                break;
            case GiveUpKey when row.Enabled:
                AskGiveUp();
                break;
        }
    }

    /// <summary>GIVE UP THE ACT asks first: the act's missions left are not flown.</summary>
    public void AskGiveUp()
    {
        if (Career.Current is not { } state || CareerBridgeContent.Act(state) is not { } act)
        {
            return;
        }

        Host.RaiseDialog(
            Lines.Format("career_chart.give_up_the_act", CareerWords.Words(act.Act.Region)),
            DialogIcon.Query,
            new OriginalDialogAnswer(OriginalShell.DialogYesKey, CampaignBoards.DialogLeftKey, Lines.Text("career_chart.give_up"), () => Career.GiveUpAct()),
            new OriginalDialogAnswer(OriginalShell.DialogNoKey, CampaignBoards.DialogRightKey, Lines.Text("career_chart.fly_on"), null));
    }

    /// <summary>Raises a pending event as the message box, one button a choice, unless a box already stands.
    /// The answer saves through CareerFeature.AnswerEvent. Back takes the last choice, as the box's Escape does. A co-op
    /// guest answers nothing, so none rises there.</summary>
    public void AskEvent()
    {
        if (Host.DialogOpen || Career.Following || Career.Current is not { } state || CareerBridgeContent.EventBox(state, EventSlots.Length) is not { } box)
        {
            return;
        }

        var slots = box.Choices == EventSlots.Length ? EventSlots : new[] { EventSlots[0], EventSlots[^1] };
        var answers = Enumerable.Range(0, box.Choices).Select(i => new OriginalDialogAnswer(slots[i].Key, slots[i].Layout,
            (i + 1).ToString(CultureInfo.InvariantCulture), () => Career.AnswerEvent(i))).ToArray();
        Host.RaiseDialog(box.Message, DialogIcon.Query, answers);
    }

    /// <summary>FIGHT THE RAIDERS, and CONTRACTS' FLY while a raid stands: takes the pending defence and opens its briefing. A
    /// gang that cannot fly it lands on CONTRACTS, where ABANDON concedes it. False with no defence to take.</summary>
    internal bool FightRaiders()
    {
        if (!Career.TakeDefence())
        {
            return false;
        }

        FlyOrContracts();
        return true;
    }

    /// <summary>SCUTTLE asks first: the gang <paramref name="name"/> and its save are gone for good. The roster asks
    /// it of the picked gang's log.</summary>
    internal void AskScuttle(string name)
    {
        Host.RaiseDialog(
            Lines.Format("career_chart.scuttle_the_gang_and", name),
            DialogIcon.Query,
            new OriginalDialogAnswer(OriginalShell.DialogYesKey, CampaignBoards.DialogLeftKey, Lines.Text("career_chart.scuttle"), () =>
            {
                Career.Delete(name);
                Host.Open(OriginalScreen.CareerRoster);
            }),
            new OriginalDialogAnswer(OriginalShell.DialogNoKey, CampaignBoards.DialogRightKey, Lines.Text("career.keep"), null));
    }

    // The taken base defence's or event sortie's briefing, else CONTRACTS when the gang cannot fly it.
    private void FlyOrContracts()
    {
        if (Career.Current!.Jobs.CanFlyContract)
        {
            Router.OpenSortie(CareerSortieDraft.Open(Career, Host.Data));
        }
        else
        {
            Host.Open(OriginalScreen.CareerContracts);
        }
    }
}
