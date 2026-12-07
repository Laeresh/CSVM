using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using CSVM.Flight.Hangar;
using CSVM.Flight.Weapons;
using CSVM.Mech3;
using CSVM.Spec;

namespace CSVM.Session.Career;

/// <summary>
/// A scenario's test flight with no career behind it (PLAN-career-scenarios C21): the flight check's seats and the launch.
/// Every seat flies a loan (<see cref="SortieOrder.Loan"/>). A fixed plane is the scenario's; an open seat takes the player's
/// pick of any stock plane or installed plane mod. The captain is the player and each wingman an unnamed AI pilot. The launch carries
/// no contract of any career, so nothing it flies is paid, charged or saved.
/// </summary>
public static class ScenarioTestFlight
{
    /// <summary>The threat the test flight's contract carries. It only sizes the generator's enemies, which a scenario with
    /// flights replaces; the fee is never paid.</summary>
    public const int Threat = 1;

    /// <summary>An open seat's first pick where the scenario fixes no captain's plane: a common fighter.</summary>
    public const string OpenSeatPlane = "Fury";

    /// <summary>The planes an open seat may take: each stock plane by its Instant Action name, then each plane mod's id.</summary>
    public static IReadOnlyList<string> Planes(ModPlanes mods)
    {
        ArgumentNullException.ThrowIfNull(mods);
        return Mech3.InstantAction.Airframes.Select(a => a.Name).Concat(mods.Planes.Select(m => m.Id)).ToList();
    }

    /// <summary>The flight check's first picks, seat 0 the captain's: the scenario's plane where it fixes one, else
    /// the captain's fixed plane, else <see cref="OpenSeatPlane"/>.</summary>
    public static IReadOnlyList<string> Picks(Scenario scenario, ModPlanes mods)
    {
        ArgumentNullException.ThrowIfNull(scenario);
        ArgumentNullException.ThrowIfNull(mods);
        string open = scenario.CaptainPlane ?? OpenSeatPlane;
        return Fixed(scenario).Select(p => p ?? open).ToList();
    }

    /// <summary>Each seat's fixed plane, seat 0 the captain's, null where the player picks.</summary>
    public static IReadOnlyList<string?> Fixed(Scenario scenario)
    {
        ArgumentNullException.ThrowIfNull(scenario);
        return scenario.WingmanSeats.Prepend(scenario.CaptainPlane).ToList();
    }

    /// <summary>The career launch of <paramref name="scenario"/> over <paramref name="cli"/>, seat n on loan in its fixed plane,
    /// else <paramref name="planes"/>[n]. The world is the scenario's: a chapter, or a biome over its borrowed chapter at the
    /// scenario's seed. The scenario rides in <see cref="CareerSortieSpec.ScenarioText"/> as its file's text, which
    /// <see cref="CareerDirector"/> reads back. Null with <paramref name="refusal"/> for a wrong seat count or a plane that
    /// is neither stock nor installed.</summary>
    public static SessionSpec? SpecOf(SessionSpec cli, Scenario scenario, IReadOnlyList<string> planes, StockLoadouts? stock, out string? refusal)
    {
        ArgumentNullException.ThrowIfNull(cli);
        ArgumentNullException.ThrowIfNull(planes);
        var seats = Fixed(scenario);
        refusal = planes.Count != seats.Count ? $"This scenario flies {seats.Count} seats" : null;
        if (refusal != null)
        {
            return null;
        }

        var builds = new List<CustomPlaneDef>();
        for (int i = 0; i < seats.Count; i++)
        {
            string plane = seats[i] ?? planes[i];
            if (SortieOrder.Loan(plane, stock) is not { } build)
            {
                refusal = $"No plane {plane}";
                return null;
            }

            builds.Add(build);
        }

        string text = scenario.Write();
        var biome = BiomeProfile.Named(scenario.Map);
        var unworn = new int[Enum.GetValues<ArmourZone>().Length];
        var sortie = new CareerSortieSpec((int)scenario.Job, Threat, SeedOf(text), scenario.WingmanSeats.Count,
            Seats: builds.Select((b, i) => new CareerSeatSpec(SortieOrder.LoanPlane(i), b, unworn, 0, null)).ToList(),
            Generated: biome != null ? new GeneratedStage(scenario.Map, scenario.Seed ?? 0, false) : null, ScenarioText: text);
        return SessionSpec.FromCareer(cli, biome?.Chapter ?? scenario.Map, sortie, new[] { StockAirframes.Node(builds[0].Airframe) },
            new LoadoutChoice?[] { null }, new CustomPlaneDef?[] { builds[0] });
    }

    // The contract's seed, from the scenario's own text: a generated placement lands where it did on the last flight of the same file.
    private static ulong SeedOf(string text) => BitConverter.ToUInt64(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
}
