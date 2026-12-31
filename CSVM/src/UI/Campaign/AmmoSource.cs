using System.Collections.Generic;
using CSVM.Flight.Weapons;
using CSVM.Mech3.Files;

namespace CSVM.UI.Campaign;

/// <summary>
/// What the ammo page (<see cref="CampaignAmmoPage"/>) fits, and where its picks go. The campaign
/// answers with a working copy written on ACCEPT, Instant Action with a live edit CANCEL takes back.
/// Picks and options are rows of the original's two tables, ammunition 0 to 4 and ordnance 0 to 11.
/// Each side keeps its own stored form behind that.
/// </summary>
public interface IAmmoSource
{
    /// <summary>The string table the page's words come from.</summary>
    UiStrings Strings { get; }

    /// <summary>The aeroplane being fitted, or null for none. ⚠ Answer the same instance until the
    /// aeroplane or its options change. The page refills its fields on a new one, which closes an
    /// open list.</summary>
    AmmoFit? Fit { get; }

    /// <summary>Puts ammunition <paramref name="row"/> in gun group <paramref name="group"/>.</summary>
    void PickAmmo(int group, int row);

    /// <summary>Hangs ordnance <paramref name="row"/> in field <paramref name="cell"/>.</summary>
    void PickOrdnance(int cell, int row);

    /// <summary>ACCEPT LOADOUT: the picks stand.</summary>
    void Accept();

    /// <summary>CANCEL LOADOUT or Back: the fit is what it was on entry.</summary>
    void Cancel();

    /// <summary>Returns to the screen that opened the page, after either button.</summary>
    void Leave();
}

/// <summary>One drop-down of the page: the table rows its list offers, and the one standing on
/// entry. A gun's carries its calibre index too, 0 to 4 for .30 to .70.</summary>
public sealed record AmmoField(IReadOnlyList<int> Rows, int Pick, int Calibre = 0);

/// <summary>One aeroplane as the page draws it: its plane line, the node whose silhouettes it takes
/// and the stock airframe they fall back on. Then come the four gun groups and eight pylon fields,
/// null where the screen draws none.</summary>
public sealed record AmmoFit(
    string Name, string Node, int Airframe,
    IReadOnlyList<AmmoField?> Guns, IReadOnlyList<AmmoField?> Pylons, LoadoutOptions Options);
