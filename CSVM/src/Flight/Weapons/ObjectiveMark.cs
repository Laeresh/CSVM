namespace CSVM.Flight.Weapons;

/// <summary>A mission's objective marker as one aircraft carries it, off the roster block's <c>aiv</c> slots. While
/// it <paramref name="Stands"/> (slot 37, the original's entity <c>+0x4d</c>), the aircraft sorts ahead of every
/// enemy on the Enemy cycle. The <paramref name="TypeLabel"/> (slot 38, "Bomber") and the <paramref name="Category"/>
/// (slot 39, "Follow") are the resolved halves of its line 1, null where none is authored. The message id
/// <paramref name="CategoryId"/> colours the marker. ⚠ The labels outlive a retired marker.</summary>
public readonly record struct ObjectiveMark(bool Stands, string? TypeLabel, string? Category, CategoryId CategoryId);
