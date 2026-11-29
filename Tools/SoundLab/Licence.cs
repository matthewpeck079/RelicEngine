namespace SoundLab;

/// <summary>
/// The lab only ever opens plugins listed in Tools/SoundLab/licensed.txt: the ones you own a licence for.
/// Anything else is refused before its file is even loaded, because loading a plugin can run its licence check
/// (pop-ups, demo timers starting). A line is a plugin's file name ("ValhallaRoom"), or "File / Class" for one
/// plugin inside a shell that holds many (Waves' WaveShell): a bare file name doesn't open a shell's plugins,
/// since each of those is licensed on its own. The list is yours to edit; nothing in the lab adds to it.
/// </summary>
static class Licence
{
    public static readonly string FilePath = Locate();

    static string Locate()
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d != null; d = d.Parent)
            if (File.Exists(Path.Combine(d.FullName, "SoundLab.csproj"))) return Path.Combine(d.FullName, "licensed.txt");
        return Path.Combine(AppContext.BaseDirectory, "licensed.txt");
    }

    static List<(string File, string? Class)> Entries() => File.Exists(FilePath)
        ? File.ReadAllLines(FilePath).Select(l => l.Split('#')[0].Trim()).Where(l => l.Length > 0)
            .Select(l => l.Split(" / ", 2) is var p && p.Length == 2 ? (p[0].Trim(), (string?)p[1].Trim()) : (l, null)).ToList()
        : new();

    static bool Same(string a, string b) => a.Equals(b, StringComparison.OrdinalIgnoreCase);

    /// <summary>May this module's file be loaded at all? (Some line names it.)</summary>
    public static bool FileAllowed(string vst3) => Entries().Any(e => Same(e.File, Path.GetFileNameWithoutExtension(vst3)));

    /// <summary>May this class be made? A bare line covers a module with one plugin; a shell needs "File / Class".</summary>
    public static bool Allowed(string vst3, string className, int classesInModule)
    {
        string f = Path.GetFileNameWithoutExtension(vst3);
        var mine = Entries().Where(e => Same(e.File, f)).ToList();
        return mine.Any(e => e.Class == "*" || (e.Class != null ? Same(e.Class, className) : classesInModule <= 1));
    }

    public static void CheckFile(string vst3)
    {
        if (!FileAllowed(vst3))
            throw new UnauthorizedAccessException($"'{Path.GetFileNameWithoutExtension(vst3)}' isn't in {FilePath}, so it wasn't opened. " +
                                                  "Add its name there (one per line) only if you own a licence for it.");
    }

    public static void CheckClass(string vst3, string className, int classesInModule)
    {
        if (!Allowed(vst3, className, classesInModule))
            throw new UnauthorizedAccessException($"'{className}' is one of {classesInModule} plugins in '{Path.GetFileNameWithoutExtension(vst3)}' and isn't listed on its own in {FilePath}. " +
                                                  $"Add the line '{Path.GetFileNameWithoutExtension(vst3)} / {className}' only if you own a licence for it.");
    }
}
