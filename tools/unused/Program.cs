// Lists the types and members of a solution that nothing in it references, using Roslyn's SymbolFinder.
// Usage: dotnet run --project tools/unused -- <solution.sln> [Debug|Release]
// Output: one line per symbol, tab-separated: kind, name, file:line (relative to the solution), note.
using Microsoft.Build.Locator;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.FindSymbols;
using Microsoft.CodeAnalysis.MSBuild;

if (args.Length < 1)
{
    Console.Error.WriteLine("Usage: unused <solution.sln> [Debug|Release]");
    return 1;
}

MSBuildLocator.RegisterDefaults();
return await Run(Path.GetFullPath(args[0]), args.Length > 1 ? args[1] : "Debug");

static async Task<int> Run(string slnPath, string configuration)
{
    string root = Path.GetDirectoryName(slnPath) + Path.DirectorySeparatorChar;
    using var workspace = MSBuildWorkspace.Create(new Dictionary<string, string> { ["Configuration"] = configuration });
    using var _ = workspace.RegisterWorkspaceFailedHandler(e =>
    {
        if (e.Diagnostic.Kind == WorkspaceDiagnosticKind.Failure) Console.Error.WriteLine("workspace: " + e.Diagnostic.Message);
    });
    var solution = await workspace.OpenSolutionAsync(slnPath);

    var results = new List<(string Kind, string Name, string Where, string Note)>();
    foreach (var project in solution.Projects)
    {
        var compilation = await project.GetCompilationAsync();
        var errors = compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToList();
        Console.Error.WriteLine($"{project.Name} ({configuration}): {errors.Count} compile errors");
        foreach (var e in errors.Take(5)) Console.Error.WriteLine("  " + e);

        foreach (var type in AllTypes(compilation.Assembly.GlobalNamespace))
        {
            if (!type.Locations.Any(l => l.IsInSource)) continue;
            if (Where(type, root).Contains(@"obj\", StringComparison.OrdinalIgnoreCase)) continue;

            if (type.Name != "Program" && !await IsReferenced(type, solution))
            {
                // Extension-method calls don't reference their class: such a class counts as used if any member is
                bool extensionsUsed = type.IsStatic && type.MightContainExtensionMethods &&
                    (await Task.WhenAll(type.GetMembers().Select(m => IsReferenced(m, solution)))).Any(r => r);
                if (!extensionsUsed)
                {
                    results.Add(("type", type.ToDisplayString(), Where(type, root), ""));
                    continue; // its members are dead with it
                }
            }

            foreach (var member in type.GetMembers())
            {
                if (member.IsImplicitlyDeclared || !member.Locations.Any(l => l.IsInSource)) continue;
                if (member.IsOverride || ImplementsInterface(member)) continue; // called by the framework
                string kind;
                switch (member)
                {
                    case IMethodSymbol m when m.MethodKind == MethodKind.Ordinary:
                        if (m.Name == "Main" || m.Name == "Dispose" || m.Name == "InitializeComponent") continue;
                        kind = "method"; break;
                    case IPropertySymbol: kind = "property"; break;
                    case IFieldSymbol:
                        if (type.TypeKind == TypeKind.Enum) continue; // enum values: often only parsed or shown
                        kind = "field"; break;
                    case IEventSymbol: kind = "event"; break;
                    default: continue;
                }
                string where = Where(member, root);
                if (where.Contains(".Designer.cs", StringComparison.OrdinalIgnoreCase)) continue;
                if (!await IsReferenced(member, solution))
                {
                    string note = member is IPropertySymbol { DeclaredAccessibility: Accessibility.Public, SetMethod: not null }
                        ? "public settable property: may be used by reflection (XmlSerializer, Dapper, data binding)" : "";
                    results.Add((kind, member.ToDisplayString(SymbolDisplayFormat.CSharpShortErrorMessageFormat), where, note));
                }
            }
        }
    }

    foreach (var r in results.OrderBy(r => r.Where))
        Console.WriteLine($"{r.Kind}\t{r.Name}\t{r.Where}\t{r.Note}");
    Console.Error.WriteLine($"{results.Count} unreferenced");
    return 0;
}

static async Task<bool> IsReferenced(ISymbol symbol, Solution solution)
{
    var refs = await SymbolFinder.FindReferencesAsync(symbol, solution);
    // A reference from inside the symbol's own declaration (recursion) doesn't count
    var own = symbol.DeclaringSyntaxReferences.Select(s => (s.SyntaxTree, s.Span)).ToList();
    return refs.SelectMany(r => r.Locations).Any(loc =>
        !own.Any(o => o.SyntaxTree == loc.Location.SourceTree && o.Span.Contains(loc.Location.SourceSpan)));
}

static bool ImplementsInterface(ISymbol member)
{
    if (member is IMethodSymbol { ExplicitInterfaceImplementations.Length: > 0 }) return true;
    if (member is IPropertySymbol { ExplicitInterfaceImplementations.Length: > 0 }) return true;
    var type = member.ContainingType;
    return type.AllInterfaces.SelectMany(i => i.GetMembers())
        .Any(im => SymbolEqualityComparer.Default.Equals(type.FindImplementationForInterfaceMember(im), member));
}

static string Where(ISymbol s, string root)
{
    var loc = s.Locations.First(l => l.IsInSource);
    var path = loc.SourceTree.FilePath;
    if (path.StartsWith(root, StringComparison.OrdinalIgnoreCase)) path = path.Substring(root.Length);
    return path + ":" + (loc.GetLineSpan().StartLinePosition.Line + 1);
}

static IEnumerable<INamedTypeSymbol> AllTypes(INamespaceSymbol ns)
{
    foreach (var t in ns.GetTypeMembers())
        foreach (var n in Nested(t)) yield return n;
    foreach (var child in ns.GetNamespaceMembers())
        foreach (var t in AllTypes(child)) yield return t;
}

static IEnumerable<INamedTypeSymbol> Nested(INamedTypeSymbol t)
{
    yield return t;
    foreach (var n in t.GetTypeMembers())
        foreach (var m in Nested(n)) yield return m;
}
