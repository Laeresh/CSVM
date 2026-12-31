using System;

namespace CSVM.Session.Career;

/// <summary>A trip's days and fuel, and why it is refused (null when it can go). A trip taken also
/// says whether raiders ambushed it, leaving a base defence pending.</summary>
public readonly record struct Trip(int Days, int Fuel, string? Refusal, bool Ambush = false);

/// <summary>
/// Travel's arithmetic between two ports, engine-free: the great-circle distance, the days before
/// any factor, and the ambush roll. <see cref="CareerState.Travel"/> prices and takes the trip. Every
/// number but the earth's radius is a <see cref="CareerTunes"/> value.
/// </summary>
internal static class CareerTravel
{
    /// <summary>The sphere the distance is measured on, the earth's mean radius.</summary>
    public const double EarthRadiusKm = 6371;

    /// <summary>The great-circle distance between two ports in km, by the haversine formula.</summary>
    public static double Km(Port from, Port to)
    {
        const double rad = Math.PI / 180;
        double dLat = (to.Lat - from.Lat) * rad;
        double dLon = (to.Lon - from.Lon) * rad;
        double h = Math.Pow(Math.Sin(dLat / 2), 2) + (Math.Cos(from.Lat * rad) * Math.Cos(to.Lat * rad) * Math.Pow(Math.Sin(dLon / 2), 2));
        return 2 * EarthRadiusKm * Math.Asin(Math.Min(1, Math.Sqrt(h)));
    }

    /// <summary>A trip's days before any factor: the km over the tunes' km a day, rounded up and clamped
    /// to their band (zeppelin-travel decision 7).</summary>
    public static int BaseDays(double km, CareerTunes tunes) =>
        Math.Clamp((int)Math.Ceiling(km / tunes.Travel.KmPerTravelDay), tunes.Travel.TravelDays.Min, tunes.Travel.TravelDays.Max);

    /// <summary>The ambush chance of a trip to a region of <paramref name="threatFloor"/>. It is the
    /// tunes' base, their step per floor point above 1 and their share per hostile gang. The navigator's cut comes off, never below 0.</summary>
    public static double AmbushChance(int threatFloor, double navigatorCut, CareerTunes tunes, int hostileGangs = 0) =>
        Math.Max(0, tunes.Travel.AmbushChance + (tunes.Travel.AmbushChancePerThreatFloor * (threatFloor - 1)) + (tunes.Travel.AmbushChancePerHostileGang * hostileGangs) - navigatorCut);

    /// <summary>Whether raiders ambush a trip leaving on <paramref name="day"/> for <paramref name="to"/>,
    /// on the destination's own <c>ambush-</c> stream. One trip leaves a day, so the day keys the trip.</summary>
    public static bool Ambushed(ulong seed, int day, Port to, double chance) =>
        CareerDice.For(seed, "ambush-" + to.Id, day).Unit(0) < chance;

    /// <summary>Whether a trip crosses open water, so its ambush is flown at sea (C21): one end is in Hawaii. Every Hawaii
    /// port is an island, the mainland lies some 4000 km off, and Kapuai and Waimea lie about 1000 km of sea apart.</summary>
    public static bool Crossing(Port from, Port to) => from.Region == CareerRegion.Hawaii || to.Region == CareerRegion.Hawaii;
}
