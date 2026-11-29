using System;

namespace CSVM.UI.Menu.Original;

/// <summary>
/// The gang roster's keys and presses, which <see cref="CareerRosterShelf"/> draws: a press on a saved gang opens it,
/// and START starts a gang under the typed name. The name rule is <see cref="CareerRosterContent"/>'s.
/// </summary>
internal sealed class CareerRosterPage : CareerActionPage
{
    public const string GangRowPrefix = "CR_GANG_";
    public const string NameKey = "CR_E_NAME";
    public const string StartKey = "CR_START";

    /// <summary>The roster of <paramref name="router"/>'s.</summary>
    public CareerRosterPage(OriginalLogbookScreen router, CareerFeature career, IOriginalScreenHost host)
        : base(router, career, host)
    {
    }

    /// <summary>The new gang's name as typed so far.</summary>
    public string Draft { get; set; } = string.Empty;

    /// <inheritdoc/>
    public override void Activate(OriginalRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (OriginalWidgets.Indexed(row.Key, GangRowPrefix) is { } gang)
        {
            if (gang < Career.Careers.Count && Career.Open(Career.Careers[gang]))
            {
                // A pool left unpicked at a quit waits for its picks.
                Router.OpenBridgeOrSalvage();
            }

            return;
        }

        if (row.Key == StartKey && Career.Start(Draft))
        {
            Draft = string.Empty;
            Router.OpenBridge();
        }
    }

    /// <summary>Typed characters and Backspace into the name box; false when the frame typed nothing.</summary>
    public bool Type(MenuCommands commands)
    {
        ArgumentNullException.ThrowIfNull(commands);
        if (commands.Typed.Length == 0 && !commands.Erase)
        {
            return false;
        }

        Draft = CareerRosterContent.Typed(Draft, commands.Typed, commands.Erase);
        return true;
    }
}
