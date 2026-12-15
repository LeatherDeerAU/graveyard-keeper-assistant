// Runs under the SDK, never in the game. Rewrite only the archived C# 5 baseline.
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

var methods = new List<object>();
var files = XDocument.Load("Sources.props").Descendants()
    .Where(e => e.Name == "CoreSource" || e.Name == "RuntimeSource")
    .Select(e => (string)e.Attribute("Include")).Distinct().ToList();
foreach (var file in files)
{
    var source = File.ReadAllText(file);
    var tree = CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.CSharp5));
    var errors = tree.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToList();
    if (errors.Count != 0) throw new InvalidDataException(file + " " + errors.First());
    var output = new StringBuilder(source);
    foreach (var block in tree.GetRoot().DescendantNodes().OfType<BlockSyntax>().Reverse())
    {
        var member = block.Parent;
        string name = member switch {
            MethodDeclarationSyntax m => m.Identifier.Text,
            ConstructorDeclarationSyntax c => c.Identifier.Text,
            AccessorDeclarationSyntax a when a.Parent.Parent is PropertyDeclarationSyntax p
                => p.Identifier.Text + "." + a.Keyword.Text,
            _ => null
        };
        if (name == null) continue;
        var owner = member.Ancestors().OfType<TypeDeclarationSyntax>().First();
        var span = member.GetLocation().GetLineSpan();
        output.Insert(block.OpenBraceToken.Span.End, $" global::KeeperQaTrace.Hit({methods.Count}); ");
        methods.Add(new { file, method = owner.Identifier.Text + "." + name,
                          start = span.StartLinePosition.Line + 1, end = span.EndLinePosition.Line + 1 });
    }
    File.WriteAllText(file, output.ToString(), Encoding.UTF8);
}
File.AppendAllText(files.First(), @"
internal static class KeeperQaTrace {
    [System.ThreadStatic] public static bool[] Hits;
    public static void Hit(int id) { if (Hits != null) Hits[id] = true; }
}
");
File.WriteAllText("methods.json", JsonSerializer.Serialize(methods));
