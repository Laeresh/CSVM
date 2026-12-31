using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using CSVM.Session.Career;

namespace CSVM.Tests;

/// <summary>Reads changed tunes from text, so a what-if needs no edit of <see cref="CareerTunes"/>. The form is
/// <c>SellRate=0.5;UpgradeCosts=9000,22000;FeeBands=1500..2500,2500..4000</c>: a number, a true or false, a <c>min..max</c>
/// pair, or a comma list of them. A list keeps its length.</summary>
public static class TuneOverrides
{
    // The simulation flies no Legends act, and a career sets the rest from its options.
    private static readonly string[] Unsimulated =
    {
        nameof(CareerTunes.LegendsOn), nameof(CareerTunes.CaptainMortal), nameof(CareerTunes.HarshScales), nameof(CareerTunes.GenerousScales),
    };

    public static CareerTunes Apply(CareerTunes tunes, string? text) => Change(tunes with { }, text);

    /// <summary>The same for the economy plan's numbers.</summary>
    public static EconomyPlan Apply(EconomyPlan plan, string? text) => Change(plan with { }, text);

    private static T Change<T>(T changed, string? text)
        where T : class
    {
        foreach (string part in (text ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            string[] pair = part.Split('=', 2, StringSplitOptions.TrimEntries);
            var tune = pair.Length == 2 ? typeof(T).GetProperty(pair[0], BindingFlags.Public | BindingFlags.Instance) : null;
            if (tune?.SetMethod == null)
            {
                throw new ArgumentException($"'{part}' names no tune of {typeof(T).Name}; write Name=value");
            }

            if (Unsimulated.Contains(tune.Name))
            {
                throw new ArgumentException($"'{part}' changes nothing here: the simulation sets {tune.Name} itself");
            }

            tune.SetValue(changed, Read(tune.PropertyType, pair[1], tune.GetValue(changed), part));
        }

        return changed;
    }

    private static object Read(Type type, string value, object? old, string part)
    {
        if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(IReadOnlyList<>))
        {
            var element = type.GetGenericArguments()[0];
            string[] items = value.Split(',', StringSplitOptions.TrimEntries);
            if (items.Length != ((IEnumerable)old!).Cast<object>().Count())
            {
                throw new ArgumentException($"'{part}' changes the list's length");
            }

            var list = Array.CreateInstance(element, items.Length);
            for (int i = 0; i < items.Length; i++)
            {
                list.SetValue(Read(element, items[i], null, part), i);
            }

            return list;
        }

        if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(ValueTuple<,>))
        {
            string[] ends = value.Split("..");
            var of = type.GetGenericArguments();
            return ends.Length == 2 ? Activator.CreateInstance(type, Read(of[0], ends[0], null, part), Read(of[1], ends[1], null, part))!
                : throw new ArgumentException($"'{part}' needs min..max");
        }

        if (!type.IsPrimitive)
        {
            throw new ArgumentException($"'{part}' is a tune this cannot read; change it in CareerTunes");
        }

        try
        {
            return Convert.ChangeType(value, type, CultureInfo.InvariantCulture);
        }
        catch (Exception e) when (e is FormatException or OverflowException)
        {
            throw new ArgumentException($"'{part}' is no {type.Name}", e);
        }
    }
}
