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
        const string exitLevel = "test_level.json";

        Put("Player start", spawn);
        Put("Ammo", ammo);
        if (Put("Message", zone)) SetOnSelection(t => t.Say = zoneText);
        Put("Checkpoint arch", arch);
        // The property way: a plain block made climbable with the Climbable switch.
        if (Put("Block", climbBlock))
        {
            SetOnSelection(t => t.Climbable = true);
            L.Boxes[^1].Size = new[] { 2f, 2.6f, 2f };   // (2.6 m tall: 2 m is climbed straight over, a hang is 2.18 m)
            L.Boxes[^1].Position = new[] { L.Boxes[^1].Position[0], 1.3f, L.Boxes[^1].Position[2] };
        }
        Put("Block", plainBlock);
        Put("Climbing wall", wall);
        Put("Enemy", new Vector3(16, 0, 16));
        Put("Bush", new Vector3(-3, 0, 0));
        Put("Tree", new Vector3(12, 0, -12));
        if (Put("Level exit", exit)) SetOnSelection(t => { t.GoToLevel = exitLevel; t.CutsceneText = "Self-test: on to the test level..."; });
        EditorSession.Selection.Clear();
        Rebuild();

        var problems = CheckLevel().Where(p => p.Serious).Select(p => p.Text).ToList();
        return new SelfTestLevel("untitled.json", spawn, ammo, zone, zoneText, arch, climbBlock, plainBlock, wall, exit, exitLevel, problems);
    }

    /// <summary>Same as pressing Play.</summary>
    internal void PlaySelfTest() => Play(false);

    internal string[] TestLevelFiles() => LevelFiles();

    // For the mouse part of the self-test.
    internal LevelData TestLevel => L;
    internal Tool TestTool => EditorSession.Tool;
    internal List<Sel> TestSelection => EditorSession.Selection;
    internal string TestDialog => dialog.ToString();
    internal void TestCloseDialog() => dialog = Dialog.None;
    internal Vector2 ScreenOf(Vector3 p) => Raylib_cs.Raylib.GetWorldToScreen(p, cam);
    internal bool TestGroundUnder(Vector2 screen, out Vector3 p) => SurfaceUnder(screen, out p);

    // For the new-tools part of the self-test.
    internal bool TestAltDrag;
    internal void TestFind(string query) { findQuery = query; findCachedFor = "\0"; }
    internal List<(int Tab, PaletteEntry Entry)> TestFindResults() => FindResults();
    internal int TestPaletteTab => EditorSession.PaletteTab;
    internal string TestStampTitle => EditorSession.StampTitle;
    internal (int X, int Z) TestCellAt(Vector2 screen) => CellUnder(screen, out var c) ? c : (int.MinValue, int.MinValue);
    internal void TestSetBrush(Brush b, int size) { EditorSession.Brush = b; EditorSession.BrushSize = size; }
    internal void TestPick(Sel s) => EditorSession.Selected = s;
    internal string? TestRecoverOffered => dialog == Dialog.Recover ? recoverPath : null;
    internal void TestRecover(bool yes) { RecoverUnsavedWork(yes); dialog = Dialog.None; }
    internal void TestAutosave() => Autosave();
    internal void TestMarkDirty() => EditorSession.Dirty = true;
    internal void TestRebuild() => Rebuild();
    /// <summary>Every problem the level check finds, serious or not (for the --map tool).</summary>
    internal List<(string Text, bool Serious)> TestCheckAll() => CheckLevel().Select(p => (p.Text, p.Serious)).ToList();

    internal List<string> TestCheckLevel() => CheckLevel().Where(p => p.Serious).Select(p => p.Text).ToList();

    /// <summary>Places a picture from any tab (like dragging it in from the bar); returns what it added.</summary>
    internal List<Sel> PlaceForTest(string title, Vector3 at)
    {
        for (int t = 0; t < Palette.Tabs.Length; t++)
            if (Palette.For(t, L).FirstOrDefault(e => e.Title == title) is PaletteEntry e)
            {
                Place(e, at, false);
                return Selection.ToList();
            }
        return new List<Sel>();
    }
    internal int TestBrushCount(int size)
    {
        int keep = EditorSession.BrushSize;
        EditorSession.BrushSize = size;
        int n = BrushCells((0, 0)).Count();
        EditorSession.BrushSize = keep;
        return n;
    }

    /// <summary>Opens a level like the Open dialog does (and so may offer unsaved changes back).</summary>
    internal void OpenForTest2(string file)
    {
        dialog = Dialog.None;
        EditorSession.Dirty = false;   // (the test's change isn't autosaved again on the way out)
        OpenLevel(file);
    }

    /// <summary>Same as New level with a start world picked; returns the level check's problems.</summary>
    internal List<string> NewFromStartForTest(int start)
    {
        OpenLevel("");
        dialog = Dialog.None;
        EditorSession.Level = MakeStart(start, Starts[start].Name);
        Rebuild();
        StartView(LevelLoader.ToVector3(L.PlayerSpawn));
        return CheckLevel().Where(p => p.Serious).Select(p => p.Text).ToList();
    }

    /// <summary>Same as picking a look in the level settings.</summary>
    internal bool ApplyLookForTest(int look)
    {
        Change(() => Looks[look].ApplyTo(L));
        return L.SkyColor == Looks[look].Horizon && L.Lighting?.FogEnd == Looks[look].FogEnd;
    }

    internal void OpenForTest(string file)
    {
        OpenLevel(file);
        dialog = Dialog.None;
    }

    /// <summary>
    /// A sea level from nothing: an island to fight on, then (from the Story tab) enemy boats, the RPG boat
    /// and the rescue plane. Times are shortened in the inspector's numbers so the test doesn't wait long.
    /// </summary>
    internal List<string> BuildSeaTestLevel(List<string> log)
    {
        OpenLevel("");
        dialog = Dialog.None;
        L.Name = "Self-test sea";
        PaletteEntry? Find(string title)
        {
            for (int t = 0; t < Palette.Tabs.Length; t++)
                if (Palette.For(t, L).FirstOrDefault(e => e.Title == title) is PaletteEntry e) return e;
            return null;
        }
        void Put(string title, Vector3 at)
        {
            if (Find(title) is not PaletteEntry e) { log.Add($"FAIL  Add panel has \"{title}\""); return; }
            Place(e, at, false);
            log.Add($"      placed {title}");
        }

        // The new level's ground becomes an island: raised out of the water and named "hull" (what boarders climb).
        Change(() =>
        {
            L.Boxes[0].Position = new[] { 0f, 0.5f, 0f };
            L.Boxes[0].Tag = "hull";
        });
        Put("Player start", new Vector3(0, 1, -6));
        Put("Enemy boats", new Vector3(0, 0, 0));
        Put("RPG boat", new Vector3(0, 0, 0));
        Put("Rescue plane", new Vector3(0, 0, 32));
        Change(() =>
        {
            L.EnemyWaves!.FirstBoatDelay = 1f;
            L.EnemyWaves.MaxBoats = 1;
            L.EnemyWaves.CrewPerBoat = 2;
            L.EnemyWaves.BoardingTime = 4f;  // the crew swims over and climbs onto the island soon
            L.RpgAmbush!.Delay = 0f;
            L.RpgAmbush.FireDelay = 40f;     // long enough for the plane to land before the rocket
            L.RescuePlane!.Delay = 0f;
        });
        EditorSession.Selection.Clear();
        Rebuild();
        log.Add($"      water: {(L.WaterLevel is float w ? $"on at {w}" : "off")}");
        return CheckLevel().Where(p => p.Serious).Select(p => p.Text).ToList();
    }
}
