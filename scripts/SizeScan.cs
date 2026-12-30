// The reader behind CheckSizeCaps.ps1, which compiles it at run time: how many lines each type and
// method of a C# file has. It reads the text and takes the nesting from the indentation, which the
// format gate holds. Windows PowerShell compiles it, so it is written in C# 5.
using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;

public sealed class CsvmSize
{
    public string Name;
    public string Place;
    public int Lines;
}

public static class CsvmSizeScan
{
    private static readonly Regex TypeHeader = new Regex(
        @"^(?:(?:public|internal|private|protected|file|static|sealed|abstract|partial|readonly|ref|unsafe|new)\s+)*"
        + @"(?:class|struct|interface|enum|record(?:\s+(?:class|struct))?)\s+(\w+)");

    // A method's bracket follows its name or its type parameters, a tuple's follows a space or a "<".
    private static readonly Regex MethodHeader = new Regex(@"^(?!.*\bdelegate\b)[^={;]*?(\w+)(?:<[\w\s,]+>)?\(");

    private static readonly char[] HeaderEnd = { '=', '{', ';' };

    // Types by namespace and name, so the parts of a partial one add up; methods one by one.
    public static void Read(string text, string file, IDictionary<string, CsvmSize> types, IList<CsvmSize> methods)
    {
        List<Line> lines = Split(text.Replace("\r\n", "\n"));
        int[] counted = new int[lines.Count + 1];
        for (int i = 0; i < lines.Count; i++)
        {
            counted[i + 1] = counted[i] + (lines[i].InString ? 0 : 1);
        }

        string space = string.Empty;
        var open = new List<Item>();
        Action close = delegate
        {
            Item item = open[open.Count - 1];
            open.RemoveAt(open.Count - 1);
            Item outer = open.Find(delegate(Item o) { return o.Type != null; });
            var size = new CsvmSize { Place = file + ":" + (item.Start + 1), Lines = counted[item.Last + 1] - counted[item.Start] };
            if (item.Method != null && outer != null)
            {
                size.Name = outer.Type + "." + item.Method;
                methods.Add(size);
            }
            else if (item.Type != null && outer == null)
            {
                size.Name = item.Type;
                CsvmSize part;
                if (types.TryGetValue(space + "." + item.Type, out part))
                {
                    part.Lines += size.Lines;
                }
                else
                {
                    types[space + "." + item.Type] = size;
                }
            }
        };

        for (int i = 0; i < lines.Count; i++)
        {
            Line line = lines[i];
            if (!line.InString && line.Code.Length == 0)
            {
                continue;
            }

            char first = line.InString ? '\0' : line.Code[0];
            while (!line.InString && open.Count > 0 && !Continues(open[open.Count - 1], line, first))
            {
                close();
            }

            foreach (Item o in open)
            {
                o.Last = i;
            }

            if (line.InString)
            {
                continue;
            }

            Item current = open.Count > 0 ? open[open.Count - 1] : null;
            if (current != null && line.Indent == current.Indent && first == '}')
            {
                close();
                continue;
            }

            if (current == null || (current.Holds && line.Indent > current.Indent))
            {
                current = new Item { Indent = line.Indent, Start = i, Last = i };
                open.Add(current);
            }

            // An attribute that runs over several lines has its end further in.
            bool inAttribute = current.Header.Length == 0 && line.Indent > current.Indent;
            if (inAttribute || current.Header.IndexOfAny(HeaderEnd) >= 0 || current.Method != null)
            {
                continue;
            }

            string code = AfterAttributes(line.Code);
            current.Header += current.Header.Length > 0 && code.Length > 0 ? " " + code : code;
            Match match;
            if (current.Header.StartsWith("namespace ", StringComparison.Ordinal))
            {
                space = current.Header.Substring(10).TrimEnd(';', '{', ' ');
                current.Holds = true;
                if (current.Header.EndsWith(";", StringComparison.Ordinal))
                {
                    open.Clear();
                }
            }
            else if ((match = TypeHeader.Match(current.Header)).Success)
            {
                current.Type = match.Groups[1].Value;
                current.Holds = true;
            }
            else if ((match = MethodHeader.Match(current.Header)).Success)
            {
                current.Method = match.Groups[1].Value;
            }
        }

        while (open.Count > 0)
        {
            close();
        }
    }

    // Further in, a brace of its own, or the declaration after its attributes.
    private static bool Continues(Item item, Line line, char first)
    {
        return line.Indent > item.Indent
            || (line.Indent == item.Indent && (first == '{' || first == '}' || item.Header.Length == 0));
    }

