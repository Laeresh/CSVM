using System;
using CSVM.Session.Career;

namespace CSVM.UI.Menu.Original;

/// <summary>
/// The gang roster's keys and presses, which <see cref="CareerRosterShelf"/> draws. A press on a saved gang opens it.
/// An option row's arrows step the new gang's options, and START starts the typed gang on them. The name rule and the
/// steps are <see cref="CareerRosterContent"/>'s.
/// </summary>
internal sealed class CareerRosterPage : CareerActionPage
{
    public const string GangRowPrefix = "CR_GANG_";
    public const string NameKey = "CR_E_NAME";
    public const string StartKey = "CR_START";

    /// <summary>An option row's back and on arrows, ahead of the row's index.</summary>
    public const string OptionPrefix = "CR_OPT_";
    public const string LessPrefix = OptionPrefix + "LESS_";
    public const string MorePrefix = OptionPrefix + "MORE_";

    /// <summary>The roster of <paramref name="router"/>'s.</summary>
    public CareerRosterPage(OriginalLogbookScreen router, CareerFeature career, IOriginalScreenHost host)
        : base(router, career, host)
    {
    }

    /// <summary>The new gang's name as typed so far.</summary>
    public string Draft { get; set; } = string.Empty;

    /// <summary>The new gang's options as picked so far.</summary>
    public CareerOptions Options { get; set; } = CareerOptions.Default;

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

        if ((OriginalWidgets.Indexed(row.Key, LessPrefix) ?? OriginalWidgets.Indexed(row.Key, MorePrefix)) is { } option)
        {
            Options = CareerRosterContent.Step(Options, option, row.Key.StartsWith(LessPrefix, StringComparison.Ordinal) ? -1 : 1);
            return;
        }

        if (row.Key == StartKey && Career.Start(Draft, Options))
        {
            (Draft, Options) = (string.Empty, CareerOptions.Default);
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
