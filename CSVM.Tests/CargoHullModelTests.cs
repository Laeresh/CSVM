using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using CSVM.Mech3;
using Xunit;

namespace CSVM.Tests;

/// <summary>The career's cargo hull (<c>cargo_hull.py</c>), read off its file without the engine.</summary>
[Trait("Tier", "Quick")]
public class CargoHullModelTests
{
    private const string Name = "cargo_hull";

    private static readonly string[] Layouts = { "nation", "corporation", "security", "pirate" };

    /// <summary>Every shipped faction resolves to three hull colours and a logo decal of the hangar's set.</summary>
    [Fact]
    public void EveryFactionHasAHullLivery()
    {
        var tables = CSVM.Flight.Hangar.HangarPaintTables.Default;
        Assert.Equal(19, CSVM.Session.Career.Factions.Shipped.All.Count(f => f.Kind != CSVM.Session.Career.FactionKind.Broker));
        foreach (var faction in CSVM.Session.Career.Factions.Shipped.All.Where(f => f.Kind != CSVM.Session.Career.FactionKind.Broker))
        {
            var livery = CSVM.Session.Career.CargoHull.Livery(faction, tables);
            Assert.True(livery is { Colours.Length: 3 }, faction.Id);
            Assert.InRange(livery!.Value.Logo, 0, CSVM.Flight.Hangar.HangarPaintTables.DecalCount - 1);
        }
    }

    /// <summary>A seed always gives the same fittings; over many seeds every crane flies and about one hull in four is decked.</summary>
    [Fact]
    public void ASeedPicksItsCraneAndDeck()
    {
        var drawn = Enumerable.Range(0, 400).Select(i => CSVM.Session.Career.CargoHull.Fittings((ulong)i)).ToList();
        Assert.Equal(drawn, Enumerable.Range(0, 400).Select(i => CSVM.Session.Career.CargoHull.Fittings((ulong)i)));
        foreach (string crane in new[] { "side", "trapeze", "stern" })
        {
            Assert.InRange(drawn.Count(d => d.Crane == crane), 100, 170);
        }

        Assert.InRange(drawn.Count(d => d.Deck), 70, 130);
        Assert.All(drawn, d => Assert.Equal(d.Deck, d.Tail == "fins_h"));
        Assert.Equal(7, drawn.Select(d => d.Tail).Distinct().Count());
    }

    /// <summary>The file holds every node the generator's docstring names.</summary>
    [Fact]
    public void TheFileHoldsEveryNamedPart()
    {
        var (nodes, _) = Gltf(Path.Combine(GeneratedModels.Folder, Name + ".glb.bin"));
        string[] wanted = new[] { "near0", "fins", "fins_flat", "fins_steep", "fins_long", "fins_swept", "fins_arc", "fins_h", "mid", "far", "mid_deck", "collision0", "debris0" }
            .Concat(Enumerable.Range(0, 5).SelectMany(i => new[] { $"envelope{i}", $"frame{i}" }))
            .Concat(from side in new[] { "l", "r" } from n in Enumerable.Range(1, 4) from part in new[] { string.Empty, "_prop", "_wreck", "_hub" }
                    select $"{side}eng{n}{part}")
            .Concat(from side in new[] { "l", "r" } from n in Enumerable.Range(1, 4) select $"col_{side}eng{n}")
            .Concat(Enumerable.Range(0, 4).SelectMany(i => new[] { $"turret{i}", $"turret{i}_wreck", $"gun{i}", $"turret{i}_at", $"gun{i}_at", $"firepoint{i}", $"col_turret{i}" }))
            .Concat(new[] { "crane_side", "crane_trapeze", "crane_stern", "deck", "hookpoint_side", "hookpoint_trapeze", "hookpoint_stern", "deckpoint" })
            .Concat(new[] { "col_crane_side", "col_crane_trapeze", "col_crane_stern", "col_deck" })
            .Concat(new[] { "logo_r", "logo_l", "logo_fin_r", "logo_fin_l", "logo_finh_r", "logo_finh_l" })
            .ToArray();
        foreach (string node in wanted)
        {
            Assert.Contains(node, nodes);
        }
    }

    /// <summary>The hull wears two atlases, each with its normal map beside it, and every layout's mask lies there too.</summary>
    [Fact]
    public void TheAtlasesAndMasksLieBesideTheFile()
    {
        var (_, materials) = Gltf(Path.Combine(GeneratedModels.Folder, Name + ".glb.bin"));
        foreach (string stem in new[] { Name, Name + "_fit" })
        {
            Assert.Contains(stem, materials);
            Assert.True(File.Exists(Path.Combine(GeneratedModels.Folder, stem + ".jpg.bin")), stem);
            Assert.True(File.Exists(Path.Combine(GeneratedModels.Folder, stem + "_n.jpg.bin")), stem);
        }
        Assert.Contains("logo", materials);
        foreach (string layout in Layouts)
        {
            Assert.True(File.Exists(Path.Combine(GeneratedModels.Folder, $"{Name}_mask_{layout}.jpg.bin")), layout);
        }
    }

    private static (string[] Nodes, string[] Materials) Gltf(string path)
    {
        byte[] bytes = File.ReadAllBytes(path);
        int length = BitConverter.ToInt32(bytes, 12);
        using var doc = JsonDocument.Parse(Encoding.UTF8.GetString(bytes, 20, length));
        string[] Names(string key) => doc.RootElement.TryGetProperty(key, out var a)
            ? a.EnumerateArray().Select(e => e.GetProperty("name").GetString() ?? string.Empty).ToArray() : Array.Empty<string>();
        return (Names("nodes"), Names("materials"));
    }
}
