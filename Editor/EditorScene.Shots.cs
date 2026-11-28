using System.Numerics;
using RelicEngine.Game;

namespace RelicEngine.Editor;

/// <summary>
/// Background screenshots of the editor (RelicEditor.exe --shots folder): a fixed list of steps,
/// each setting the editor up a certain way. Used to check how the editor looks without opening a window.
/// </summary>
public sealed partial class EditorScene
{
    /// <summary>Sets up step n and returns its picture's name, or null when there are no more steps.</summary>
    internal string? ShotStep(int n)
    {
        dialog = Dialog.None;
        menuOpen = false;
        EditorSession.Advanced = false;
        SetTool(Tool.Select);
        statusTimer = 0f;
        switch (n)
        {
            case 0:
                EditorSession.Selected = null;
                EditorSession.PaletteTab = 0;
                return "01_overview_build";
            case 1: EditorSession.PaletteTab = 1; return "02_models";
            case 2: EditorSession.PaletteTab = 2; return "03_nature";
            case 3: EditorSession.PaletteTab = 3; return "04_decor";
            case 4: EditorSession.PaletteTab = 4; return "05_story";
            case 5: EditorSession.PaletteTab = 5; return "06_kits";
            case 6:
            {
                int i = L.Boxes.FindIndex(b => !string.IsNullOrEmpty(b.Model));
                EditorSession.Selected = new Sel(Kind.Box, Math.Max(0, i));
                FocusSelection();
                return "07_selected_model";
            }
            case 7:
            {
                // A kit placed in front of the camera, selected (in memory only, never saved).
                var kit = Palette.For(5, L)[0];
                Place(kit, CenterPoint(), false);
                FocusSelection();
                return "08_kit_climbing_wall";
            }
            case 8:
            {
                int i = L.Boxes.Count - 1;
                EditorSession.Selected = new Sel(Kind.Box, i);
                L.Boxes[i].Say = "A test line.";
                L.Boxes[i].Checkpoint = true;
                Rebuild();
                return "09_properties_behaviors";
            }
            case 9: OpenGameDialog(); return "10_game_panel";
            case 10: OpenCheckDialog(); return "11_check";
            case 11: dialog = Dialog.Help; return "12_help";
            case 12:
                OpenLevel("jungle_level.json");
                EditorSession.PaletteTab = 2;
                return "13_jungle";
            case 18:
            {
                var story = Palette.For(4, L);
                Vector3 c = CenterPoint();
                Place(story.First(e => e.Title == "Checkpoint"), c + new Vector3(-7, 0, 2), false);
                Place(story.First(e => e.Title == "Level end"), c + new Vector3(7, 0, 2), false);
                Place(story.First(e => e.Title == "Message"), c, false);
                SetOnSelection(t => t.Say = "Watch out for the boats!");
                EditorSession.Distance = 22f;
                UpdateCamera();
                return "19_message_event";
            }
            case 19:
                EditorSession.Selected = null;
                return "20_event_labels";
            case 20:
                L.StartSubtitle = "The island. Finally.";
                dialog = Dialog.Level;
                return "21_this_level";
            case 21:
                dialog = Dialog.None;
                menuOpen = false;
                EditorSession.Selected = new Sel(Kind.Spawn, 0);
                return "22_player_start_selected";
            case 17:
                menuOpen = true;
                menuLooks = true;
                return "18_menu";
            case 14:
                newStart = 2;
                OpenDialog(Dialog.New, "my_level");
                return "15_new_level";
            case 15:
                EditorSession.Level = MakeStart(1, "Jungle clearing");
                Rebuild();
                StartView(LevelLoader.ToVector3(L.PlayerSpawn));
                EditorSession.Selected = null;
                return "16_jungle_start";
            case 16:
                EditorSession.Level = MakeStart(2, "Island at sea");
                Rebuild();
                StartView(LevelLoader.ToVector3(L.PlayerSpawn));
                return "17_island_start";
            case 13:
            {
                int i = L.Boxes.FindIndex(b => b.Style == "ruin");
                EditorSession.Selected = new Sel(Kind.Box, Math.Max(0, i));
                FocusSelection();
                EditorSession.Advanced = true;
                return "14_jungle_ruin_advanced";
            }
        }
        return null;
    }
}
