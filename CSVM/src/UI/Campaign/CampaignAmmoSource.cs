using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Flight.Hangar;
using CSVM.Flight.Weapons;
using CSVM.Mech3.Files;
using CSVM.Session.Campaign;

namespace CSVM.UI.Campaign;

/// <summary>
/// The campaign's side of the ammo page: the record <see cref="CampaignFlow.AmmoTarget"/> names,
/// fitted from its hangar build or else its airframe's stock fit. Edits a working copy, the
/// original's own model (<c>uiData</c> 2035/2034): nothing reaches the record before ACCEPT.
/// The ordnance lists hold what the campaign's progress has unlocked.
/// </summary>
public sealed class CampaignAmmoSource : IAmmoSource
{
    private static readonly int[] AmmoRows = { 0, 1, 2, 3 };

    // The campaign ordinal each ordnance row unlocks at (campaign-screens.md "Ammo selection"), in
    // stock_loadouts.json's pylon_ordnance order.
    private static readonly int[] OrdnanceThreshold = { 1, 1, 2, 8, 7, 12, 7, 7, 17, 17, 20, 1 };

    private readonly CampaignFlow _flow;
    private readonly CustomPlaneStore? _planes;
    private StockLoadouts? _stock;

    private OwnedPlane? _plane;
    private AmmoFit? _fit;
    private int _ordinal;
    private int[] _ammo = Array.Empty<int>();
    private int[] _ordnance = Array.Empty<int>();

    /// <summary>Binds the source to its flow and the flow's own hangar store and stock-loadout
    /// table. Off-engine the store is null, and every plane reads as its stock fit.</summary>
    public CampaignAmmoSource(CampaignFlow flow)
        : this(flow, flow.Planes, flow.Stock)
    {
    }

    /// <summary>Binds the source to its flow over explicit stores, for engine-free testing.</summary>
    public CampaignAmmoSource(CampaignFlow flow, CustomPlaneStore? planes, StockLoadouts? stock)
    {
        _flow = flow;
        _planes = planes;
        _stock = stock;
    }

    /// <inheritdoc/>
    public UiStrings Strings => _flow.Strings;

    /// <summary>The target record's fit over the working copy, which is taken afresh when the flow
    /// names another record or a button dropped the last. ⚠ Key on the record, never an index: a
    /// guest's aircraft is not in the profile. Progress rebuilds the fit over the same copy.</summary>
    public AmmoFit? Fit
    {
        get
        {
            var target = _flow.AmmoTarget();
            if (target == null)
            {
                _plane = null;
                return null;
            }

            int ordinal = ProgressOrdinal();
            bool moved = !ReferenceEquals(target, _plane);
            if (moved)
            {
                _plane = target;
                _ammo = (int[])target.Ammo.Clone();
                _ordnance = (int[])target.Ordnance.Clone();
            }

            if (moved || _fit == null || ordinal != _ordinal)
            {
                _ordinal = ordinal;
                _fit = Read(target);
            }

            return _fit;
        }
    }

    // The stock table: the flow's, else (on-engine only, where res:// resolves) the default file.
    // Off-engine a flow without one reads every plane as fit-less rather than touching Godot.
    private StockLoadouts? Stock => _stock ??= _flow.Stock;

    /// <inheritdoc/>
    public void PickAmmo(int group, int row) => _ammo[group] = row;

    /// <inheritdoc/>
    public void PickOrdnance(int cell, int row) => _ordnance[cell] = row + 1;

    /// <summary>Writes the working copy into the record through the feature. That saves the profile
    /// for the seated player's aircraft, and nothing for a guest's session-scoped record.</summary>
    public void Accept()
    {
        if (_plane != null)
        {
            _flow.Feature.CommitLoadout(_plane, _ammo, _ordnance);
        }

        Cancel();
    }

    /// <summary>Drops the working copy, so the next read takes a fresh one off the record.</summary>
    public void Cancel() => _plane = null;

    /// <inheritdoc/>
    public void Leave() => _flow.GoTo(CampaignScreen.FlightCheck);

    // ⚠ A stock record must never look a build up by name, a guest's being named for its airframe.
    // A network guest's plane is its host's, whose build only the host's hangar word carries.
    private AmmoFit Read(OwnedPlane plane)
    {
        var built = _flow.Feature.IsGuest ? _flow.Feature.GuestBuildOf(plane)
            : _flow.Field.IsStock(plane) ? null
            : _planes?.Load(plane.Name);
        var stock = built == null ? Stock?.ForModel(StockAirframes.Node(plane.Airframe)) : null;

        var guns = new AmmoField?[CampaignAmmoPage.GroupRows];
        for (int group = 0; group < guns.Length; group++)
        {
            int? calibre = built != null
                ? built.Guns[group].Calibre
                : (stock?.Guns.LastOrDefault(gun => gun.Slot == group + 1)?.Caliber - 30) / 10;
            int ammo = _ammo[group];
            guns[group] = calibre is { } mounted
                ? new AmmoField(AmmoRows, AmmoRows.Contains(ammo) ? ammo : 0, mounted)
                : null;
        }

        var pylons = new AmmoField?[CampaignAmmoPage.PylonRows];
        for (int cell = 0; cell < pylons.Length; cell++)
        {
            bool hung = built == null ? Loadout.Hangs(stock?.Hardpoints, cell + 1)
                : cell < 4 ? cell < built.LeftHardpoints
                : cell - 4 < built.RightHardpoints;
            int row = CampaignLoadout.PylonRow(cell < _ordnance.Length ? _ordnance[cell] : 0);
            pylons[cell] = hung ? new AmmoField(Unlocked(row), row) : null;
        }

        return new AmmoFit(
            CampaignFlightCheckPage.PlaneLine(_flow, plane), plane.FlownNode(_flow.Feature.ModSet), plane.Airframe,
            guns, pylons, Stock?.Options ?? new LoadoutOptions());
    }

    // ⚠ The row the plane already carries stays in its own list whatever the threshold says. The
    // field draws what is fitted, and a list without it would show the wrong ordnance on a replay.
    private int[] Unlocked(int current) =>
        Enumerable.Range(0, CampaignLoadout.PylonRows)
            .Where(row => _ordinal >= OrdnanceThreshold[row] || row == current)
            .ToArray();

    // ⚠ Read the thresholds against the profile's progress, never the sortie's mission. The
    // original filters the rocket table on its completed-mission count, which a replay of an
    // earlier mission never lowers (docs/formats/campaign-screens.md, "Ammo selection"). A flow
    // carrying no profile has only the sortie to go on.
    private int ProgressOrdinal() =>
        Math.Max(1, (_flow.Profile?.MissionsCompleted ?? _flow.MissionSeq) + 1);
}
