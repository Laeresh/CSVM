using System;

namespace CSVM.UI.Menu.Original;

/// <summary>
/// One career page's keys, state and presses, with no drawing. The logbook spreads build rows on its keys and
/// hand a press here. The roster, bridge, contract board, hangar, port and crew each keep one, so a row's rule
/// lives once however many spreads show it.
/// </summary>
internal abstract class CareerActionPage
{
    /// <summary>A page of <paramref name="router"/>'s over <paramref name="career"/>, calling back into <paramref name="host"/>.</summary>
    protected CareerActionPage(OriginalLogbookScreen router, CareerFeature career, IOriginalScreenHost host)
    {
        Router = router ?? throw new ArgumentNullException(nameof(router));
        Career = career ?? throw new ArgumentNullException(nameof(career));
        Host = host ?? throw new ArgumentNullException(nameof(host));
    }

    /// <summary>The career screens' router, holding the doors between screens.</summary>
    protected OriginalLogbookScreen Router { get; }

    /// <summary>The career the page reads and acts through.</summary>
    protected CareerFeature Career { get; }

    /// <summary>The shell the page calls back into.</summary>
    protected IOriginalScreenHost Host { get; }

    /// <summary>A press on one of the page's keys.</summary>
    public abstract void Activate(OriginalRow row);
}
