using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Flight.Hangar;
using CSVM.Flight.Weapons;
using CSVM.Mech3.Files;
using CSVM.UI.Campaign;

namespace CSVM.UI.Menu.Original;

/// <summary>
/// Instant Action's side of the ammo page, over one seat's or the wingmen's
/// <see cref="LoadoutChoice"/>. The choice is edited live, so CANCEL puts back the picks that stood
/// on entry. Every option is offered, no campaign progress standing behind the screen, and gun
/// ammunition adds the stock table's "None".
/// </summary>
public sealed class InstantActionAmmoSource : IAmmoSource
{
    private readonly LoadoutOptions _options;
    private readonly Func<UiStrings> _strings;
    private readonly Action _leave;
    private readonly string?[] _gunsBefore;
    private readonly string?[] _pylonsBefore;

    /// <summary>A source over <paramref name="choice"/> as it stands, hung on the aeroplane at
    /// <paramref name="node"/>. The saved build it flies, if any, is <paramref name="build"/>.
    /// The way back to the screen that opened the page is <paramref name="leave"/>.</summary>
    public InstantActionAmmoSource(
        LoadoutChoice choice, string node, string name, CustomPlaneDef? build, StockLoadouts? stock,
        Func<UiStrings> strings, Action leave)
    {
        Choice = choice;
        _strings = strings;
        _leave = leave;
        _options = stock?.Options ?? new LoadoutOptions();
        _gunsBefore = Enumerable.Range(1, LoadoutChoice.MaxGunSlot).Select(choice.GunAmmoFor).ToArray();
        _pylonsBefore = Enumerable.Range(1, LoadoutChoice.MaxPylon).Select(choice.PylonFor).ToArray();

        // ⚠ A saved build stands on its OWN fit, not on its airframe's stock one. The original's
        // screen draws no rocket field for a pylon the record's hardpoint counts do not reach.
        var stockDef = stock != null ? ModPlanes.Current.StockFitFor(stock, node) : null;
        var def = build != null && stockDef != null ? CustomPlaneBuild.LoadoutFor(build, stockDef) : stockDef;
        int airframe = StockAirframes.IdOf(AirframeRegistry.Shared.StockNodeOf(node)) ?? 0;
        Fit = new AmmoFit(
            name, node, airframe,
            Enumerable.Range(1, LoadoutChoice.MaxGunSlot).Select(slot => GunField(def, slot)).ToArray(),
            Enumerable.Range(1, LoadoutChoice.MaxPylon).Select(pylon => PylonField(def, pylon)).ToArray(),
            _options);
    }

    /// <summary>The fit being edited.</summary>
    public LoadoutChoice Choice { get; }

    /// <inheritdoc/>
    public UiStrings Strings => _strings();

    /// <inheritdoc/>
    public AmmoFit Fit { get; }

    /// <inheritdoc/>
    public void PickAmmo(int group, int row) => Choice.SetGunAmmo(group + 1, _options.GunAmmo[row].Id);

    /// <inheritdoc/>
    public void PickOrdnance(int cell, int row) => Choice.SetPylon(cell + 1, _options.PylonOrdnance[row].Id);

    /// <summary>Nothing to write: the picks are in the fit already.</summary>
    public void Accept()
    {
    }

    /// <inheritdoc/>
    public void Cancel()
    {
        for (int i = 0; i < _gunsBefore.Length; i++)
        {
            Choice.SetGunAmmo(i + 1, _gunsBefore[i]);
        }

        for (int i = 0; i < _pylonsBefore.Length; i++)
        {
            Choice.SetPylon(i + 1, _pylonsBefore[i]);
        }
    }

    /// <inheritdoc/>
    public void Leave() => _leave();

    private static AmmoField Field(IReadOnlyList<LoadoutOption> options, string id, int calibre = 0)
    {
        var rows = Enumerable.Range(0, options.Count).ToArray();
        return new AmmoField(
            rows, Array.FindIndex(rows, row => string.Equals(options[row].Id, id, StringComparison.OrdinalIgnoreCase)), calibre);
    }

    // The gun a slot mounts. A turret slot is built inert, so a pick there would change nothing and
    // it takes no field.
    private AmmoField? GunField(LoadoutDef? def, int slot) =>
        def?.Guns.FirstOrDefault(gun => gun.Slot == slot && !gun.Turret) is { } gun
            ? Field(_options.GunAmmo, Choice.GunAmmoFor(slot) ?? gun.Ammo, (gun.Caliber - 30) / 10)
            : null;

    private AmmoField? PylonField(LoadoutDef? def, int pylon) =>
        Loadout.Hangs(def?.Hardpoints, pylon)
            ? Field(_options.PylonOrdnance,
                Choice.PylonFor(pylon) ?? def!.Hardpoints!.Stock[Array.IndexOf(Loadout.PylonFillOrder, pylon)])
            : null;
}
