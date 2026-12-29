using System;
using System.Collections.Generic;
using CSVM.Flight.Airframe;
using CSVM.Mech3.Anim;
using CSVM.Utils;

namespace CSVM.Session.Campaign;

/// <summary>A campaign mission's link in the anim runtime's <c>CALLBACK</c> host chain. It answers the codes that act
/// on the mission's roster, and hands every other one to whatever held the slot before it.</summary>
internal sealed class CampaignCallbackHost
{
    // The other roster code of the mission-script host, and its literal, the way `cargozep1` is 800's. The docking
    // film raises it to take the escorting wingman out of the world. Its very next event is her own "down" line. One
    // occurrence in the install (docs/formats/anim-definitions/cutscenes.md).
    private const int CodeRemoveWingman = 968;
    private const string RemovedWingman = "bswingman_1";

    // The roster's block names, a live view: a generator launch joins it.
    private readonly IEnumerable<string> _blocks;
    private readonly Func<string, FlightController?> _commanded;
    private readonly Func<string, bool> _launch;
    private readonly Func<int, string?, string?, bool> _answer;
    private Func<int, string?, string?, bool>? _inner;

    /// <summary>A link over the mission's roster. <paramref name="commanded"/> gives a block's aircraft while the mission
    /// still counts it, and <paramref name="launch"/> puts a deactivated one into the air.</summary>
    public CampaignCallbackHost(IEnumerable<string> blocks, Func<string, FlightController?> commanded, Func<string, bool> launch)
    {
        _blocks = blocks;
        _commanded = commanded;
        _launch = launch;
        _answer = Answer;
    }

    /// <summary>Takes the runtime's slot, chaining to its holder. A second bind neither chains to itself nor drops the
    /// rest of the chain.</summary>
    public void Bind(AnimRuntime runtime)
    {
        if (runtime.CallbackHost != _answer)
        {
            _inner = runtime.CallbackHost;
            runtime.CallbackHost = _answer;
        }
    }

    // The block family a launch-hook CALLBACK reactivates. The three codes and their families are
    // the original host's own literals, the way `cargozep1` is 800's
    // (docs/formats/anim-definitions/cutscenes.md). Any other code belongs further down the chain.
    private static string? LaunchHookFamily(int code) => code switch
    {
        801 => "bhatwarhawk",
        802 => "bhatbrigand",
        803 => "bhatgyro",
        _ => null,
    };

    // Answers one code from this place in the chain. Owning a code means answering it here even when the family is
    // spent. A declined code would fall through to a seam that never meant it.
    private bool Answer(int code, string? animName, string? rootName)
    {
        if (code == CodeRemoveWingman)
        {
            RemoveNamedWingman();
            return true;
        }

        if (LaunchHookFamily(code) is not { } family)
        {
            return _inner?.Invoke(code, animName, rootName) ?? false;
        }

        if (FirstDormantOf(family) is { } launched && _launch(launched))
        {
            Log.Info("core", $"campaign: CALLBACK {code} launched '{launched}' off the hook");
        }
        else
        {
            Log.Info("core", $"campaign: CALLBACK {code} has no deactivated '{family}_n' left to launch");
        }

        return true;
    }

    // Callback 968's whole body: the named wingman leaves the world unless she is already out of it. The original
    // makes the same test on her own out-of-flight byte before hiding her. The hide is the deactivate, not the
    // cutscene park, so an objective walk stops counting her from here.
    private void RemoveNamedWingman()
    {
        if (_commanded(RemovedWingman) is not { InPlay: true } rig)
        {
            Log.Info("core", $"campaign: CALLBACK {CodeRemoveWingman} leaves '{RemovedWingman}' alone: not in play");
            return;
        }

        rig.Inert = true;
        Log.Info("core", $"campaign: CALLBACK {CodeRemoveWingman} took '{RemovedWingman}' out of the world");
    }

    // The lowest-numbered member of the family still deactivated, so a hook called six times
    // launches _1 through _6 in order. Read off the block's own suffix rather than off the spawn
    // dictionary, whose enumeration order is not part of its contract.
    private string? FirstDormantOf(string family)
    {
        string? first = null;
        int lowest = int.MaxValue;
        foreach (var name in _blocks)
        {
            if (name.Length <= family.Length + 1
                || !name.StartsWith(family, StringComparison.OrdinalIgnoreCase)
                || name[family.Length] != '_'
                || !int.TryParse(name[(family.Length + 1)..], out int ordinal)
                || ordinal >= lowest
                || _commanded(name) is not { Inert: true })
            {
                continue;
            }

            lowest = ordinal;
            first = name;
        }

        return first;
    }
}
