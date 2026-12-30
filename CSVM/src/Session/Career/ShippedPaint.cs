using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using CSVM.Flight.Hangar;
using CSVM.Mech3.Paint;
using CSVM.Utils;

namespace CSVM.Session.Career;

/// <summary>
/// Puts a paint job of the developer's into the data the game ships and gives it to a faction, in a source checkout alone.
/// The job goes to <see cref="Jobs"/> as <see cref="PaintJobFile.ToShip"/> leaves it, and the faction's <c>paint</c> in
/// <see cref="FactionsFile"/> names it. No other byte of that file changes.
/// ⚠ Both are committed, so a job that shows an original skin is refused (<see cref="ShippedPaintCheck"/>).
/// Tests: CSVM.Tests/ShippedPaintTests.cs.
/// </summary>
public sealed class ShippedPaint(string root)
{
    private static readonly JsonSerializerOptions Json = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>Gets the original's patterns as the pattern archive spells them.</summary>
    public static IReadOnlyList<string> Originals { get; } = CustomPlaneBuild.Patterns.Select(p => p.ToUpperInvariant()).ToList();

    /// <summary>Gets the shipped jobs' folder, <see cref="PaintJobs.ShippedFolder"/> on disk.</summary>
    public string Jobs { get; } = Path.Combine(root, "CSVM", "data", "paint_jobs");

    /// <summary>Gets the faction table, <see cref="Factions.DefaultPath"/> on disk.</summary>
    public string FactionsFile { get; } = Path.Combine(root, "CSVM", "data", "career_factions.json");

    /// <summary>Gets the folder of the faction page's pictures. ⚠ They show the original's shading, so it is one git ignores.</summary>
    public string Pictures { get; } = Path.Combine(root, ".scratch", "paint-previews");

    /// <summary>The source checkout at <paramref name="root"/>, or null where that is none: an installed game, or a copy of the
    /// source that git does not know.</summary>
    public static ShippedPaint? In(string root) =>
        new ShippedPaint(root) is var here && File.Exists(here.FactionsFile) && PaintExport.InGitTree(root) ? here : null;

    /// <summary>The id job <paramref name="id"/> ships under, as a shipped job of that id already spells it.</summary>
    public string IdFor(string id)
    {
        string safe = PaintJobStore.SafeName(id);
        return Ships(safe) ?? safe;
    }

    /// <summary>The name of the shipped job's folder for <paramref name="id"/>, or null where the game ships none.</summary>
    public string? Ships(string id) => !Directory.Exists(Jobs) ? null
        : Directory.GetDirectories(Jobs).Select(Path.GetFileName).FirstOrDefault(n => string.Equals(n, PaintJobStore.SafeName(id), StringComparison.OrdinalIgnoreCase));

    /// <summary>Ships <paramref name="job"/> and has <paramref name="faction"/> wear it in the job's colours and decals. Answers
    /// the id it ships under. <paramref name="patterns"/> answers as for <see cref="PaintJobSkins.Skin"/>. Throws
    /// <see cref="InvalidDataException"/> for a job or a table it refuses, with neither changed.</summary>
    public string Assign(string id, PaintJob job, string faction, Func<string, string, PaintBitmap?> patterns)
    {
        string ships = IdFor(id);
        if (FactionPaint.IsPattern(ships))
        {
            throw new InvalidDataException(Lines.Format("paint.pattern_name", ships));
        }

        if (ShippedPaintCheck.OriginalPicture(job, Originals, patterns) is { } where)
        {
            throw new InvalidDataException(Lines.Format("paint.shows_original", where));
        }

        byte[] table = File.ReadAllBytes(FactionsFile);
        var worn = Factions.Parse(new UTF8Encoding(false).GetString(WithoutMark(table))).Of(faction)?.Paint;
        byte[] changed = WithPaint(table, faction, new FactionPaint
        {
            Pattern = ships,
            Colors = job.Colors.Select(c => Array.ConvertAll(c, v => (int)v)).ToList(),
            Decals = job.Decals?.ToList() ?? worn?.Decals ?? Enumerable.Repeat(FactionPaint.NoDecal, 3).ToList(),
            Pictures = worn?.Pictures,
            AceOwnPaint = worn?.AceOwnPaint == true,
            AceOwnDecals = worn?.AceOwnDecals == true,
        });

        // The job first: until the table names it, nothing looks for it.
        PaintJobFile.SaveShipped(PaintJobFile.ToShip(job), Path.Combine(Jobs, ships));
        AtomicFile.WriteAllBytes(FactionsFile, changed);
        return ships;
    }

