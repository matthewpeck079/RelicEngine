using System.Numerics;
using RelicEngine.Core;
using RelicEngine.Game;

namespace RelicEngine.Editor;

/// <summary>Where the self-test put things in the level it builds from nothing.</summary>
internal sealed record SelfTestLevel(string File, Vector3 Spawn, Vector3 Ammo, Vector3 Zone, string ZoneText, Vector3 Arch,
                                     Vector3 ClimbBlock, Vector3 PlainBlock, Vector3 Wall, Vector3 Exit, string ExitLevel,
                                     List<string> Problems);

public sealed partial class EditorScene
{
    /// <summary>
    /// Builds a level from a blank one the way a person would: picks pictures from the Add panel,
    /// places them, and flips properties in the inspector. Then opens it in the game.
    /// </summary>
    internal SelfTestLevel BuildSelfTestLevel(List<string> log)
    {
        OpenLevel("");
        dialog = Dialog.None;
        L.Name = "Self-test";

        PaletteEntry? Find(string title)
        {
            for (int t = 0; t < Palette.Tabs.Length; t++)
                if (Palette.For(t, L).FirstOrDefault(e => e.Title == title) is PaletteEntry e) return e;
            return null;
        }
        bool Put(string title, Vector3 at)
        {
            if (Find(title) is not PaletteEntry e) { log.Add($"FAIL  Add panel has \"{title}\""); return false; }
            Place(e, at, false);
            log.Add($"      placed {title} ({EditorSession.Selection.Count} piece{(EditorSession.Selection.Count == 1 ? "" : "s")})");
            return true;
        }

        var spawn = new Vector3(0, 0, -8);
        var ammo = new Vector3(4, 0, -8);
        var zone = new Vector3(-8, 0, -4);
        var arch = new Vector3(8, 0, -4);
        var climbBlock = new Vector3(-8, 0, 6);
        var plainBlock = new Vector3(-13, 0, 6);
        var wall = new Vector3(6, 0, 6);
        var exit = new Vector3(0, 0, -17);
        const string zoneText = "Self-test: the event zone works.";
        const string exitLevel = "jungle_level.json";

        Put("Player start", spawn);
        Put("Ammo", ammo);
        if (Put("Event zone", zone)) SetOnSelection(t => t.Say = zoneText);
        Put("Checkpoint arch", arch);
        // The property way: a plain block made climbable with the Climbable switch.
        if (Put("Block", climbBlock)) SetOnSelection(t => t.Climbable = true);
        Put("Block", plainBlock);
        Put("Climbing wall", wall);
        Put("Enemy", new Vector3(16, 0, 16));
        Put("Bush", new Vector3(-3, 0, 0));
        Put("Tree", new Vector3(12, 0, -12));
        if (Put("Level exit", exit)) SetOnSelection(t => { t.GoToLevel = exitLevel; t.CutsceneText = "Self-test: on to the jungle..."; });
        EditorSession.Selection.Clear();
        Rebuild();

        var problems = CheckLevel().Where(p => p.Serious).Select(p => p.Text).ToList();
        return new SelfTestLevel("untitled.json", spawn, ammo, zone, zoneText, arch, climbBlock, plainBlock, wall, exit, exitLevel, problems);
    }

    /// <summary>Same as pressing Play.</summary>
    internal void PlaySelfTest() => Play(false);
}
