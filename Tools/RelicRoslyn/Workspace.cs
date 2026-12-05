using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;

namespace RelicRoslyn;

/// <summary>
/// The game's code as a Roslyn workspace that mirrors the real build: project RelicEngine (every .cs outside bin, obj,
/// Tests, Tools and Art, the build's own generated global usings and assembly attributes such as InternalsVisibleTo,
/// nullable on, unsafe allowed, the net8.0 reference assemblies and Raylib-cs) and project RelicEngine.Tests (Tests/,
/// referencing the engine and xunit). Files edited on disk since the last call are picked up before each command.
/// </summary>
sealed class CodeBase
{
    public readonly string Root;
    public AdhocWorkspace Ws { get; private set; } = null!;
    public ProjectId Engine { get; private set; } = null!;
    public ProjectId Tests { get; private set; } = null!;
    readonly Dictionary<string, (DateTime Stamp, DocumentId Id)> files = new(StringComparer.OrdinalIgnoreCase);
    public readonly List<string> Notes = new();

    static readonly string[] Skip = { "bin", "obj", "Tests", "Tools", "Art", ".git", ".vs", "build", "LevelBackups", "research_notes", "reports", "Content", "Native" };
    static readonly string[] DefaultUsings = { "System", "System.Collections.Generic", "System.IO", "System.Linq", "System.Net.Http", "System.Threading", "System.Threading.Tasks" };

    public Solution Solution => Ws.CurrentSolution;
    List<AnalyzerReference> Generators = new();

    /// <summary>Warnings the SDK switches off by default (NoWarn 1701;1702: assembly version unification).</summary>
    static readonly Dictionary<string, ReportDiagnostic> SdkNoWarn = new() { ["CS1701"] = ReportDiagnostic.Suppress, ["CS1702"] = ReportDiagnostic.Suppress };

    sealed class Loader : IAnalyzerAssemblyLoader
    {
        public static readonly Loader Instance = new();
        public void AddDependencyLocation(string fullPath) { }
        public System.Reflection.Assembly LoadFromPath(string fullPath) => System.Reflection.Assembly.LoadFrom(fullPath);
    }

    public CodeBase(string root) { Root = root; Load(); }

