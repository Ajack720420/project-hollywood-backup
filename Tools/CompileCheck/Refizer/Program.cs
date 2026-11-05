// Builds an API-only stub assembly from C# source: strips bodies, then repeatedly
// deletes whatever declaration fails to bind (missing deps) until it compiles.
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

string name = null, output = null; bool check = false; var srcs = new List<string>(); var excl = new List<string>(); var refs = new List<string>(); var defs = new List<string>();
for (int i = 0; i < args.Length; i++)
    switch (args[i]) {
        case "--name": name = args[++i]; break; case "--check": check = true; break; case "--out": output = args[++i]; break;
        case "--src": srcs.Add(args[++i]); break; case "--exclude": excl.Add(args[++i]); break;
        case "--ref": var r = args[++i]; if (Directory.Exists(r)) refs.AddRange(Directory.GetFiles(r, "*.dll", SearchOption.AllDirectories)); else refs.Add(r); break;
        case "--define": defs.AddRange(args[++i].Split(';', StringSplitOptions.RemoveEmptyEntries)); break;
    }
var files = srcs.SelectMany(s => File.Exists(s) ? new[] { s } : Directory.GetFiles(s, "*.cs", SearchOption.AllDirectories))
    .Where(f => !excl.Any(e => f.Contains(e))).Distinct().ToList();
// Stubs are built from Unity's own source, which may use newer syntax; the project is checked as C# 9, the language
// version Unity 6's compiler accepts, so newer syntax (file-scoped namespaces, record structs, global usings...) fails here
// instead of in the editor.
var po = new CSharpParseOptions(check ? LanguageVersion.CSharp9 : LanguageVersion.Preview, preprocessorSymbols: defs);
var stripper = new Stripper();
if (check)
{
    // Type-check mode: full semantic diagnostics (including method bodies) for real source.
    var ctrees = files.AsParallel().Select(f => CSharpSyntaxTree.ParseText(File.ReadAllText(f), po, f)).ToList();
    var crefs = refs.GroupBy(Path.GetFileName).Select(g => MetadataReference.CreateFromFile(g.First())).ToList();
    var cc = CSharpCompilation.Create("Check", ctrees, crefs, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, allowUnsafe: true));
    var diags = cc.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).OrderBy(d => d.Location.SourceTree?.FilePath).ThenBy(d => d.Location.SourceSpan.Start).ToList();
    foreach (var d in diags) { var l = d.Location.GetLineSpan(); Console.WriteLine($"{l.Path}({l.StartLinePosition.Line + 1},{l.StartLinePosition.Character + 1}): {d.Id}: {d.GetMessage()}"); }
    Console.Error.WriteLine($"{diags.Count} error(s) in {files.Count} files");
    return diags.Count == 0 ? 0 : 1;
}
var trees = files.Select(f => CSharpSyntaxTree.Create((CSharpSyntaxNode)stripper.Visit(CSharpSyntaxTree.ParseText(File.ReadAllText(f), po, f).GetRoot()), po, f)).ToList();
var mrefs = refs.GroupBy(Path.GetFileName).Select(g => MetadataReference.CreateFromFile(g.First())).ToList();
var opts = new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, allowUnsafe: true, nullableContextOptions: NullableContextOptions.Disable)
    .WithSpecificDiagnosticOptions(new Dictionary<string, ReportDiagnostic> { ["CS1701"] = ReportDiagnostic.Suppress, ["CS1702"] = ReportDiagnostic.Suppress });
var comp = CSharpCompilation.Create(name, trees, mrefs, opts);
for (int pass = 0; pass < 200; pass++)
{
    var errors = comp.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error && d.Location.IsInSource).ToList();
    Console.WriteLine($"pass {pass}: {errors.Count} errors");
    if (Environment.GetEnvironmentVariable("REFIZER_LOG") is string lf) File.AppendAllLines(lf, errors.Select(e => $"{pass} {e}"));
    if (errors.Count == 0) break;
    foreach (var g in errors.GroupBy(e => e.Location.SourceTree))
    {
        var root = g.Key.GetRoot();
        var kill = new HashSet<SyntaxNode>();
        foreach (var e in g) { var n = Target(root.FindNode(e.Location.SourceSpan, getInnermostNodeForTie: true)); if (n != null) kill.Add(n); else if (pass > 150) Console.WriteLine("  unhandled: " + e); }
        kill.RemoveWhere(n => n.Ancestors().Any(kill.Contains));
        if (kill.Count == 0) continue;
        // An *Attribute class whose base fails keeps working as an attribute.
        var swap = kill.OfType<BaseTypeSyntax>().Where(b => b.Parent is BaseListSyntax l && l.Types.First() == b && l.Parent is ClassDeclarationSyntax c && c.Identifier.Text.EndsWith("Attribute")).ToList();
        kill.ExceptWith(swap);
        var mark = new SyntaxAnnotation(); var dead = new SyntaxAnnotation();
        var newRoot = root.ReplaceNodes(swap.Concat(kill), (o, _) => o.WithAdditionalAnnotations(kill.Contains(o) ? dead : mark));
        newRoot = newRoot.RemoveNodes(newRoot.GetAnnotatedNodes(dead), SyntaxRemoveOptions.KeepNoTrivia) ?? newRoot;
        newRoot = newRoot.ReplaceNodes(newRoot.GetAnnotatedNodes(mark), (o, _) => SyntaxFactory.SimpleBaseType(SyntaxFactory.ParseTypeName("System.Attribute")).WithTriviaFrom(o));
        newRoot = new Cleaner().Visit(newRoot);
        comp = comp.ReplaceSyntaxTree(g.Key, g.Key.WithRootAndOptions(newRoot, po));
    }
}
using (var fs = File.Create(output))
{
    var res = comp.Emit(fs, options: new Microsoft.CodeAnalysis.Emit.EmitOptions(metadataOnly: true));
    Console.WriteLine(res.Success ? $"wrote {output}" : string.Join("\n", res.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).Take(30)));
    if (!res.Success) Environment.Exit(1);
}
return 0;

