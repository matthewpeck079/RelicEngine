using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.FindSymbols;
using Microsoft.CodeAnalysis.Rename;
using Microsoft.CodeAnalysis.Text;

namespace RelicRoslyn;

/// <summary>Every command: takes the code base and words, returns something JSON-serialisable.</summary>
sealed class Commands
{
    readonly CodeBase cb;
    public Commands(CodeBase cb) => this.cb = cb;
    Solution Sol => cb.Solution;

    static readonly SymbolDisplayFormat Short = SymbolDisplayFormat.CSharpShortErrorMessageFormat;

    // ------------------------------------------------------------------ finding a symbol

    sealed class Ambiguous : Exception
    {
        public readonly List<object> Candidates;
        public Ambiguous(string q, List<object> c) : base($"'{q}' matches {c.Count} different symbols: name one (Type.Member, a full name, or file:line:col)") => Candidates = c;
    }

    async Task<List<Compilation>> Compilations(bool tests = true)
    {
        var list = new List<Compilation> { (await Sol.GetProject(cb.Engine)!.GetCompilationAsync())! };
        if (tests) list.Add((await Sol.GetProject(cb.Tests)!.GetCompilationAsync())!);
        return list;
    }

    static IEnumerable<ISymbol> Declared(Compilation c)
    {
        foreach (var s in c.GetSymbolsWithName(_ => true, SymbolFilter.TypeAndMember))
        {
            if (s.IsImplicitlyDeclared) continue;
            yield return s;
        }
    }

    /// <summary>"file:line:col", "Type.Member", "Member", "Namespace.Type.Member". Overloads of one method count as one group.</summary>
    async Task<List<ISymbol>> Resolve(string q, bool tests = true)
    {
        var m = Regex.Match(q, @"^(.+\.cs):(\d+)(?::(\d+))?$", RegexOptions.IgnoreCase);
        if (m.Success)
        {
            string path = Path.GetFullPath(Path.Combine(cb.Root, m.Groups[1].Value));
            var doc = Sol.Projects.SelectMany(p => p.Documents).FirstOrDefault(d => string.Equals(d.FilePath, path, StringComparison.OrdinalIgnoreCase))
                      ?? throw new ArgumentException($"{m.Groups[1].Value} isn't one of the game's source files");
            var text = await doc.GetTextAsync();
            int line = int.Parse(m.Groups[2].Value) - 1;
            if (line < 0 || line >= text.Lines.Count) throw new ArgumentException($"{m.Groups[1].Value} has {text.Lines.Count} lines");
            var tl = text.Lines[line];
            var root = (await doc.GetSyntaxRootAsync())!;
            var model = (await doc.GetSemanticModelAsync())!;
            // a column, or else the first identifier on the line that names something
            var positions = m.Groups[3].Success ? new[] { tl.Start + Math.Max(0, int.Parse(m.Groups[3].Value) - 1) }
                : root.DescendantTokens(tl.Span).Where(t => t.IsKind(SyntaxKind.IdentifierToken)).Select(t => t.SpanStart).ToArray();
            foreach (int pos in positions)
            {
                var s = await SymbolFinder.FindSymbolAtPositionAsync(doc, pos);
                if (s == null)
                {
                    var tok = root.FindToken(pos);
                    s = tok.Parent == null ? null : model.GetDeclaredSymbol(tok.Parent);
                }
                if (s != null) return new List<ISymbol> { s.OriginalDefinition };
            }
            throw new ArgumentException($"nothing named at {q}");
        }

        var parts = q.Split('.');
        string name = parts[^1], prefix = string.Join('.', parts[..^1]);
        bool Fits(ISymbol s, StringComparison cmp)
        {
            if (!string.Equals(s.Name, name, cmp) && !(s is IMethodSymbol { MethodKind: MethodKind.Constructor } && string.Equals(s.ContainingType?.Name, name, cmp))) return false;
            if (prefix.Length == 0) return true;
            string container = (s.ContainingType ?? (ISymbol?)s.ContainingNamespace)?.ToDisplayString() ?? "";
            return container.EndsWith(prefix, cmp) && (container.Length == prefix.Length || container[container.Length - prefix.Length - 1] == '.');
        }
        var all = (await Compilations(tests)).SelectMany(Declared).ToList();
        var found = all.Where(s => Fits(s, StringComparison.Ordinal)).ToList();
        if (found.Count == 0) found = all.Where(s => Fits(s, StringComparison.OrdinalIgnoreCase)).ToList();
        if (found.Count == 0)
        {
            var near = all.Where(s => s.Name.Contains(name, StringComparison.OrdinalIgnoreCase)).Take(12).Select(Describe).ToList();
            if (near.Count > 0) throw new Ambiguous(q, near);
            throw new ArgumentException($"no symbol called '{q}'");
        }
        var groups = found.GroupBy(s => (s.ContainingSymbol?.ToDisplayString() ?? "") + "|" + s.Kind + "|" + s.Name).ToList();
        if (groups.Count > 1) throw new Ambiguous(q, found.Take(20).Select(Describe).ToList());
        return groups[0].Distinct<ISymbol>(SymbolEqualityComparer.Default).ToList();
    }

