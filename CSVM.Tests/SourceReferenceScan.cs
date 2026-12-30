using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace CSVM.Tests;

/// <summary>
/// Reads the game's source as text and lists every type a file names in front of a dot. That is how a
/// <c>const</c> or an enum member is read, and the compiler inlines both, out of
/// <see cref="AssemblyDependencyScan"/>'s sight. A name resolves as the compiler does it: the
/// enclosing types, the file's namespace outward, then its using directives. The scan relies on the
/// format gate, since a line's indentation tells which type encloses it.
/// ⚠ A name read bare through a <c>using static</c> stays invisible; <see cref="StaticUsings"/>
/// lists those directives. A dotted name in a string, and a member that shares a type's name, read
/// as that type.
/// </summary>
public static class SourceReferenceScan
{
    private const RegexOptions Options = RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.Multiline;

    // SA1400 puts a modifier on every type, which is what tells one from a shader's struct in a raw string.
    private static readonly Regex TypeDeclaration = new(
        @"^( *)(?:(?:public|internal|private|protected|file|static|sealed|abstract|partial|readonly|ref|unsafe)\s+)+"
        + @"(?:(?:record\s+)?(?:class|struct)|record|interface|enum|delegate\s+[\w.<>?\[\], ]+?)\s+(\w+)\s*[<({:;\r\n]", Options);

    private static readonly Regex NamespaceLine = new(@"^namespace\s+([\w.]+)", Options);
    private static readonly Regex UsingLine = new(@"^using\s+(static\s+)?(?:(\w+)\s*=\s*)?(?:global::)?([\w.]+)\s*;", Options);

    // A comment runs from its slashes to the line's end; the colon keeps a URL in a string whole.
    private static readonly Regex Comment = new(@"(?<!:)//.*$", Options);
    private static readonly Regex DottedName = new(
        @"(?<![\w.@])[A-Z]\w*(?:<[\w\s,.<>?\[\]]*>)?(?:\s*\.\s*[A-Za-z_]\w*(?:<[\w\s,.<>?\[\]]*>(?=\s*\.))?)+", Options);

    private static readonly Regex TypeArguments = new("<.*>", Options | RegexOptions.Singleline);

    /// <summary>Every "type -&gt; named type" pair of <paramref name="files"/>, both ends folded to
    /// the outermost type, with the first place that names it. A pair within one type is left out.</summary>
    public static IReadOnlyList<(string From, string To, string Place)> References(IReadOnlyList<(string Path, string Text)> files)
    {
        var sources = files.AsParallel().AsOrdered().Select(f => new Source(f.Path, f.Text)).ToList();
        var types = sources.SelectMany(s => s.Types).Select(t => t.FullName).ToHashSet(StringComparer.Ordinal);
        return sources.AsParallel().AsOrdered()
            .SelectMany(s => s.Names(types))
            .ToList()
            .DistinctBy(r => (r.From, r.To))
            .ToList();
    }

    /// <summary>Every <c>using static</c> of a CSVM type: the file's namespace, the type and the place.</summary>
    public static IReadOnlyList<(string Namespace, string Type, string Place)> StaticUsings(IReadOnlyList<(string Path, string Text)> files) =>
        files.Select(f => new Source(f.Path, f.Text))
            .SelectMany(s => s.StaticUsings.Select(u => (s.Namespace, u.Type, u.Place)))
            .Where(u => u.Type.StartsWith("CSVM.", StringComparison.Ordinal))
            .ToList();

    /// <summary>The C# files under <paramref name="root"/>, their paths relative to it. Throws when
    /// there is none: a scan over nothing proves nothing and must not pass.</summary>
    public static IReadOnlyList<(string Path, string Text)> Read(string root)
    {
        var files = Directory.GetFiles(root, "*.cs", SearchOption.AllDirectories)
            .OrderBy(f => f, StringComparer.Ordinal)
            .Select(f => (Path.GetRelativePath(root, f).Replace('\\', '/'), File.ReadAllText(f)))
            .ToList();
        return files.Count > 0 ? files : throw new InvalidOperationException($"No C# source under {root}; the scan checked nothing.");
    }

