using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using CSVM.Effects;
using CSVM.Mech3;
using CSVM.Mech3.City;
using CSVM.Session.World;
using CSVM.Utils;
using Godot;

namespace CSVM.Testing;

/// <summary>Every shader generator's texts held to <see cref="ShaderOrder"/>, without a world to draw them.</summary>
internal static class ShaderOrderSuites
{
    // Past this many switches a generator is asked with up to three of them turned from the plain text.
    private const int EverySwitch = 7;

    [Suite("shader-discard-order",
        "no shader a generator writes takes a derivative or a mip-mapped read after it discards, nor has the engine take "
        + "one for its coverage edge, under either graphics mode, shadowed or not: found by calling every static text generator in the assembly over its switches, "
        + "and the fade copy, the burning canvas and the driven car made off each text")]
    internal static void DiscardOrder(TestContext ctx)
    {
        bool enhanced = GraphicsMode.Enhanced;
        string shadows = ShadowQualitySetting.Word;
        var texts = new Dictionary<string, string>(StringComparer.Ordinal);
        var unasked = new List<string>();
        const BindingFlags Any = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        try
        {
            foreach (var type in typeof(ShaderOrder).Assembly.GetTypes().Where(t => !t.ContainsGenericParameters && t.Namespace != typeof(ShaderOrderSuites).Namespace))
            {
                foreach (var field in type.GetFields(Any).Where(f => f.FieldType == typeof(string) && f.Name.Contains("Shader", StringComparison.Ordinal)))
                    Take($"{type.Name}.{field.Name}", field.GetValue(null) as string);
                foreach (var method in type.GetMethods(Any).Where(m => m.ReturnType == typeof(string) && !m.ContainsGenericParameters
                    && (m.Name.EndsWith("Code", StringComparison.Ordinal) || m.Name.EndsWith("Shader", StringComparison.Ordinal))))
                {
                    if (Asks(method) is not { } asks)
                    {
                        unasked.Add($"{type.Name}.{method.Name}");
                        continue;
                    }
                    foreach (var (mode, word) in new[] { (false, ShadowQualitySetting.Off), (true, ShadowQualitySetting.Off), (true, ShadowQualitySetting.High) })
                    {
                        GraphicsMode.Set(mode);
                        ShadowQualitySetting.Resolve(word, null, null);
                        foreach (object?[] ask in asks)
                            Take($"{type.Name}.{method.Name}", method.Invoke(null, ask) as string);
                    }
                }
            }
        }
        finally
        {
            GraphicsMode.Set(enhanced);
            ShadowQualitySetting.Resolve(shadows, null, null);
        }

        // The texts a runtime edits out of a finished one.
        foreach (var (text, by) in texts.ToList())
        {
            Take($"{by} faded", ShaderTwins.FadeCode(text));
            Take($"{by} burning", ZeppelinRigger.BurningCode(text));
            Take($"{by} driven", CityTraffic.DrivingCode(text, paint: false));
        }

        var discarding = texts.Where(t => t.Key.Contains("discard", StringComparison.Ordinal) || t.Key.Contains("ALPHA_SCISSOR_THRESHOLD", StringComparison.Ordinal)).ToList();
        var broken = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var (text, by) in discarding)
        {
            if (ShaderOrder.DerivativeAfterDiscard(text, FileAccess.GetFileAsString) is { } found)
                broken.TryAdd(by, found);
        }
        foreach (var (by, found) in broken)
            ctx.Check(false, $"{by} discards a pixel before it reads {found}");
        var writers = discarding.Select(t => t.Value).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
        ctx.Note($"{texts.Count} texts, {discarding.Count} of them discarding, by {string.Join(", ", writers)}; not asked: {string.Join(", ", unasked)}");
        ctx.Check(writers.Contains("SceneShaders.BiasShaderCode") && writers.Contains("ClutterBuilder.ShaderCode") && writers.Contains("OceanShader.Code"),
            $"the world, clutter and ocean generators were asked for a text that discards");
        ctx.Check(discarding.Any(t => t.Value.EndsWith(" faded", StringComparison.Ordinal) && t.Key.Contains(CutoutCoverage.Discard, StringComparison.Ordinal)),
            $"a covered cutout was asked for its fade copy");

        void Take(string by, string? text)
        {
            if (text != null && text.Contains("void fragment()", StringComparison.Ordinal))
                texts.TryAdd(text, by);
        }
    }

    // The argument lists to call a generator with, or null when it takes something no list here can stand for.
    internal static List<object?[]>? Asks(MethodInfo method)
    {
        var parameters = method.GetParameters();
        var choices = parameters.Select(p => p.ParameterType == typeof(bool) ? new object?[] { false, true }
            : p.ParameterType.IsEnum ? Enum.GetValues(p.ParameterType).Cast<object?>().ToArray()
            : p.ParameterType == typeof(SeaState) ? new object?[] { SeaState.Default, SeaState.Default with { SurfWash = 1f, SurfLines = 1f } }
            : p.ParameterType == typeof(int) ? new object?[] { 0 }
            : null).ToArray();
        if (choices.Any(c => c == null))
            return null;
        var asks = new List<object?[]> { choices.Select(c => c![0]).ToArray() };
        for (int i = 0; i < choices.Length; i++)
        {
            // Every combination of a short list; of a long one, up to three switches turned.
            var from = choices.Length <= EverySwitch ? asks.ToList() : asks.Where(a => a.Where((v, k) => !Equals(v, choices[k]![0])).Count() < 3).ToList();
            foreach (object? choice in choices[i]!.Skip(1))
            {
                asks.AddRange(from.Select(a =>
                {
                    var turned = (object?[])a.Clone();
                    turned[i] = choice;
                    return turned;
                }));
            }
        }
        return asks;
    }
}