    object Describe(ISymbol s)
    {
        var loc = s.Locations.FirstOrDefault(l => l.IsInSource);
        return new { symbol = s.ToDisplayString(Short), kind = Kind(s), at = loc == null ? "(metadata)" : At(loc) };
    }

    static string Kind(ISymbol s) => s switch
    {
        INamedTypeSymbol t => t.TypeKind.ToString().ToLowerInvariant(),
        IMethodSymbol { MethodKind: MethodKind.Constructor } => "constructor",
        IMethodSymbol => "method",
        IPropertySymbol => "property",
        IFieldSymbol f => f.IsConst ? "const" : "field",
        IEventSymbol => "event",
        _ => s.Kind.ToString().ToLowerInvariant(),
    };

    string At(Location l)
    {
        var span = l.GetLineSpan();
        return $"{cb.Rel(span.Path)}:{span.StartLinePosition.Line + 1}";
    }

    string LineText(Location l)
    {
        var t = l.SourceTree?.GetText();
        if (t == null) return "";
        var line = t.Lines[l.GetLineSpan().StartLinePosition.Line].ToString().Trim();
        return line.Length > 160 ? line[..157] + "..." : line;
    }

    bool InTests(Location l) => l.SourceTree?.FilePath is string p && p.StartsWith(Path.Combine(cb.Root, "Tests") + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

    // ------------------------------------------------------------------ commands

    public async Task<object> Definition(string q)
    {
        var syms = await Resolve(q);
        return syms.Select(s => new
        {
            symbol = s.ToDisplayString(Short), kind = Kind(s),
            declared = s.Locations.Where(l => l.IsInSource).Select(l => new { at = At(l), text = LineText(l) }).ToList(),
            doc = Summary(s),
        }).ToList();
    }

    static string? Summary(ISymbol s)
    {
        var xml = s.GetDocumentationCommentXml();
        if (string.IsNullOrWhiteSpace(xml)) return null;
        var m = Regex.Match(xml, "<summary>(.*?)</summary>", RegexOptions.Singleline);
        return m.Success ? Regex.Replace(Regex.Replace(m.Groups[1].Value, "<[^>]+>", ""), @"\s+", " ").Trim() : null;
    }

    public async Task<object> References(string q, bool tests)
    {
        var syms = await Resolve(q, tests: true);
        var refs = new List<(Location Loc, bool Write, string Of)>();
        foreach (var s in syms)
            foreach (var r in await SymbolFinder.FindReferencesAsync(s, Sol))
                foreach (var loc in r.Locations)
                {
                    if (!tests && InTests(loc.Location)) continue;
                    refs.Add((loc.Location, IsWrite(loc.Location), r.Definition.ToDisplayString(Short)));
                }
        var byFile = refs.DistinctBy(r => r.Loc.SourceSpan.Start + "|" + r.Loc.SourceTree?.FilePath)
            .GroupBy(r => cb.Rel(r.Loc.SourceTree?.FilePath)).OrderBy(g => g.Key)
            .Select(g => new
            {
                file = g.Key, count = g.Count(),
                lines = g.OrderBy(r => r.Loc.SourceSpan.Start).Select(r => new { line = r.Loc.GetLineSpan().StartLinePosition.Line + 1, write = r.Write, text = LineText(r.Loc) }).ToList(),
            }).ToList();
        return new
        {
            symbol = syms.Select(s => s.ToDisplayString(Short)).Distinct().ToList(),
            declared = syms.SelectMany(s => s.Locations.Where(l => l.IsInSource)).Select(At).Distinct().ToList(),
            total = byFile.Sum(f => f.count), files = byFile,
        };
    }

    static bool IsWrite(Location l)
    {
        var node = l.SourceTree?.GetRoot().FindNode(l.SourceSpan, getInnermostNodeForTie: true);
        if (node == null) return false;
        var n = node.Parent is MemberAccessExpressionSyntax ma && ma.Name == node ? ma : node;
        return n.Parent switch
        {
            AssignmentExpressionSyntax a => a.Left == n,
            PrefixUnaryExpressionSyntax p => p.IsKind(SyntaxKind.PreIncrementExpression) || p.IsKind(SyntaxKind.PreDecrementExpression),
            PostfixUnaryExpressionSyntax => true,
            ArgumentSyntax arg => !arg.RefKindKeyword.IsKind(SyntaxKind.None) && !arg.RefKindKeyword.IsKind(SyntaxKind.InKeyword),
            _ => false,
        };
    }

    public async Task<object> Callers(string q, int depth)
    {
        var syms = await Resolve(q);
        var seen = new HashSet<ISymbol>(SymbolEqualityComparer.Default);
        async Task<List<object>> Up(ISymbol s, int d)
        {
            var list = new List<object>();
            if (d > depth || !seen.Add(s)) return list;
            foreach (var c in (await SymbolFinder.FindCallersAsync(s, Sol)).OrderBy(c => c.CallingSymbol.ToDisplayString()))
            {
                var at = c.Locations.Select(l => new { at = At(l), text = LineText(l) }).ToList();
                list.Add(new { caller = c.CallingSymbol.ToDisplayString(Short), kind = Kind(c.CallingSymbol), calls = at, callers = d < depth ? await Up(c.CallingSymbol, d + 1) : null });
            }
            return list;
        }
        var result = new List<object>();
        foreach (var s in syms) result.Add(new { symbol = s.ToDisplayString(Short), callers = await Up(s, 1) });
        return result;
    }

    public async Task<object> Callees(string q)
    {
        var syms = await Resolve(q);
        var result = new List<object>();
        foreach (var s in syms)
        {
            var calls = new List<(string Callee, string Kind, string At, string Text, bool Ours)>();
            foreach (var r in s.DeclaringSyntaxReferences)
            {
                var node = await r.GetSyntaxAsync();
                var doc = Sol.GetDocument(node.SyntaxTree);
                if (doc == null) continue;
                var model = (await doc.GetSemanticModelAsync())!;
                foreach (var n in node.DescendantNodes().Where(n => n is InvocationExpressionSyntax or ObjectCreationExpressionSyntax or ImplicitObjectCreationExpressionSyntax))
                {
                    var target = model.GetSymbolInfo(n).Symbol ?? model.GetSymbolInfo(n).CandidateSymbols.FirstOrDefault();
                    if (target == null) continue;
                    var loc = n.GetLocation();
                    calls.Add((target.OriginalDefinition.ToDisplayString(Short), Kind(target), At(loc), LineText(loc), target.Locations.Any(l => l.IsInSource)));
                }
            }
            result.Add(new
            {
                symbol = s.ToDisplayString(Short),
                ours = calls.Where(c => c.Ours).GroupBy(c => c.Callee).Select(g => new { callee = g.Key, kind = g.First().Kind, count = g.Count(), first = g.First().At }).ToList(),
                library = calls.Where(c => !c.Ours).GroupBy(c => c.Callee).Select(g => new { callee = g.Key, count = g.Count() }).OrderByDescending(x => x.count).Take(40).ToList(),
            });
        }
        return result;
    }

    public async Task<object> Implementations(string q)
    {
        var syms = await Resolve(q);
        var result = new List<object>();
        foreach (var s in syms)
        {
            var found = new List<ISymbol>();
            if (s is INamedTypeSymbol t)
            {
                if (t.TypeKind == TypeKind.Interface)
                {
                    found.AddRange(await SymbolFinder.FindImplementationsAsync(t, Sol, transitive: true));
                    found.AddRange(await SymbolFinder.FindDerivedInterfacesAsync(t, Sol, transitive: true));
                }
                else found.AddRange(await SymbolFinder.FindDerivedClassesAsync(t, Sol, transitive: true));
            }
            else
            {
                found.AddRange(await SymbolFinder.FindOverridesAsync(s, Sol));
                found.AddRange(await SymbolFinder.FindImplementationsAsync(s, Sol));
            }
            result.Add(new
            {
                symbol = s.ToDisplayString(Short),
                count = found.Count,
                implementations = found.Distinct<ISymbol>(SymbolEqualityComparer.Default).OrderBy(x => x.ToDisplayString()).Select(Describe).ToList(),
            });
        }
        return result;
    }

    public async Task<object> Rename(string q, string newName, bool apply, bool force)
    {
        if (!SyntaxFacts.IsValidIdentifier(newName)) throw new ArgumentException($"'{newName}' isn't a valid C# name");
        var syms = await Resolve(q);
        var s = syms[0];
        if (!s.Locations.All(l => l.IsInSource)) throw new ArgumentException($"{s.ToDisplayString(Short)} isn't declared in the game's code (it's from a library)");
        var before = Sol;
        var errorsBefore = await Errors(before);
        var after = await Renamer.RenameSymbolAsync(before, s, new SymbolRenameOptions(RenameOverloads: syms.Count > 1), newName);
        var changes = new List<(Document Old, Document New, List<TextChange> Edits)>();
        foreach (var pc in after.GetChanges(before).GetProjectChanges())
            foreach (var id in pc.GetChangedDocuments())
            {
                var o = before.GetDocument(id)!; var n = after.GetDocument(id)!;
                var edits = (await n.GetTextChangesAsync(o)).ToList();
                if (edits.Count > 0) changes.Add((o, n, edits));
            }
        foreach (var (o, _, _) in changes)
            if (o.FilePath == null || !Path.GetFullPath(o.FilePath).StartsWith(cb.Root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException($"the rename would change {o.FilePath ?? "generated code"}, outside the project: refused");
        var errorsAfter = await Errors(after);
        var newErrors = errorsAfter.Except(errorsBefore).ToList();
        var hunks = new List<object>();
        foreach (var (o, n, edits) in changes)
        {
            var ot = await o.GetTextAsync(); var nt = await n.GetTextAsync();
            var lines = edits.Select(e => ot.Lines.GetLineFromPosition(e.Span.Start).LineNumber).Distinct().OrderBy(x => x).ToList();
            hunks.Add(new
            {
                file = cb.Rel(o.FilePath), edits = edits.Count,
                lines = lines.Take(40).Select(ln => new { line = ln + 1, before = ot.Lines[ln].ToString().Trim(), after = nt.Lines[Math.Min(ln, nt.Lines.Count - 1)].ToString().Trim() }).ToList(),
            });
        }
        bool applied = false;
        if (apply)
        {
            if (newErrors.Count > 0 && !force)
                return new { symbol = s.ToDisplayString(Short), newName, applied, refused = "the rename would add compile errors (force to apply anyway)", newErrors, files = hunks };
            foreach (var (o, n, _) in changes)
            {
                var path = o.FilePath!;
                var orig = File.ReadAllBytes(path);
                bool bom = orig.Length >= 3 && orig[0] == 0xEF && orig[1] == 0xBB && orig[2] == 0xBF;
                var text = (await n.GetTextAsync()).ToString();
                File.WriteAllText(path, text, new System.Text.UTF8Encoding(bom));   // Roslyn keeps the file's own line endings
            }
            cb.Refresh();
            applied = true;
        }
        return new { symbol = s.ToDisplayString(Short), newName, applied, filesChanged = changes.Count, edits = changes.Sum(c => c.Edits.Count), newErrors, files = hunks };
    }

    async Task<List<string>> Errors(Solution sol)
    {
        var list = new List<string>();
        foreach (var p in sol.Projects)
        {
            var c = await p.GetCompilationAsync();
            if (c == null) continue;
            list.AddRange(c.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).Select(d => $"{d.Id} {d.GetMessage()}"));
        }
        return list;
    }

    public async Task<object> Diagnostics(bool tests, bool warnings)
    {
        var p = Sol.GetProject(tests ? cb.Tests : cb.Engine)!;
        var c = (await p.GetCompilationAsync())!;
        var all = c.GetDiagnostics().Where(d => d.Severity >= DiagnosticSeverity.Warning && !d.IsSuppressed).ToList();
        var errors = all.Where(d => d.Severity == DiagnosticSeverity.Error).ToList();
        var warns = all.Where(d => d.Severity == DiagnosticSeverity.Warning).ToList();
        object Row(Diagnostic d) => new { id = d.Id, at = d.Location.IsInSource ? At(d.Location) : "(project)", message = d.GetMessage() };
        return new
        {
            project = p.Name, errors = errors.Count, warnings = warns.Count,
            error_list = errors.Take(80).Select(Row).ToList(),
            warning_ids = warns.GroupBy(d => d.Id).OrderByDescending(g => g.Count()).Select(g => new { id = g.Key, count = g.Count(), example = g.First().GetMessage(), at = At(g.First().Location) }).ToList(),
            warning_list = warnings ? warns.Take(120).Select(Row).ToList() : null,
            notes = cb.Notes,
        };
    }

    public async Task<object> StackTrace(string trace)
    {
        var comps = await Compilations();
        var frames = new List<object>();
        foreach (Match m in Regex.Matches(trace, @"at\s+([\w.`+<>$]+)\.([\w<>$`|]+)(?:\[[^\]]*\])?\(([^)]*)\)(?:\s+in\s+(.+?):line\s+(\d+))?"))
        {
            string typeName = m.Groups[1].Value, method = m.Groups[2].Value, args = m.Groups[3].Value;
            // Compiler-made names: <Update>b__12_0 (a lambda in Update), Type.<Load>d__5.MoveNext() (an iterator or async
            // method), <>c / <>c__DisplayClass (lambda holders), <Main>$ (top-level code).
            var inner = Regex.Match(method, @"^<([^>]+)>");
            string wanted = inner.Success ? inner.Groups[1].Value : method;
            var segs = Regex.Split(typeName, @"[.+]").ToList();
            bool compilerMade = inner.Success;
            while (segs.Count > 1)
            {
                var sm = Regex.Match(segs[^1], @"^<([^>]*)>(d__\d+|c__DisplayClass[\d_]+|c)?$");
                if (!sm.Success) break;
                if (sm.Groups[1].Value.Length > 0) wanted = sm.Groups[1].Value;
                segs.RemoveAt(segs.Count - 1);
                compilerMade = true;
            }
            // The printed name doesn't say which dots are namespaces and which are nesting: try each split.
            INamedTypeSymbol? type = null;
            string metadataName = string.Join(".", segs);
            for (int nested = 0; nested < segs.Count && type == null; nested++)
            {
                metadataName = string.Join(".", segs.Take(segs.Count - nested)) + string.Concat(segs.Skip(segs.Count - nested).Select(x => "+" + x));
                type = comps.Select(c => c.GetTypeByMetadataName(metadataName)).FirstOrDefault(t => t != null);
            }
            int argc = args.Trim().Length == 0 ? 0 : args.Split(',').Length;
            var methods = type?.GetMembers().Where(x => x.Name == wanted || (wanted == "Main" && x.Name == "<Main>$") || (wanted == ".ctor" && x is IMethodSymbol { MethodKind: MethodKind.Constructor })).ToList() ?? new();
            var best = methods.OfType<IMethodSymbol>().OrderBy(x => Math.Abs(x.Parameters.Length - argc)).Cast<ISymbol>().Concat(methods.Where(x => x is not IMethodSymbol)).FirstOrDefault();
            var loc = best?.Locations.FirstOrDefault(l => l.IsInSource);
            frames.Add(new
            {
                frame = m.Value.Trim(),
                ours = loc != null,
                declared = loc == null ? null : At(loc),
                text = loc == null ? null : LineText(loc),
                line_in_trace = m.Groups[4].Success ? $"{cb.Rel(m.Groups[4].Value)}:{m.Groups[5].Value}" : null,
                lambda_or_async = compilerMade,
            });
        }
        if (frames.Count == 0) throw new ArgumentException("no stack frames found (expected lines like 'at Namespace.Type.Method(args)')");
        return frames;
    }

    /// <summary>Internal and private types and members that nothing in the engine or tests uses.</summary>
    public async Task<object> Unused()
    {
        var comps = await Compilations();
        var used = new HashSet<ISymbol>(SymbolEqualityComparer.Default);
        foreach (var c in comps)
            foreach (var tree in c.SyntaxTrees)
            {
                var model = c.GetSemanticModel(tree);
                foreach (var n in tree.GetRoot().DescendantNodes())
                {
                    if (n is not (IdentifierNameSyntax or GenericNameSyntax or ObjectCreationExpressionSyntax or ImplicitObjectCreationExpressionSyntax or ConstructorInitializerSyntax or ElementAccessExpressionSyntax or BinaryExpressionSyntax or PrefixUnaryExpressionSyntax or ConversionOperatorDeclarationSyntax)) continue;
                    var info = model.GetSymbolInfo(n);
                    foreach (var s in info.CandidateSymbols.Prepend(info.Symbol))
                    {
                        if (s == null) continue;
                        used.Add(s.OriginalDefinition);
                        if (s is IMethodSymbol { ReducedFrom: { } r }) used.Add(r.OriginalDefinition);
                        if (s.ContainingType != null) used.Add(s.ContainingType.OriginalDefinition);
                    }
                }
            }
        var engine = comps[0];
        var rows = new List<object>();
        // Scenario scripts read values by name through Probe (reflection, public or not): a name used there counts as used.
        string scen = Path.Combine(cb.Root, "Art", "scenarios");
        var scriptWords = Directory.Exists(scen)
            ? Directory.EnumerateFiles(scen, "*.txt", SearchOption.AllDirectories).SelectMany(f => Regex.Matches(File.ReadAllText(f), @"[A-Za-z_]\w*").Select(x => x.Value)).ToHashSet(StringComparer.OrdinalIgnoreCase)
            : new HashSet<string>();
        string[] probeRoots = { "GameScene", "Player", "ThirdPersonCamera", "GameSettings", "Tunables", "Probe", "Enemy", "Clock" };
        foreach (var s in Declared(engine))
        {
            if (s.Locations.All(l => !l.IsInSource)) continue;
            if (Effective(s) is not (Accessibility.Private or Accessibility.Internal)) continue;   // public API: levels, settings and probes reach some by name
            if (used.Contains(s)) continue;
            if (s is IMethodSymbol ms && (ms.IsOverride || ms.MethodKind is MethodKind.StaticConstructor or MethodKind.Destructor or MethodKind.UserDefinedOperator or MethodKind.Conversion or MethodKind.PropertyGet or MethodKind.PropertySet or MethodKind.EventAdd or MethodKind.EventRemove
                || ms.Name is "Main" or "<Main>$" || ms.ExplicitInterfaceImplementations.Length > 0 || IsInterfaceImpl(ms)
                || ms.GetAttributes().Any(a => a.AttributeClass?.Name is "UnmanagedCallersOnlyAttribute" or "FactAttribute" or "TheoryAttribute" or "ModuleInitializerAttribute"))) continue;
            if (s is IMethodSymbol { MethodKind: MethodKind.Constructor } ctor && ctor.Parameters.Length == 0) continue;   // made by new(), serializers, reflection
            if (s is IPropertySymbol ps && (ps.IsOverride || IsInterfaceImpl(ps))) continue;
            if (s is IFieldSymbol { ContainingType.TypeKind: TypeKind.Enum }) continue;
            if (s.ContainingType is { } ct && used.Contains(ct) == false && s is not INamedTypeSymbol) continue;   // the whole type is reported instead
            if (s is not INamedTypeSymbol && scriptWords.Contains(s.Name)) continue;
            var loc = s.Locations.First(l => l.IsInSource);
            bool reflection = probeRoots.Contains(s.ContainingType?.Name) || s.GetAttributes().Any(a => a.AttributeClass?.Name?.StartsWith("Json") == true);
            rows.Add(new { symbol = s.ToDisplayString(Short), kind = Kind(s), at = At(loc), text = LineText(loc), confidence = reflection ? "check (scenario probes can read it by name)" : "unused" });
        }
        return new { count = rows.Count, note = "public members are left out (levels, settings and probes reach some by name); struct layouts and P/Invoke fields may also be needed though unreferenced", unused = rows };
    }

    /// <summary>How visible it really is: a public member of an internal class is internal.</summary>
    static Accessibility Effective(ISymbol s)
    {
        var a = Accessibility.Public;
        for (ISymbol? x = s; x != null && x is not INamespaceSymbol; x = x.ContainingSymbol)
        {
            var d = x.DeclaredAccessibility;
            if (d is Accessibility.Private or Accessibility.ProtectedAndInternal) return Accessibility.Private;
            if (d is Accessibility.Internal) a = Accessibility.Internal;
            if (d is Accessibility.Protected or Accessibility.ProtectedOrInternal && a == Accessibility.Public) a = Accessibility.Protected;
        }
        return a;
    }

    static bool IsInterfaceImpl(ISymbol s) => s.ContainingType?.AllInterfaces.SelectMany(i => i.GetMembers()).Any(m => SymbolEqualityComparer.Default.Equals(s.ContainingType.FindImplementationForInterfaceMember(m), s)) == true;

    public async Task<object> Symbols(string query)
    {
        var all = (await Compilations()).SelectMany(Declared).Where(s => s.Locations.Any(l => l.IsInSource)).ToList();
        int Score(ISymbol s)
        {
            string n = s.Name;
            if (n == query) return 100;
            if (n.Equals(query, StringComparison.OrdinalIgnoreCase)) return 95;
            if (n.StartsWith(query, StringComparison.OrdinalIgnoreCase)) return 80;
            if (n.Contains(query, StringComparison.OrdinalIgnoreCase)) return 60;
            string humps = new(n.Where(char.IsUpper).ToArray());
            if (humps.StartsWith(query, StringComparison.OrdinalIgnoreCase)) return 50;
            int i = 0; foreach (char ch in n) if (i < query.Length && char.ToLowerInvariant(ch) == char.ToLowerInvariant(query[i])) i++;
            return i == query.Length ? 30 : 0;
        }
        return all.Select(s => (s, score: Score(s))).Where(x => x.score > 0)
            .OrderByDescending(x => x.score).ThenBy(x => x.s.Name.Length).ThenBy(x => x.s.ToDisplayString())
            .DistinctBy(x => x.s.ToDisplayString() + x.s.Kind).Take(40)
            .Select(x => new { symbol = x.s.ToDisplayString(Short), kind = Kind(x.s), at = At(x.s.Locations.First(l => l.IsInSource)), doc = Summary(x.s) }).ToList();
    }
}
