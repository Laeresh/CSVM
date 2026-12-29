using System;
using CSVM.Flight.Airframe;
using CSVM.Flight.Camera;
using CSVM.Flight.Hangar;
using CSVM.Flight.Hud;
using CSVM.Session.Roster;
using CSVM.Spec;
using CSVM.Utils;

namespace CSVM.Launch;

/// <summary>The rebuild of a flown seat on another airframe, for <see cref="GameSession"/>: a mission script's, the headset
/// tuner's and a career relaunch's. Each puts the seat back on the wire and replaces its cockpit pass. A failed swap is
/// reported, not thrown. The seat keeps the aircraft the exception left it without, and the mission goes on.</summary>
internal sealed class AirframeSwaps
{
    private readonly Func<FlightRoster?> _roster;
    private readonly SessionNet _wire;
    private readonly Action<PlayerRig, CockpitOverlay?> _reseatPass;

    /// <summary>The swaps through <paramref name="roster"/>, null until the humans are seated.
    /// <paramref name="reseatPass"/> takes the seat and the pass its old interior was drawn in.</summary>
    public AirframeSwaps(Func<FlightRoster?> roster, SessionNet wire, Action<PlayerRig, CockpitOverlay?> reseatPass)
    {
        _roster = roster;
        _wire = wire;
        _reseatPass = reseatPass;
    }

    /// <summary><see cref="GameSession.SkipSwapRewire"/>.</summary>
    public bool SkipRewire { get; set; }

    /// <summary>A mission script's swap of <paramref name="owner"/>'s aircraft.</summary>
    public AirframeSwapResult Mission(PlayerRig owner, AirframeSwapOrder order, bool handsOver) =>
        Run(owner, roster => roster.RunSwap(owner, order, handsOver), $"airframe swap to '{order.Airframe.PlaneNode}'");

    /// <summary>--xr-tune's plane step. The seat keeps the pose it was flying and the pilot's own paint, and hands nothing
    /// over.</summary>
    public void Tuned(PlayerRig? rig, string planeNode)
    {
        if (rig?.Controller == null)
            return;
        var order = new AirframeSwapOrder(new AirframeSwapCode(0, string.Empty, planeNode), null, rig);
        Run(rig, roster => roster.RunSwap(rig, order, handsOver: false), $"xr tune: swap to '{planeNode}'");
    }

    /// <summary>A career relaunch: the seat rebuilt at its wreck, on the spare's own build, paint and fit. In co-op the seat
    /// is this machine's own or the copy of another's. Null when it fails. <paramref name="which"/> names a copy's seat in
    /// the report.</summary>
    public FlightController? Relaunch(PlayerRig? rig, CareerSeatSpec spare, string which)
    {
        if (rig?.Controller == null)
            return null;
        return Run(rig, roster => roster.SwapPlayerAirframe(rig, StockAirframes.Node(spare.Build.Airframe),
            shippedSkins: spare.ShippedSkins, build: spare.Build, fit: spare.Fit), $"career relaunch{which} in '{spare.Build.Name}'");
    }

    private T? Run<T>(PlayerRig rig, Func<FlightRoster, T> swap, string what)
    {
        if (_roster() is not { } roster)
            return default;
        var outgoingPass = rig.Controller?.Dressing.Pass;
        try
        {
            var result = swap(roster);
            _wire.RewireSeat(rig, SkipRewire);
            return result;
        }
        catch (Exception e)
        {
            Log.Warn("flight", $"{what} failed: {e.Message}");
            return default;
        }
        finally
        {
            _reseatPass(rig, outgoingPass);
        }
    }
}
