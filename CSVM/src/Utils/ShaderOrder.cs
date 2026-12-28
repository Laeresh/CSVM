using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace CSVM.Utils;

/// <summary>
/// Finds a shader text that takes a derivative after a <c>discard</c>. A mip-mapped <c>texture()</c> takes one to pick
/// its level. A derivative is a difference between neighbouring pixels, and it is undefined once one of them is
/// discarded. NVIDIA and the software renderer hide the fault; on AMD the picture changes from render to render.
/// ⚠ Discard after the last such read, or take the derivative first and discard then.
/// Preprocessor branches are read as if all were compiled.
/// </summary>
public static class ShaderOrder
{
    private const RegexOptions Rules = RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture;

    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(2);
    private static readonly Regex Comments = new(@"//[^\n]*|/\*.*?\*/", Rules | RegexOptions.Singleline, Patience);
    private static readonly Regex Includes = new(@"^\s*#include\s+""(?<path>[^""]+)""", Rules | RegexOptions.Multiline, Patience);
    private static readonly Regex Samplers = new(@"\buniform\s+(\w+\s+)?sampler\w+\s+(?<name>\w+)\s*(:(?<hints>[^;]*))?;", Rules, Patience);
    private static readonly Regex Functions = new(@"\b\w+\s+(?<name>\w+)\s*\((?<args>[^(){};]*)\)\s*\{", Rules, Patience);
    private static readonly Regex Steps = new(@"\b(?<discard>discard)\b|\b(?<call>\w+)\s*\(", Rules, Patience);

    /// <summary>What <paramref name="code"/> reads by a derivative after its fragment stage has discarded, null when the
    /// order is right. An included file is read through <paramref name="include"/>, by its path.</summary>
    public static string? DerivativeAfterDiscard(string code, Func<string, string> include)
    {
        // The includes first: a path's own "//" would read as a comment.
        string text = Comments.Replace(Flatten(code, include, new HashSet<string>(StringComparer.Ordinal)), string.Empty);
        if (!text.Contains("discard", StringComparison.Ordinal))
            return null;
        // A sampler that names no filter takes the engine's default, which may read mip levels.
        var levels = Samplers.Matches(text).ToDictionary(m => m.Groups["name"].Value,
            m => m.Groups["hints"].Value is var hints && (hints.Contains("mipmap", StringComparison.Ordinal) || !hints.Contains("filter_", StringComparison.Ordinal)),
            StringComparer.Ordinal);
        var functions = new Dictionary<string, (string[] Args, string Body)>(StringComparer.Ordinal);
        foreach (Match m in Functions.Matches(text))
            functions.TryAdd(m.Groups["name"].Value, (Split(m.Groups["args"].Value), Braced(text, m.Index + m.Length)));

        bool discarded = false;
        string? Walk(string name, IReadOnlyDictionary<string, string> given, int depth)
        {
            if (depth > 32 || !functions.TryGetValue(name, out var function))
                return null;
            string Real(string sampler) => given.TryGetValue(sampler, out string? passed) ? passed : sampler;
            foreach (Match step in Steps.Matches(function.Body))
            {
                if (step.Groups["discard"].Success)
                {
                    discarded = true;
                    continue;
                }
                string call = step.Groups["call"].Value;
                string[] args = Split(Parenthesised(function.Body, step.Index + step.Length));
                if (discarded && (call.StartsWith("dFd", StringComparison.Ordinal) || call.StartsWith("fwidth", StringComparison.Ordinal)))
                    return $"{call}({string.Join(", ", args)}) in {name}()";
                if (discarded && (call is "texture" or "textureProj") && args.Length > 0 && levels.GetValueOrDefault(Real(args[0])))
                    return $"{call}({Real(args[0])}) in {name}()";
                var passes = new Dictionary<string, string>(StringComparer.Ordinal);
                if (functions.TryGetValue(call, out var called))
                {
                    for (int i = 0; i < Math.Min(args.Length, called.Args.Length); i++)
                        passes[called.Args[i].Split(' ', StringSplitOptions.RemoveEmptyEntries).LastOrDefault() ?? string.Empty] = Real(args[i]);
                }
                if (Walk(call, passes, depth + 1) is { } found)
                    return found;
            }
            return null;
        }

        var none = new Dictionary<string, string>(StringComparer.Ordinal);
        // The engine runs the light stage after the fragment stage, on the same pixels.
        return Walk("fragment", none, 0) ?? Walk("light", none, 0);
    }

    private static string Flatten(string code, Func<string, string> include, HashSet<string> seen) =>
        Includes.Replace(code,
            m => seen.Add(m.Groups["path"].Value) ? Flatten(include(m.Groups["path"].Value), include, seen) : string.Empty);

    private static string Braced(string text, int from) => Enclosed(text, from, '{', '}');

    private static string Parenthesised(string text, int from) => Enclosed(text, from, '(', ')');

    // The text from just past an opening bracket up to the one that closes it.
    private static string Enclosed(string text, int from, char open, char close)
    {
        int depth = 1, at = from;
        for (; at < text.Length; at++)
        {
            depth += text[at] == open ? 1 : text[at] == close ? -1 : 0;
            if (depth == 0)
                break;
        }
        return text[from..at];
    }

    // The arguments of a list, split at its own commas and not at those of a call inside it.
    private static string[] Split(string list)
    {
        var parts = new List<string>();
        int depth = 0, from = 0;
        for (int i = 0; i < list.Length; i++)
        {
            depth += list[i] is '(' or '[' ? 1 : list[i] is ')' or ']' ? -1 : 0;
            if (list[i] == ',' && depth == 0)
            {
                parts.Add(list[from..i].Trim());
                from = i + 1;
            }
        }
        parts.Add(list[from..].Trim());
        return parts.Where(p => p.Length > 0).ToArray();
    }
}