    /// <summary>The faction table with <paramref name="faction"/>'s <c>paint</c> replaced, or added at the end of its row. Every
    /// other byte stays, line ends included. The text is the one <c>scripts/livery-editor.html</c> writes.</summary>
    internal static byte[] WithPaint(byte[] table, string faction, FactionPaint paint)
    {
        int mark = table.Length - WithoutMark(table).Length;
        var (from, to, replaces) = PaintOf(table.AsSpan(mark), faction);
        string value = Text(paint);
        string put = replaces ? value : $",{(table.AsSpan().IndexOf("\r\n"u8) >= 0 ? "\r\n" : "\n")}      \"paint\": {value}";
        return [.. table.AsSpan(0, mark + from), .. Encoding.UTF8.GetBytes(put), .. table.AsSpan(mark + to)];
    }

    // Where the faction's paint stands in the text, or the end of its last field where it has none.
    private static (int From, int To, bool Replaces) PaintOf(ReadOnlySpan<byte> table, string faction)
    {
        try
        {
            var reader = new Utf8JsonReader(table);
            bool rows = false;
            string? id = null;
            (int From, int To)? paint = null;
            int end = 0;
            while (reader.Read())
            {
                if (reader.CurrentDepth == 1 && reader.TokenType == JsonTokenType.PropertyName)
                {
                    rows = reader.ValueTextEquals("factions");
                }
                else if (rows && reader.CurrentDepth == 2 && reader.TokenType == JsonTokenType.StartObject)
                {
                    (id, paint) = (null, null);
                }
                else if (rows && reader.CurrentDepth == 3 && reader.TokenType == JsonTokenType.PropertyName)
                {
                    string name = reader.GetString()!;
                    reader.Read();
                    int start = (int)reader.TokenStartIndex;
                    id = name == "id" && reader.TokenType == JsonTokenType.String ? reader.GetString() : id;
                    reader.Skip();
                    end = (int)reader.BytesConsumed;
                    paint = name == "paint" ? (start, end) : paint;
                }
                else if (rows && reader.CurrentDepth == 2 && reader.TokenType == JsonTokenType.EndObject && id == faction)
                {
                    return paint is { } at ? (at.From, at.To, true) : (end, end, false);
                }
            }
        }
        catch (JsonException e)
        {
            throw new InvalidDataException($"the faction table is not readable: {e.Message}", e);
        }

        throw new InvalidDataException($"there is no faction {faction}");
    }

    private static string Text(FactionPaint paint)
    {
        static string List<T>(IEnumerable<T> values, Func<T, string> text) => $"[{string.Join(", ", values.Select(text))}]";
        var fields = new List<string>
        {
            $"\"pattern\": {JsonSerializer.Serialize(paint.Pattern, Json)}",
            $"\"colors\": {List(paint.Colors, c => List(c, v => JsonSerializer.Serialize(v)))}",
            $"\"decals\": {List(paint.Decals, d => JsonSerializer.Serialize(d))}",
        };
        if (paint.Pictures != null)
        {
            fields.Add($"\"pictures\": {List(paint.Pictures, p => JsonSerializer.Serialize(p, Json))}");
        }

        if (paint.AceOwnPaint)
        {
            fields.Add("\"aceOwnPaint\": true");
        }

        if (paint.AceOwnDecals)
        {
            fields.Add("\"aceOwnDecals\": true");
        }

        return $"{{ {string.Join(", ", fields)} }}";
    }

    private static ReadOnlySpan<byte> WithoutMark(ReadOnlySpan<byte> text) => text.StartsWith("\uFEFF"u8) ? text[3..] : text;
}