    // What follows the attributes at a line's start, empty where one of them runs on.
    private static string AfterAttributes(string code)
    {
        while (code.StartsWith("[", StringComparison.Ordinal))
        {
            int depth = 1;
            int i = 1;
            for (; i < code.Length && depth > 0; i++)
            {
                depth += code[i] == '[' ? 1 : code[i] == ']' ? -1 : 0;
            }

            code = depth > 0 ? string.Empty : code.Substring(i).TrimStart();
        }

        return code;
    }

    // The lines with their comments and the insides of their strings taken out.
    private static List<Line> Split(string s)
    {
        var lines = new List<Line>();
        var code = new StringBuilder();
        bool inString = false;
        int start = 0;

        // Goes on to end; every line that ends on the way is done, and the next one opens in the string or not.
        Func<int, int, bool, int> pass = delegate(int from, int end, bool isString)
        {
            for (int i = from; i < end; i++)
            {
                if (s[i] != '\n')
                {
                    continue;
                }

                string text = code.ToString().Trim();
                int indent = 0;
                while (s[start + indent] == ' ')
                {
                    indent++;
                }

                lines.Add(new Line { Indent = indent, Code = text.StartsWith("#", StringComparison.Ordinal) ? string.Empty : text, InString = inString });
                code.Length = 0;
                start = i + 1;
                inString = isString;
            }

            return end;
        };

        s += "\n";
        for (int i = 0; i < s.Length;)
        {
            char c = s[i];
            char next = i + 1 < s.Length ? s[i + 1] : '\0';
            if (c == '\n')
            {
                i = pass(i, i + 1, false);
            }
            else if (c == '/' && next == '/')
            {
                i = s.IndexOf('\n', i);
            }
            else if (c == '/' && next == '*')
            {
                int end = s.IndexOf("*/", i + 2, StringComparison.Ordinal);
                i = pass(i, end < 0 ? s.Length : end + 2, false);
            }
            else if (c == '\'' && (next == '\\' || (i + 2 < s.Length && s[i + 2] == '\'')))
            {
                int end = s.IndexOf('\'', next == '\\' ? i + 3 : i + 2);
                i = end < 0 ? i + 1 : end + 1;
            }
            else if (c == '"')
            {
                code.Append("\"\"");
                i = pass(i, StringEnd(s, i), true);
            }
            else
            {
                code.Append(c);
                i++;
            }
        }

        return lines;
    }

    // One past the string that opens at i. A plain one never runs past its line. An interpolation
    // is followed to its end, since the code in it can hold strings of its own.
    private static int StringEnd(string s, int i)
    {
        bool verbatim = false;
        int dollars = 0;
        for (int k = i - 1; k >= 0 && (s[k] == '@' || s[k] == '$'); k--)
        {
            verbatim |= s[k] == '@';
            dollars += s[k] == '$' ? 1 : 0;
        }

        int quotes = verbatim ? 1 : Run(s, i);
        if (quotes == 2)
        {
            return i + 2;
        }

        bool raw = quotes > 2;
        int end = i + quotes;
        while (end < s.Length && (raw || verbatim || s[end] != '\n'))
        {
            char c = s[end];
            int run = c == '"' || c == '{' ? Run(s, end) : 1;
            if (c == '"' && (raw ? run >= quotes : !verbatim || run % 2 == 1))
            {
                return raw || verbatim ? end + run : end + 1;
            }

            if (c == '{' && dollars > 0 && (raw ? run >= dollars : run % 2 == 1))
            {
                end = HoleEnd(s, end + run, dollars);
                continue;
            }

            end += c == '\\' && !raw && !verbatim ? 2 : run;
        }

        return raw ? i + quotes : Math.Min(end, s.Length);
    }

    // One past the brackets that close the interpolation whose code starts at i.
    private static int HoleEnd(string s, int i, int depth)
    {
        while (i < s.Length && depth > 0)
        {
            if (s[i] == '"')
            {
                i = StringEnd(s, i);
                continue;
            }

            depth += s[i] == '{' ? 1 : s[i] == '}' ? -1 : 0;
            i += s[i] == '\'' && i + 2 < s.Length && s[i + 2] == '\'' ? 3 : 1;
        }

        return i;
    }

    // How often the character at i follows itself.
    private static int Run(string s, int i)
    {
        int end = i;
        while (end < s.Length && s[end] == s[i])
        {
            end++;
        }

        return end - i;
    }

    private struct Line
    {
        public int Indent;
        public string Code;
        public bool InString;
    }

    private sealed class Item
    {
        public int Indent;
        public int Start;
        public int Last;
        public string Header = string.Empty;
        public bool Holds;
        public string Type;
        public string Method;
    }
}
