using System.Collections.Generic;
using Godot;

namespace CSVM.Mech3.Vegetation;

/// <summary>One decoration kind as the canopy clumps read it, which <c>ClutterBuilder.KindExport</c> is.</summary>
public interface ICardKind
{
    /// <summary>The card's texture.</summary>
    string Texture { get; }

    /// <summary>The decoration model name the vegetation sidecar keys on.</summary>
    string Model { get; }

    /// <summary>The card's width in metres.</summary>
    float Width { get; }

    /// <summary>The card's height in metres.</summary>
    float Height { get; }

    /// <summary>Whether it is a building and no card.</summary>
    bool Solid { get; }

    /// <summary>Whether its stamps count as forest.</summary>
    bool Mass { get; }

    /// <summary>Where its Rich stamps stand, null for a kind the vegetation entry does not list.</summary>
    IReadOnlyList<Transform3D>? RichPlacements { get; }

    /// <summary>What draws its Rich stamps: the card's material and the near model's, each null where there is none.</summary>
    IReadOnlyList<Material?> RichMaterials { get; }
}