    private sealed class Source
    {
        private readonly string _path;
        private readonly string _text;
        private readonly List<string> _usings = new();
        private readonly Dictionary<string, string> _aliases = new(StringComparer.Ordinal);

        public Source(string path, string text)
        {
            _path = path;
            _text = Comment.Replace(text, string.Empty);
            Namespace = NamespaceLine.Match(_text).Groups[1].Value;
            foreach (Match line in UsingLine.Matches(_text))
            {
                string name = line.Groups[3].Value;
                if (line.Groups[1].Success)
                {
                    StaticUsings.Add((name, PlaceOf(line.Index)));
                }
                else if (line.Groups[2].Success)
                {
                    _aliases[line.Groups[2].Value] = name;
                }
                else
                {
                    _usings.Add(name);
                }
            }

            var open = new Stack<(int Indent, string FullName)>();
            foreach (Match declaration in TypeDeclaration.Matches(_text))
            {
                int indent = declaration.Groups[1].Length;
                while (open.Count > 0 && open.Peek().Indent >= indent)
                {
                    open.Pop();
                }

                bool outermost = open.Count == 0;
                string outer = outermost ? Namespace : open.Peek().FullName;
                open.Push((indent, $"{outer}.{declaration.Groups[2].Value}"));
                Types.Add((declaration.Index, outermost, open.Peek().FullName));
            }
        }

        public string Namespace { get; }

        public List<(int At, bool Outermost, string FullName)> Types { get; } = new();

        public List<(string Type, string Place)> StaticUsings { get; } = new();

        public IEnumerable<(string From, string To, string Place)> Names(HashSet<string> types)
        {
            int next = 0;
            string? owner = null;
            foreach (Match name in DottedName.Matches(_text))
            {
                for (; next < Types.Count && Types[next].At <= name.Index; next++)
                {
                    owner = Types[next].Outermost ? Types[next].FullName : owner;
                }

                if (owner != null && Resolve(name.Value, owner, types) is { } type && Outermost(type, types) is var to && to != owner)
                {
                    yield return (owner, to, PlaceOf(name.Index));
                }
            }
        }

        private static string Outermost(string type, HashSet<string> types)
        {
            for (int dot = type.LastIndexOf('.'); dot > 0 && types.Contains(type[..dot]); dot = type.LastIndexOf('.'))
            {
                type = type[..dot];
            }

            return type;
        }

        // The type the front of a dotted name stands for, or null where it is a member, a local or
        // a type from outside. Its last part is never tried: a name no dot follows is in the metadata.
        private string? Resolve(string name, string owner, HashSet<string> types)
        {
            string[] parts = TypeArguments.Replace(name, string.Empty).Split('.', StringSplitOptions.TrimEntries);
            for (string scope = owner; ; scope = scope.Contains('.') ? scope[..scope.LastIndexOf('.')] : string.Empty)
            {
                if (In(scope) is { } found)
                {
                    return found;
                }

                if (scope.Length == 0)
                {
                    break;
                }
            }

            return _aliases.TryGetValue(parts[0], out string? aliased) && types.Contains(aliased)
                ? aliased
                : _usings.Select(In).FirstOrDefault(t => t != null);

            string? In(string scope)
            {
                string candidate = scope;
                for (int i = 0; i < parts.Length - 1; i++)
                {
                    candidate = candidate.Length == 0 ? parts[i] : $"{candidate}.{parts[i]}";
                    if (types.Contains(candidate))
                    {
                        return candidate;
                    }
                }

                return null;
            }
        }

        private string PlaceOf(int index) => $"{_path}:{_text.AsSpan(0, index).Count('\n') + 1}";
    }
}
