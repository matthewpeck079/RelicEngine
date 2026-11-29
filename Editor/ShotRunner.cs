using RelicEngine.Core;
using RelicEngine.Game;
using static Raylib_cs.Raylib;

namespace RelicEngine.Editor;

/// <summary>
/// "--shots folder": runs the editor (or "--play level.json" for the game) in a hidden window,
/// saves a set of pictures into the folder and quits. Nothing appears on screen.
/// </summary>
public static class ShotRunner
{
    const int SettleFrames = 30;   // frames to wait after each step (thumbnails, fades)

    public static void Attach(EngineApp app, string folder, string? playLevel)
    {
        Directory.CreateDirectory(folder);
        Input.Headless = true;
        int step = 0, nextAt = SettleFrames;
        string? pending = null;

        app.AfterFrame = frame =>
        {
            if (app.Target is not Raylib_cs.RenderTexture2D target || frame < nextAt) return;

            if (pending != null)
            {
                var image = LoadImageFromTexture(target.Texture);
                ImageFlipVertical(ref image);
                ImageFormat(ref image, Raylib_cs.PixelFormat.UncompressedR8G8B8);   // drop alpha: the window ignores it too
                ExportImage(image, Path.Combine(folder, pending + ".png"));
                UnloadImage(image);
                pending = null;
            }

            if (EngineAppScene(app) is PoseSheetScene sheet)
            {
                // The whole line-up, then a close-up of each pose from the front and from the side.
                int shots = 1 + sheet.Count * 2;
                if (step < shots)
                {
                    sheet.Focus = step == 0 ? -1 : (step - 1) / 2;
                    sheet.Yaw = step == 0 ? 0.55f : (step % 2 == 1 ? 0.45f : 1.5f);
                    pending = step == 0 ? "poses_all" : $"pose_{sheet.Focus + 1:00}_{(step % 2 == 1 ? "front" : "side")}";
                    step++;
                    nextAt = frame + 23;
                    return;
                }
                app.Quit();
                return;
            }

            if (playLevel != null)
            {
                // RELIC_SHOT_SPOTS="x,y,z,yaw,pitch;...": a picture from each of these spots instead.
                var spots = (Environment.GetEnvironmentVariable("RELIC_SHOT_SPOTS") ?? "")
                    .Split(';', StringSplitOptions.RemoveEmptyEntries)
                    .Select(s => s.Split(',').Select(v => float.Parse(v, System.Globalization.CultureInfo.InvariantCulture)).ToArray())
                    .ToList();
                if (spots.Count > 0 && EngineAppScene(app) is GameScene spotGame && step < spots.Count)
                {
                    var v = spots[step];
                    spotGame.ShotAt(new System.Numerics.Vector3(v[0], v[1], v[2]), v.Length > 3 ? v[3] : 0f, v.Length > 4 ? v[4] : 0.2f);
                    pending = $"game_{Path.GetFileNameWithoutExtension(playLevel)}_spot{step + 1}";
                    step++;
                    nextAt = frame + SettleFrames;
                    return;
                }
                if (spots.Count > 0) { app.Quit(); return; }

                // Game: three views round the player.
                if (EngineAppScene(app) is GameScene game && step < 3)
                {
                    if (step > 0) game.ShotTurn(2.1f, 0.3f);
                    pending = $"game_{Path.GetFileNameWithoutExtension(playLevel)}_{step + 1}";
                    step++;
                    nextAt = frame + SettleFrames;
                    return;
                }
                app.Quit();
                return;
            }

            if (EngineAppScene(app) is EditorScene editor && editor.ShotStep(step) is string name)
            {
                // RELIC_SHOTS=1,7,23 takes only those pictures (the steps in between still run, quickly).
                bool wanted = Environment.GetEnvironmentVariable("RELIC_SHOTS") is not { Length: > 0 } only
                              || only.Split(',').Contains((step + 1).ToString());
                pending = wanted ? name : null;
                step++;
                nextAt = frame + (wanted ? SettleFrames : 2);
            }
            else app.Quit();
        };
    }

    static Scene? EngineAppScene(EngineApp app) => app.CurrentScene;
}
