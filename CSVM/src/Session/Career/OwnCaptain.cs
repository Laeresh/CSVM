using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Mech3;

namespace CSVM.Session.Career;

/// <summary>How a newspaper speaks of the captain. The save writes it by name.</summary>
public enum CaptainPronoun
{
    He,
    She,
    They,
}

/// <summary>The interview's questions, in the order the article prints them. The save writes them by name.</summary>
public enum CaptainQuestion
{
    From,
    Before,
    Left,

    /// <summary>How the paper sees the captain, which picks the headline too.</summary>
    Seen,

    /// <summary>The parting words, which give no stats and may be the player's own (<see cref="OwnCaptain.Words"/>).</summary>
    Words,
}

/// <summary>
/// The captain the player made: a name, a picture and the answers of an interview (<see cref="CaptainStory"/> prints them).
/// A career without one has the captain it rolled. The texts are the player's own, on one line and cut to their lengths
/// however they came, since a co-op host's save can hold any.
/// </summary>
public sealed record OwnCaptain
{
    /// <summary>The longest first name, call sign and surname in letters. A whole name then fits <see cref="ModPeople.MaxName"/>.</summary>
    public const int MaxFirst = 12, MaxCall = 10, MaxLast = 14;

    /// <summary>The longest parting words of the player's own, in letters.</summary>
    public const int MaxWords = 80;

    /// <summary>The size of an own picture in pixels, the shipped photos'.</summary>
    public const int PictureWidth = 384, PictureHeight = 464;

    // Deflate's stored blocks keep even noise under this.
    private const int MaxDeflated = (PictureWidth * PictureHeight) + 1024;

    private const int MaxKey = 20;

    /// <summary>A captain of these names. Throws where neither a first name nor a surname is left, for nobody can be called nothing.</summary>
    public OwnCaptain(string? first, string? call, string? last, CaptainPronoun pronoun)
    {
        (First, Call, Last) = (ModPeople.Plain(first, MaxFirst), ModPeople.Plain(call, MaxCall), ModPeople.Plain(last, MaxLast));
        Pronoun = pronoun;
        if (First.Length + Last.Length == 0)
        {
            throw new ArgumentException("a captain needs a first name or a surname");
        }
    }

    public string First { get; }

    /// <summary>The call sign, empty for none.</summary>
    public string Call { get; }

    public string Last { get; }

    public CaptainPronoun Pronoun { get; }

    /// <summary>The picked answers by their keys in <c>career_captain.json</c>. One the file lacks prints nothing.</summary>
    public IReadOnlyDictionary<CaptainQuestion, string> Answers { get; init; } = new Dictionary<CaptainQuestion, string>();

    /// <summary>The player's own parting words, in place of an answer's; null for none.</summary>
    public string? Words { get; init; }

    /// <summary>The stem of a shipped photo (<see cref="CrewFiles.PilotPhotos"/>), or null.</summary>
    public string? Photo { get; init; }

    /// <summary>The player's own picture, which stands before <see cref="Photo"/>: one byte of grey a pixel, deflated
    /// (<see cref="Pack"/>). ⚠ Never keep an image file here. A guest reads its host's, and no peer's bytes may reach a decoder.</summary>
    public byte[]? Picture { get; init; }

    /// <summary>The whole name as the crew's are written: Edna 'Bandit' Iverson.</summary>
    public string Name => string.Join(' ', new[] { First, Call.Length == 0 ? Call : $"'{Call}'", Last }.Where(p => p.Length > 0));

    /// <summary>The captain a career rolled, as the page first shows them. <paramref name="name"/> is a crew name, with or without a call sign.</summary>
    public static OwnCaptain Of(string name, CaptainPronoun pronoun)
    {
        ArgumentNullException.ThrowIfNull(name);
        int open = name.IndexOf(" '", StringComparison.Ordinal), close = name.IndexOf("' ", Math.Max(0, open + 2), StringComparison.Ordinal);
        int space = name.IndexOf(' ', StringComparison.Ordinal);
        return open >= 0 && close > open ? new OwnCaptain(name[..open], name[(open + 2)..close], name[(close + 2)..], pronoun)
            : space >= 0 ? new OwnCaptain(name[..space], null, name[(space + 1)..], pronoun)
            : new OwnCaptain(name, null, null, pronoun);
    }

    /// <summary>The picture whose pixels are <paramref name="greys"/>, row by row, as <see cref="Picture"/> keeps it.</summary>
    public static byte[] Pack(byte[] greys)
    {
        ArgumentNullException.ThrowIfNull(greys);
        return greys.Length == PictureWidth * PictureHeight ? DecalPixels.Squeeze(greys) : throw new ArgumentException($"a picture is {PictureWidth}x{PictureHeight}", nameof(greys));
    }

    /// <summary>The pixels of <paramref name="picture"/>, or null unless it holds exactly one picture.</summary>
    public static byte[]? Unpack(byte[]? picture)
    {
        var greys = new byte[PictureWidth * PictureHeight];
        return picture is { Length: > 0 and <= MaxDeflated } && DecalPixels.Fill(picture, greys) ? greys : null;
    }

    /// <summary>A saved picture's text, or null for one too long or no picture. The length is checked before anything is decoded.</summary>
    internal static byte[]? PictureOf(string? text)
    {
        if (string.IsNullOrEmpty(text) || text.Length > (MaxDeflated + 2) / 3 * 4)
        {
            return null;
        }

        var bytes = new byte[(text.Length / 4 * 3) + 3];
        return Convert.TryFromBase64String(text, bytes, out int length) && Unpack(bytes[..length]) != null ? bytes[..length] : null;
    }

    /// <summary><paramref name="key"/> as an answer's key may be, however long a save's text is.</summary>
    internal static string KeyOf(string? key) => ModPeople.Plain(key, MaxKey);
}
