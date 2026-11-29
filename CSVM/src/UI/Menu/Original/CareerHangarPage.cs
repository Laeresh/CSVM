using System;
using static CSVM.UI.Menu.Original.CareerHangarContent;

namespace CSVM.UI.Menu.Original;

/// <summary>
/// The hangar's keys and presses, which <see cref="CareerHangarSpread"/> draws: the mechanic's queue (QUEUE or DROP,
/// UP, FIRST, QUEUE ALL) and STRIP ALL. REFIT is the spread's own, the plane's blueprint on the table. The rules are
/// <see cref="CareerHangarContent"/>'s.
/// </summary>
internal sealed class CareerHangarPage : CareerActionPage
{
    public const string RefitRowPrefix = "CH_REFIT_";
    public const string QueueRowPrefix = "CH_QUEUE_";
    public const string UpRowPrefix = "CH_UP_";
    public const string FirstRowPrefix = "CH_FIRST_";
    public const string QueueAllKey = "CH_ALL";

    /// <summary>STRIP ALL on a plane, every gun and the engine into the hold.</summary>
    public const string StripRowPrefix = "CH_STRIP_";

    /// <summary>DROP on a plane's ticket, the repair out of the queue as QUEUE's DROP takes it.</summary>
    public const string DropRowPrefix = "CH_DROP_";

    /// <summary>The hangar of <paramref name="router"/>'s. REFIT and STRIP ALL stand only where
    /// <paramref name="canRefit"/>, which a hangar feature gives.</summary>
    public CareerHangarPage(OriginalLogbookScreen router, CareerFeature career, IOriginalScreenHost host, bool canRefit)
        : base(router, career, host) => CanRefit = canRefit;

    /// <summary>Whether REFIT and STRIP ALL stand, which they do with a hangar feature.</summary>
    internal bool CanRefit { get; }

    /// <inheritdoc/>
    public override void Activate(OriginalRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (OriginalWidgets.Indexed(row.Key, QueueRowPrefix) is { } queued && Career.Current is { } shop && queued < shop.Planes.Count)
        {
            _ = ToggleQueue(Career, shop, queued);
            return;
        }

        if (OriginalWidgets.Indexed(row.Key, UpRowPrefix) is { } up)
        {
            Career.MoveRepairUp(up);
            return;
        }

        if (OriginalWidgets.Indexed(row.Key, FirstRowPrefix) is { } first)
        {
            Career.MoveRepairFirst(first);
            return;
        }

        if (OriginalWidgets.Indexed(row.Key, DropRowPrefix) is { } drop)
        {
            Career.UnqueueRepair(drop);
            return;
        }

        if (OriginalWidgets.Indexed(row.Key, StripRowPrefix) is { } strip && CanRefit)
        {
            Career.StripPlane(strip);
            return;
        }

        if (row.Key == QueueAllKey)
        {
            Career.QueueAllRepairs();
        }
    }
}
