using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Raylib_cs;
using static Raylib_cs.Raylib;

namespace RelicEngine.Game;

/// <summary>
/// Every shader is loaded through here, so a GLSL mistake is loud. raylib only logs a warning and hands back its own
/// plain shader (or none), and the game draws on with flat colors. Here a failed shader prints raylib's GLSL error
/// line to stderr and fails background runs (scenario, shots, profile: exit 1); in the live window it goes in the
/// corner note instead, so a typo in an edit shows where you're looking.
/// </summary>
public static class ShaderCheck
{
    /// <summary>Scenarios ("shaders reload typo"): every shader built from now on gets a GLSL typo, to prove a broken
    /// shader fails the run.</summary>
    internal static bool Typo;

    static bool hooked;
    static List<string>? capturing;          // raylib's SHADER warnings while a load is running

    /// <summary>LoadShaderFromMemory, failing loud. name says which shader in the error.</summary>
    public static Shader Load(string name, string? vs, string? fs)
    {
        if (!hooked) { hooked = true; Hook(); }
        if (Typo) fs = (fs ?? "#version 330\nout vec4 finalColor;\nvoid main() { finalColor = vec4(1.0); }") + "\nthis is a typo";
        capturing = new List<string>();
        Shader s = LoadShaderFromMemory(vs, fs);
        var warnings = capturing;
        capturing = null;
        // A shader that didn't compile comes back as raylib's default one, or with no id and no locations at all.
        if (s.Id != Rlgl.GetShaderIdDefault() && !NoLocations(s) && warnings.Count == 0) return s;
        string line = warnings.FirstOrDefault(w => w.Contains("error", StringComparison.OrdinalIgnoreCase))
                      ?? warnings.FirstOrDefault() ?? "raylib gave back its default shader";
        string message = $"shader {name} didn't build: {line.Replace('\n', ' ').Trim()}";
        Console.Error.WriteLine("ERROR: " + message);
        if (LiveReload.On) LiveReload.Note(message.Length > 140 ? message[..140] + "..." : message);
        else Environment.ExitCode = 1;
        // Draw on with raylib's plain shader: the half-made one (no locations) crashes the first draw that uses it.
        UnloadShader(s);
        unsafe { return new Shader { Id = Rlgl.GetShaderIdDefault(), Locs = Rlgl.GetShaderLocsDefault() }; }
    }

    static unsafe bool NoLocations(Shader s) => s.Locs == null;

    static unsafe void Hook() => SetTraceLogCallback(&Log);

    // raylib's log, printed as raylib prints it (other tools read these lines), and shader failures kept while loading.
    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
    static unsafe void Log(int level, sbyte* text, sbyte* args)
    {
        string message = Logging.GetLogMessage((nint)text, (nint)args);
        // (Only compile and link failures: a uniform the GLSL doesn't use is a warning too, and harmless.)
        if (capturing != null && level >= (int)TraceLogLevel.Warning && message.StartsWith("SHADER:")
            && (message.Contains("compile", StringComparison.OrdinalIgnoreCase) || message.Contains("link", StringComparison.OrdinalIgnoreCase)
                || message.Contains("default shader", StringComparison.OrdinalIgnoreCase)))
            capturing.Add(message);
        string prefix = (TraceLogLevel)level switch
        {
            TraceLogLevel.Trace => "TRACE", TraceLogLevel.Debug => "DEBUG", TraceLogLevel.Info => "INFO",
            TraceLogLevel.Warning => "WARNING", TraceLogLevel.Error => "ERROR", TraceLogLevel.Fatal => "FATAL", _ => "",
        };
        Console.WriteLine($"{prefix}: {message}");
    }
}
