using System.Diagnostics;
using System.Text.Json;
using RelicRoslyn;

// RelicRoslyn: compiler-accurate C# code tools for the relic MCP.
//   RelicRoslyn <command> [args...]      one command, JSON on stdout
//   RelicRoslyn serve                    one JSON request per stdin line ({"cmd": "...", "args": [...]}), one JSON
//                                        reply per stdout line; the workspace stays loaded and picks up edits on disk
// Commands: definition <q> | references <q> [--include-tests] | callers <q> [--depth N] | callees <q>
//           implementations <q> | rename <q> <newName> [--apply] [--force] | diagnostics [--tests] [--warnings]
//           stacktrace <text> | unused | symbols <query>
// <q> is a symbol (Member, Type.Member, Namespace.Type.Member) or a place: File.cs:line[:col].

var json = new JsonSerializerOptions { WriteIndented = false };
CodeBase? cb = null;

async Task<object> Run(string[] a)
{
    if (a.Length == 0) throw new ArgumentException("commands: definition, references, callers, callees, implementations, rename, diagnostics, stacktrace, unused, symbols");
    var sw = Stopwatch.StartNew();
    bool fresh = cb == null;
    cb ??= new CodeBase(CodeBase.FindRoot());
    if (!fresh) cb.Refresh();
    var c = new Commands(cb);
    string Need(int i, string what) => a.Length > i ? a[i] : throw new ArgumentException($"{a[0]} needs {what}");
    int depth = Array.IndexOf(a, "--depth") is int di && di > 0 && di + 1 < a.Length && int.TryParse(a[di + 1], out int dv) ? Math.Clamp(dv, 1, 4) : 1;
    object result = a[0] switch
    {
        "definition" => await c.Definition(Need(1, "a symbol")),
        "references" => await c.References(Need(1, "a symbol"), a.Contains("--include-tests")),
        "callers" => await c.Callers(Need(1, "a method"), depth),
        "callees" => await c.Callees(Need(1, "a method")),
        "implementations" => await c.Implementations(Need(1, "a type or member")),
        "rename" => await c.Rename(Need(1, "a symbol"), Need(2, "a new name"), a.Contains("--apply"), a.Contains("--force")),
        "diagnostics" => await c.Diagnostics(a.Contains("--tests"), a.Contains("--warnings")),
        "stacktrace" => await c.StackTrace(string.Join(" ", a.Skip(1))),
        "unused" => await c.Unused(),
        "symbols" => await c.Symbols(Need(1, "a search")),
        _ => throw new ArgumentException($"don't know '{a[0]}'"),
    };
    return new { ok = true, ms = sw.ElapsedMilliseconds, loaded = fresh, result };
}

object Fail(Exception e) => e switch
{
    _ when e.GetType().Name == "Ambiguous" => new { ok = false, error = e.Message, candidates = e.GetType().GetField("Candidates")!.GetValue(e) },
    _ => new { ok = false, error = e.Message, where = e.GetType().Name },
};

if (args.Length > 0 && args[0] == "serve")
{
    string? line;
    while ((line = Console.In.ReadLine()) != null)
    {
        object reply;
        try
        {
            using var doc = JsonDocument.Parse(line);
            var cmd = doc.RootElement.GetProperty("cmd").GetString()!;
            var rest = doc.RootElement.TryGetProperty("args", out var ar) ? ar.EnumerateArray().Select(x => x.GetString() ?? "").ToArray() : Array.Empty<string>();
            reply = await Run(rest.Prepend(cmd).ToArray());
        }
        catch (Exception e) { reply = Fail(e); }
        Console.Out.WriteLine(JsonSerializer.Serialize(reply, json));
        Console.Out.Flush();
    }
    return 0;
}

try { Console.WriteLine(JsonSerializer.Serialize(await Run(args), json)); return 0; }
catch (Exception e) { Console.WriteLine(JsonSerializer.Serialize(Fail(e), json)); return 1; }