    public static string FindRoot()
    {
        foreach (var start in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
            for (var d = new DirectoryInfo(start); d != null; d = d.Parent)
                if (File.Exists(Path.Combine(d.FullName, "RelicEngine.csproj"))) return d.FullName;
        throw new InvalidOperationException("can't find RelicEngine.csproj above the current folder");
    }

    IEnumerable<string> EngineFiles()
    {
        foreach (var f in Directory.EnumerateFiles(Root, "*.cs", SearchOption.TopDirectoryOnly)) yield return f;
        foreach (var dir in Directory.EnumerateDirectories(Root))
        {
            // MSBuild's default excludes skip every folder starting with "." (.claude/worktrees holds whole copies of the repo)
            if (Skip.Contains(Path.GetFileName(dir), StringComparer.OrdinalIgnoreCase) || Path.GetFileName(dir).StartsWith('.')) continue;
            foreach (var f in Directory.EnumerateFiles(dir, "*.cs", SearchOption.AllDirectories))
                if (!f.Split(Path.DirectorySeparatorChar).Any(p => p is "bin" or "obj")) yield return f;
        }
    }

    IEnumerable<string> TestFiles()
    {
        string t = Path.Combine(Root, "Tests");
        if (!Directory.Exists(t)) yield break;
        foreach (var f in Directory.EnumerateFiles(t, "*.cs", SearchOption.AllDirectories))
            if (!f.Split(Path.DirectorySeparatorChar).Any(p => p is "bin" or "obj")) yield return f;
    }

    List<MetadataReference> FrameworkRefs()
    {
        // The net8.0 reference assemblies the real build compiles against (so diagnostics match it); else the runtime's own.
        string packs = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".nuget", "packages", "microsoft.netcore.app.ref");
        var dir = Directory.Exists(packs)
            ? Directory.GetDirectories(packs, "8.*").OrderByDescending(d => Version.TryParse(Path.GetFileName(d), out var v) ? v : new Version()).Select(d => Path.Combine(d, "ref", "net8.0")).FirstOrDefault(Directory.Exists)
            : null;
        if (dir == null)
        {
            var shared = Directory.GetDirectories(@"C:\Program Files\dotnet\packs\Microsoft.NETCore.App.Ref", "8.*").Select(d => Path.Combine(d, "ref", "net8.0")).FirstOrDefault(Directory.Exists);
            dir = shared;
        }
        if (dir != null)
        {
            // The pack's source generators too ([GeneratedRegex], [LibraryImport]...), the way the real build runs them.
            string an = Path.GetFullPath(Path.Combine(dir, "..", "..", "analyzers", "dotnet", "cs"));
            Generators = Directory.Exists(an) ? Directory.GetFiles(an, "*.dll").Select(f => (AnalyzerReference)new AnalyzerFileReference(f, Loader.Instance)).ToList() : new();
            return Directory.GetFiles(dir, "*.dll").Select(f => (MetadataReference)MetadataReference.CreateFromFile(f)).ToList();
        }
        Notes.Add("no net8.0 reference assemblies found: using the running runtime's, so diagnostics may differ a little from the real build");
        return ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator).Select(f => (MetadataReference)MetadataReference.CreateFromFile(f)).ToList();
    }

    MetadataReference? Optional(string path, string why)
    {
        if (File.Exists(path)) return MetadataReference.CreateFromFile(path);
        Notes.Add($"missing {Path.GetRelativePath(Root, path)} ({why}): build first for exact results");
        return null;
    }

    void Load()
    {
        Ws = new AdhocWorkspace();
        files.Clear();
        Notes.Clear();
        var fw = FrameworkRefs();
        var parse = new CSharpParseOptions(LanguageVersion.CSharp12);
        var engineRefs = new List<MetadataReference>(fw);
        if (Optional(Path.Combine(Root, "bin", "Debug", "net8.0", "Raylib-cs.dll"), "raylib") is { } rl) engineRefs.Add(rl);

        Engine = ProjectId.CreateNewId("RelicEngine");
        var engine = ProjectInfo.Create(Engine, VersionStamp.Create(), "RelicEngine", "RelicEngine", LanguageNames.CSharp,
            compilationOptions: new CSharpCompilationOptions(OutputKind.ConsoleApplication, nullableContextOptions: NullableContextOptions.Enable, allowUnsafe: true, specificDiagnosticOptions: SdkNoWarn),
            parseOptions: parse, metadataReferences: engineRefs, analyzerReferences: Generators);
        var sol = Ws.CurrentSolution.AddProject(engine);
        foreach (var f in EngineFiles()) sol = AddFile(sol, Engine, f);
        sol = AddGenerated(sol, Engine, Path.Combine(Root, "obj", "Debug", "net8.0"), "RelicEngine",
            DefaultUsings, "[assembly: System.Runtime.CompilerServices.InternalsVisibleTo(\"RelicEngine.Tests\")]");

        Tests = ProjectId.CreateNewId("RelicEngine.Tests");
        string tbin = Path.Combine(Root, "Tests", "bin", "Debug", "net8.0");
        var testRefs = new List<MetadataReference>(fw);
        if (engineRefs.Count > fw.Count) testRefs.Add(engineRefs[^1]);
        foreach (var x in new[] { "xunit.core.dll", "xunit.assert.dll", "xunit.abstractions.dll" })
            if (Optional(Path.Combine(tbin, x), "the tests' xunit") is { } r) testRefs.Add(r);
        var tests = ProjectInfo.Create(Tests, VersionStamp.Create(), "RelicEngine.Tests", "RelicEngine.Tests", LanguageNames.CSharp,
            compilationOptions: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable, specificDiagnosticOptions: SdkNoWarn),
            parseOptions: parse, metadataReferences: testRefs, projectReferences: new[] { new ProjectReference(Engine) }, analyzerReferences: Generators);
        sol = sol.AddProject(tests);
        foreach (var f in TestFiles()) sol = AddFile(sol, Tests, f);
        sol = AddGenerated(sol, Tests, Path.Combine(Root, "Tests", "obj", "Debug", "net8.0"), "RelicEngine.Tests", DefaultUsings, null);
        if (!Ws.TryApplyChanges(sol)) throw new InvalidOperationException("couldn't build the workspace");
    }

    Solution AddFile(Solution sol, ProjectId p, string path)
    {
        var id = DocumentId.CreateNewId(p, path);
        files[path] = (File.GetLastWriteTimeUtc(path), id);
        return sol.AddDocument(DocumentInfo.Create(id, Path.GetFileName(path), filePath: path, loader: TextLoader.From(TextAndVersion.Create(Read(path), VersionStamp.Create(), path))));
    }

    /// <summary>The build's generated global usings and assembly attributes (InternalsVisibleTo...), or stand-ins.</summary>
    static Solution AddGenerated(Solution sol, ProjectId p, string objDir, string asm, string[] usings, string? ivt)
    {
        string g = Path.Combine(objDir, asm + ".GlobalUsings.g.cs"), a = Path.Combine(objDir, asm + ".AssemblyInfo.cs");
        Solution Add(Solution s, string name, string text) => s.AddDocument(DocumentInfo.Create(DocumentId.CreateNewId(p), name, filePath: null,
            loader: TextLoader.From(TextAndVersion.Create(SourceText.From(text), VersionStamp.Create()))));
        sol = Add(sol, asm + ".GlobalUsings.g.cs", File.Exists(g) ? File.ReadAllText(g) : string.Join("\n", usings.Select(u => $"global using global::{u};")));
        if (File.Exists(a)) sol = Add(sol, asm + ".AssemblyInfo.cs", File.ReadAllText(a));
        else if (ivt != null) sol = Add(sol, asm + ".AssemblyInfo.cs", ivt);
        return sol;
    }

    public static SourceText Read(string path)
    {
        var bytes = File.ReadAllBytes(path);
        bool bom = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF;
        return SourceText.From(bytes, bytes.Length, bom ? new UTF8Encoding(true) : new UTF8Encoding(false), canBeEmbedded: false);
    }

    /// <summary>Picks up edits made on disk since the last command: changed files are re-read; added or removed files reload it all.</summary>
    public void Refresh()
    {
        var now = new HashSet<string>(EngineFiles().Concat(TestFiles()), StringComparer.OrdinalIgnoreCase);
        if (!now.SetEquals(files.Keys)) { Load(); return; }
        var sol = Ws.CurrentSolution;
        bool changed = false;
        foreach (var (path, (stamp, id)) in files.ToList())
        {
            var t = File.GetLastWriteTimeUtc(path);
            if (t == stamp) continue;
            sol = sol.WithDocumentText(id, Read(path));
            files[path] = (t, id);
            changed = true;
        }
        if (changed && !Ws.TryApplyChanges(sol)) Load();
    }

    public string Rel(string? path) => path == null ? "(generated)" : Path.GetRelativePath(Root, path).Replace('\\', '/');
}
