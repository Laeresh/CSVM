// Reads CSVM/src with the compiler's own binder and writes what analyse.py evaluates, as tab-separated
// files in .scratch/code-structure/. How to run it and what the files answer: FINDINGS.md.
using System.Collections.Concurrent;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

const int LargeType = 1000;
string repo = Path.GetFullPath(args.Length > 0 ? args[0] : ".");
string source = Path.Combine(repo, "CSVM", "src");
string built = Path.Combine(repo, "CSVM", ".godot", "mono", "temp", "bin", "Debug");
string output = Path.Combine(repo, ".scratch", "code-structure");
if (!File.Exists(Path.Combine(built, "GodotSharp.dll")))
{
    Console.Error.WriteLine($"No GodotSharp.dll in {built}: build CSVM/CSVM.sln first, and pass the repo root.");
    return 1;
}

Directory.CreateDirectory(output);
var options = new CSharpParseOptions(LanguageVersion.Latest, preprocessorSymbols: new[] { "GODOT", "GODOT4", "TOOLS", "DEBUG", "TRACE" });
var trees = Directory.GetFiles(source, "*.cs", SearchOption.AllDirectories)
    .Where(f => !Path.GetRelativePath(source, f).StartsWith("Testing", StringComparison.Ordinal))
    .AsParallel()
    .Select(f => CSharpSyntaxTree.ParseText(File.ReadAllText(f), options, f))
    .ToArray();
var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
    .Concat(new[] { "GodotSharp.dll", "BCnEncoder.dll" }.Select(d => Path.Combine(built, d)).Where(File.Exists))
    .Select(r => MetadataReference.CreateFromFile(r));
var compilation = CSharpCompilation.Create("CSVM", trees, references, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, allowUnsafe: true));

var uses = new ConcurrentDictionary<(string From, string To, string Member), int>();
var places = new ConcurrentDictionary<(string From, string To), string>();
var constants = new ConcurrentBag<string>();
var types = new ConcurrentDictionary<string, (string Namespace, int Lines, string File)>();
var methods = new ConcurrentBag<(int Lines, string Row)>();
var members = new ConcurrentBag<string>();

Parallel.ForEach(trees, tree =>
{
    var model = compilation.GetSemanticModel(tree);
    foreach (var declaration in tree.GetRoot().DescendantNodes().OfType<MemberDeclarationSyntax>().Where(TopLevel))
    {
        if (model.GetDeclaredSymbol(declaration) is not INamedTypeSymbol type)
        {
            continue;
        }

        int lines = Lines(declaration);
        types.AddOrUpdate(type.ToString()!, (type.ContainingNamespace.ToString()!, lines, Place(declaration)), (_, t) => t with { Lines = t.Lines + lines });
        References(model, declaration, type);
        foreach (var method in declaration.DescendantNodes().OfType<BaseMethodDeclarationSyntax>())
        {
            methods.Add((Lines(method), $"{model.GetDeclaredSymbol(method)}\t{type}\t{Lines(method)}\t{Place(method)}"));
        }
    }
});

// A partial type is large by the sum of its parts, so its members wait until every file has been read.
foreach (var (name, _) in types.Where(t => t.Value.Lines >= LargeType))
{
    if (compilation.GetTypeByMetadataName(name) is { } type)
    {
        Members(type);
    }
}

Write("types.tsv", types.OrderByDescending(t => t.Value.Lines).Select(t => $"{t.Key}\t{t.Value.Namespace}\t{t.Value.Lines}\t{t.Value.File}"));
Write("deps.tsv", uses.GroupBy(u => (u.Key.From, u.Key.To)).Select(g => $"{g.Key.From}\t{g.Key.To}\t{g.Sum(u => u.Value)}\t{places[g.Key]}").Order(StringComparer.Ordinal));
Write("uses.tsv", uses.Select(u => $"{u.Key.From}\t{u.Key.To}\t{u.Key.Member}\t{u.Value}").Order(StringComparer.Ordinal));
Write("consts.tsv", constants.Order(StringComparer.Ordinal));
Write("methods.tsv", methods.OrderByDescending(m => m.Lines).Select(m => m.Row));
Write("members.tsv", members.Order(StringComparer.Ordinal));
return 0;

