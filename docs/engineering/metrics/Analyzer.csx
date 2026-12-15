using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

public static class KeeperSourceMetrics
{
    static string Module(string path) => path.Substring(4, path.LastIndexOf('/') - 4);
    static int Lines(SyntaxNode node)
    {
        var span = node.GetLocation().GetLineSpan();
        return span.EndLinePosition.Line - span.StartLinePosition.Line + 1;
    }

    static bool IsControl(SyntaxNode n) =>
        n is IfStatementSyntax || n is ConditionalExpressionSyntax || n is CatchClauseSyntax ||
        n is SwitchStatementSyntax || n is ForStatementSyntax || n is ForEachStatementSyntax ||
        n is WhileStatementSyntax || n is DoStatementSyntax;

    static bool IsLogical(SyntaxNode n) =>
        n.IsKind(SyntaxKind.LogicalAndExpression) || n.IsKind(SyntaxKind.LogicalOrExpression);

    public class Method
    {
        public string Name { get; set; }
        public string File { get; set; }
        public int Line { get; set; }
        public int Lines { get; set; }
        public int CC { get; set; }
        public int Cognitive { get; set; }
        public int Nesting { get; set; }
    }

    public static object Analyze(string root, string[] paths, string[] referencePaths, bool details)
    {
        var trees = paths.Select(p => CSharpSyntaxTree.ParseText(
            File.ReadAllText(Path.Combine(root, p)), new CSharpParseOptions(LanguageVersion.CSharp5), p)).ToList();
        var syntaxErrors = trees.SelectMany(t => t.GetDiagnostics()).Where(d => d.Severity == DiagnosticSeverity.Error).ToList();
        if (syntaxErrors.Count > 0) throw new InvalidDataException(string.Join("\n", syntaxErrors));
        var compilation = CSharpCompilation.Create("KeeperMeasurements", trees,
            referencePaths.Select(p => MetadataReference.CreateFromFile(p)),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        var methods = new List<Method>();
        var duplicateBodies = new Dictionary<string, List<string>>();
        var graph = paths.Select(Module).Distinct().ToDictionary(m => m, m => new HashSet<string>());
        var instanceMethods = new Dictionary<string, List<HashSet<string>>>();
        var files = new List<(string File, int Lines, int Methods)>();
        var types = new HashSet<string>();
        foreach (var tree in trees)
        {
            var model = compilation.GetSemanticModel(tree);
            var nodes = tree.GetRoot().DescendantNodes().ToList();
            var module = Module(tree.FilePath);
            foreach (var declaration in nodes.OfType<BaseTypeDeclarationSyntax>())
                types.Add(model.GetDeclaredSymbol(declaration).ToDisplayString());
            foreach (var name in nodes.OfType<SimpleNameSyntax>())
            {
                var sym = model.GetSymbolInfo(name).Symbol;
                var type = sym as INamedTypeSymbol;
                if (type == null && (sym is IMethodSymbol || sym is IFieldSymbol || sym is IPropertySymbol || sym is IEventSymbol))
                    type = sym.ContainingType;
                if (type == null || type.TypeKind == TypeKind.Error) continue;
                foreach (var declaration in type.OriginalDefinition.DeclaringSyntaxReferences)
                {
                    var other = Module(declaration.SyntaxTree.FilePath);
                    if (module != other) graph[module].Add(other);
                }
            }
            int start = methods.Count;
            foreach (var m in nodes.OfType<BaseMethodDeclarationSyntax>().Where(x => x.Body != null || x.ExpressionBody != null))
            {
                var sym = model.GetDeclaredSymbol(m);
                var body = m.Body as SyntaxNode ?? m.ExpressionBody;
                var tokens = body.DescendantTokens().Select(t => t.Text).ToArray();
                if (tokens.Length >= 30)
                {
                    var bodyKey = string.Join("\0", tokens);
                    if (!duplicateBodies.ContainsKey(bodyKey)) duplicateBodies[bodyKey] = new List<string>();
                    duplicateBodies[bodyKey].Add(sym.ToDisplayString());
                }
                int cc = 1, cognitive = 0, nesting = 0;
                foreach (var n in body.DescendantNodesAndSelf())
                {
                    bool chainedIf = n is IfStatementSyntax && n.Parent is ElseClauseSyntax;
                    if ((IsControl(n) && !(n is SwitchStatementSyntax)) || n is CaseSwitchLabelSyntax || IsLogical(n))
                        cc++;
                    if (IsControl(n))
                    {
                        int depth = n.Ancestors().TakeWhile(a => a != body.Parent).Count(a => IsControl(a));
                        // Each else-if belongs to the same decision chain as its preceding if.
                        depth -= n.AncestorsAndSelf().TakeWhile(a => a != body.Parent)
                            .Count(a => a is IfStatementSyntax && a.Parent is ElseClauseSyntax);
                        depth = Math.Max(0, depth);
                        cognitive += chainedIf ? 1 : 1 + depth;
                        nesting = Math.Max(nesting, 1 + depth);
                    }
                    else if ((n is ElseClauseSyntax e && !(e.Statement is IfStatementSyntax)) ||
                             (IsLogical(n) && n.Parent?.RawKind != n.RawKind)) cognitive++;
                }
                methods.Add(new Method { Name = sym.ToDisplayString(), File = tree.FilePath,
                    Line = m.GetLocation().GetLineSpan().StartLinePosition.Line + 1, Lines = Lines(m),
                    CC = cc, Cognitive = cognitive, Nesting = nesting });
                if (sym.MethodKind != MethodKind.Ordinary || sym.IsStatic ||
                    !sym.ContainingType.GetMembers().OfType<IFieldSymbol>().Any(f => !f.IsStatic && !f.IsImplicitlyDeclared)) continue;
                var ownFields = new HashSet<string>();
                foreach (var id in body.DescendantNodesAndSelf().OfType<SimpleNameSyntax>())
                {
                    if (model.GetSymbolInfo(id).Symbol is IFieldSymbol f && !f.IsStatic &&
                        SymbolEqualityComparer.Default.Equals(f.ContainingType, sym.ContainingType))
                        ownFields.Add(f.Name);
                }
                var key = sym.ContainingType.ToDisplayString();
                if (!instanceMethods.ContainsKey(key)) instanceMethods[key] = new List<HashSet<string>>();
                instanceMethods[key].Add(ownFields);
            }
            int physical = File.ReadLines(Path.Combine(root, tree.FilePath)).Count();
            files.Add((tree.FilePath, physical, methods.Count - start));
        }
        var cohesion = instanceMethods.Where(kv => kv.Value.Count >= 3).Select(kv => {
            int connected = 0, count = kv.Value.Count;
            for (int i = 0; i < count; i++)
                for (int j = i + 1; j < count; j++)
                    if (kv.Value[i].Overlaps(kv.Value[j])) connected++;
            int pairs = count * (count - 1) / 2;
            return new { Type = kv.Key, Methods = count, SharedFieldPairs = connected, Pairs = pairs,
                Tcc = Math.Round((double)connected / pairs, 3) };
        }).OrderBy(x => (double)x.SharedFieldPairs/x.Pairs).ThenByDescending(x => x.Methods).ThenBy(x => x.Type, StringComparer.Ordinal).ToList();
        var reach = graph.ToDictionary(kv => kv.Key, kv => new HashSet<string>(kv.Value));
        foreach (var k in graph.Keys)
            foreach (var i in graph.Keys)
                if (reach[i].Contains(k)) reach[i].UnionWith(reach[k]);
        var groups = new List<string[]>();
        var visited = new HashSet<string>();
        foreach (var m in graph.Keys.OrderBy(x => x, StringComparer.Ordinal))
        {
            if (visited.Contains(m)) continue;
            var group = reach[m].Where(other => reach[other].Contains(m)).OrderBy(x => x, StringComparer.Ordinal).ToArray();
            if (group.Length < 2) continue;
            visited.UnionWith(group);
            groups.Add(group);
        }
        return new {
            Files = files.Count, PhysicalLines = files.Sum(f => f.Lines), Types = types.Count, Methods = methods.Count,
            CCAbove10 = methods.Count(m => m.CC > 10), CognitiveAbove15 = methods.Count(m => m.Cognitive > 15),
            MethodsAbove50Lines = methods.Count(m => m.Lines > 50), MaxCC = methods.Max(m => m.CC),
            MaxCognitive = methods.Max(m => m.Cognitive), MaxNesting = methods.Max(m => m.Nesting),
            Modules = graph.Count, ModuleEdges = graph.Sum(kv => kv.Value.Count),
            StronglyConnectedGroups = groups, CohesionTypes = cohesion.Count, SharedFieldPairs = cohesion.Sum(c => c.SharedFieldPairs),
            EligiblePairs = cohesion.Sum(c => c.Pairs),
            LargestFiles = files.OrderByDescending(f => f.Lines).ThenBy(f => f.File, StringComparer.Ordinal)
                .Take(10).Select(f => new { f.File, f.Lines, f.Methods }).ToArray(),
            HighestCC = methods.OrderByDescending(m => m.CC).ThenBy(m => m.Name, StringComparer.Ordinal).Take(12).ToArray(),
            HighestCognitive = methods.OrderByDescending(m => m.Cognitive).ThenBy(m => m.Name, StringComparer.Ordinal).Take(12).ToArray(),
            LowestTcc = cohesion.Take(10).ToArray(),
            Dependencies = graph.OrderBy(kv => kv.Key, StringComparer.Ordinal)
                .Select(kv => new { Module = kv.Key, Uses = kv.Value.OrderBy(s => s, StringComparer.Ordinal).ToArray() }).ToArray(),
            FileComplexity = methods.GroupBy(m => m.File).ToDictionary(g => g.Key, g => g.Max(m => m.CC)),
            IdenticalMethodGroups = duplicateBodies.Values.Where(v => v.Count > 1).ToArray(),
            GoalIngredientMethods = methods.Where(m => m.Name.Contains("ResourceGoals.Row(") ||
                m.Name.Contains("ResourceGoals.Count(") || m.Name.Contains("ResourceGoals.Sources(")).ToArray(),
            AllMethods = details ? methods.ToArray() : null
        };
    }
}