static SyntaxNode Target(SyntaxNode n)
{
    for (var cur = n; cur != null; cur = cur.Parent)
        switch (cur)
        {
            case UsingDirectiveSyntax: case AttributeSyntax: case BaseTypeSyntax: case TypeParameterConstraintClauseSyntax: case EnumMemberDeclarationSyntax:
                return cur;
            case ParameterSyntax p when p.Parent?.Parent is RecordDeclarationSyntax: return p.Parent.Parent;
            case BaseNamespaceDeclarationSyntax: return null;
            case MemberDeclarationSyntax m: return m;
            case CompilationUnitSyntax: return null;
        }
    return null;
}

sealed class Stripper : CSharpSyntaxRewriter
{
    static readonly BlockSyntax Throw = SyntaxFactory.Block(SyntaxFactory.ParseStatement("throw null;"));
    static readonly ArrowExpressionClauseSyntax Arrow = SyntaxFactory.ArrowExpressionClause(SyntaxFactory.ParseExpression("throw null"));
    static T Strip<T>(T node, BlockSyntax body, ArrowExpressionClauseSyntax expr, Func<T, BlockSyntax, T> withBody, Func<T, ArrowExpressionClauseSyntax, T> withExpr) where T : SyntaxNode
        => body != null ? withBody(node, Throw) : expr != null ? withExpr(node, Arrow) : node;
    public override SyntaxNode VisitMethodDeclaration(MethodDeclarationSyntax n) => Strip(n, n.Body, n.ExpressionBody, (a, b) => a.WithBody(b), (a, e) => a.WithExpressionBody(e));
    public override SyntaxNode VisitConstructorDeclaration(ConstructorDeclarationSyntax n) => Strip(n, n.Body, n.ExpressionBody, (a, b) => a.WithBody(b), (a, e) => a.WithExpressionBody(e));
    public override SyntaxNode VisitDestructorDeclaration(DestructorDeclarationSyntax n) => Strip(n, n.Body, n.ExpressionBody, (a, b) => a.WithBody(b), (a, e) => a.WithExpressionBody(e));
    public override SyntaxNode VisitOperatorDeclaration(OperatorDeclarationSyntax n) => Strip(n, n.Body, n.ExpressionBody, (a, b) => a.WithBody(b), (a, e) => a.WithExpressionBody(e));
    public override SyntaxNode VisitConversionOperatorDeclaration(ConversionOperatorDeclarationSyntax n) => Strip(n, n.Body, n.ExpressionBody, (a, b) => a.WithBody(b), (a, e) => a.WithExpressionBody(e));
    public override SyntaxNode VisitAccessorDeclaration(AccessorDeclarationSyntax n) => Strip(n, n.Body, n.ExpressionBody, (a, b) => a.WithBody(b), (a, e) => a.WithExpressionBody(e));
    public override SyntaxNode VisitPropertyDeclaration(PropertyDeclarationSyntax n)
    {
        n = (PropertyDeclarationSyntax)base.VisitPropertyDeclaration(n);
        if (n.ExpressionBody != null) n = n.WithExpressionBody(Arrow);
        return n.Initializer != null ? n.WithInitializer(null).WithSemicolonToken(default) : n;
    }
    public override SyntaxNode VisitIndexerDeclaration(IndexerDeclarationSyntax n)
    {
        n = (IndexerDeclarationSyntax)base.VisitIndexerDeclaration(n);
        return n.ExpressionBody != null ? n.WithExpressionBody(Arrow) : n;
    }
    public override SyntaxNode VisitVariableDeclarator(VariableDeclaratorSyntax n)
    {
        bool isConst = n.Parent?.Parent is FieldDeclarationSyntax f && f.Modifiers.Any(SyntaxKind.ConstKeyword);
        return isConst || n.Parent?.Parent is EventFieldDeclarationSyntax ? n : n.WithInitializer(null);
    }
}

// Drop attribute lists / base lists left empty by pruning.
sealed class Cleaner : CSharpSyntaxRewriter
{
    public override SyntaxNode VisitAttributeList(AttributeListSyntax n) => n.Attributes.Count == 0 ? null : base.VisitAttributeList(n);
    public override SyntaxNode VisitBaseList(BaseListSyntax n) => n.Types.Count == 0 ? null : base.VisitBaseList(n);
}