// Every CSVM type this declaration names, by the outermost type at both ends.
void References(SemanticModel model, SyntaxNode declaration, INamedTypeSymbol from)
{
    foreach (var name in declaration.DescendantNodes().OfType<SimpleNameSyntax>())
    {
        var symbol = model.GetSymbolInfo(name).Symbol;
        if ((symbol as INamedTypeSymbol ?? symbol?.ContainingType) is not { } owner || !Ours(owner))
        {
            continue;
        }

        var to = Outermost(owner);
        if (SymbolEqualityComparer.Default.Equals(to, from.OriginalDefinition))
        {
            continue;
        }

        string member = symbol is INamedTypeSymbol ? string.Empty : symbol!.Name;
        uses.AddOrUpdate((from.ToString()!, to.ToString()!, member), 1, (_, n) => n + 1);
        places.TryAdd((from.ToString()!, to.ToString()!), Place(name));
        if (symbol is IFieldSymbol { IsConst: true } && to.TypeKind != TypeKind.Enum)
        {
            constants.Add($"{from}\t{to}\t{member}\t{Place(name)}");
        }
    }
}

// Each instance member of a large type with the state it reads and the members it calls.
void Members(INamedTypeSymbol type)
{
    foreach (var member in type.DeclaringSyntaxReferences.SelectMany(r => ((TypeDeclarationSyntax)r.GetSyntax()).Members))
    {
        var model = compilation.GetSemanticModel(member.SyntaxTree);
        if (member is not (MethodDeclarationSyntax or PropertyDeclarationSyntax or ConstructorDeclarationSyntax) || model.GetDeclaredSymbol(member) is not { IsStatic: false } symbol || Automatic(member))
        {
            continue;
        }

        var state = new SortedSet<string>(StringComparer.Ordinal);
        var calls = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var name in member.DescendantNodes().OfType<SimpleNameSyntax>())
        {
            var used = model.GetSymbolInfo(name).Symbol;
            if (used is not { IsStatic: false } || !SymbolEqualityComparer.Default.Equals(used.ContainingType, type))
            {
                continue;
            }

            // A local, a parameter and a local function carry the containing type too, and none of them is a member.
            if (used is IFieldSymbol or IPropertySymbol or IEventSymbol)
            {
                state.Add(used.Name);
            }
            else if (used is IMethodSymbol { MethodKind: not MethodKind.LocalFunction })
            {
                calls.Add(used.Name);
            }
        }

        members.Add($"{type}\t{symbol.Name}\t{Lines(member)}\t{Place(member)}\t{string.Join(",", state)}\t{string.Join(",", calls)}");
    }
}

void Write(string file, IEnumerable<string> rows)
{
    var all = rows.ToList();
    File.WriteAllLines(Path.Combine(output, file), all);
    Console.WriteLine($"{file}: {all.Count} rows");
}

bool Ours(INamedTypeSymbol type) => SymbolEqualityComparer.Default.Equals(type.ContainingAssembly, compilation.Assembly);

string Place(SyntaxNode node) => $"{Path.GetRelativePath(repo, node.SyntaxTree.FilePath).Replace('\\', '/')}:{node.GetLocation().GetLineSpan().StartLinePosition.Line + 1}";

static bool TopLevel(MemberDeclarationSyntax node) => node is BaseTypeDeclarationSyntax or DelegateDeclarationSyntax && node.Parent is not BaseTypeDeclarationSyntax;

static bool Automatic(MemberDeclarationSyntax member) =>
    member is PropertyDeclarationSyntax { ExpressionBody: null } property && property.AccessorList!.Accessors.All(a => a.Body == null && a.ExpressionBody == null);

static int Lines(SyntaxNode node)
{
    var span = node.GetLocation().GetLineSpan();
    return span.EndLinePosition.Line - span.StartLinePosition.Line + 1;
}

static INamedTypeSymbol Outermost(INamedTypeSymbol type)
{
    while (type.ContainingType != null)
    {
        type = type.ContainingType;
    }

    return type.OriginalDefinition;
}
