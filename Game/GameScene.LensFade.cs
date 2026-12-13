using System.Numerics;
using RelicEngine.Core;

namespace RelicEngine.Game;

/// <summary>
/// A guard or Wade standing between the view and the player (a cover fight, walking behind Wade) dissolves where he
/// blocks him, with the shader's own near-view dither (ModelShading.SetBodyFade): the view never moves for a body,
/// only for walls. Only bodies on the line to him, and only their parts nearer than him and in the middle of the view.
/// </summary>
public sealed partial class GameScene
{
    readonly HashSet<Entity> lensBlockers = new();
    float lensGone;        // how far from the view the player's chest is, less a margin: blocker parts nearer this dissolve
    Vector3 lensView;      // the line from the view to his chest (the dissolve is centred on it)

    /// <summary>Scenarios: bodies dissolving in front of the view now, and the most there ever were.</summary>
    internal int LensBlockers => lensBlockers.Count;
    internal int LensBlockersMax { get; private set; }

    void MeasureLensBlockers(Vector3 feet)
    {
        lensBlockers.Clear();
        // (a cutscene or its glide out renders from another place: what blocks the game view there blocks nothing)
        if (ScriptCamera != null || story?.CutsceneCamera != null || handoffCamera != null || GameSettings.CameraBodyFadeMost <= 0f) return;
        Vector3 eye = camera.Camera.Position, chest = feet + new Vector3(0f, GameSettings.PlayerHeight * 0.7f, 0f);
        Vector3 to = chest - eye;
        float len = to.Length();
        if (len < 1f) return;
        lensView = to / len;
        lensGone = len - 0.6f;   // (never his own depth: a guard at his shoulder, grappling range, stays whole)
        foreach (var e in Entities)
        {
            Vector3? at = e switch { Enemy en when !en.IsDefeated => en.Position, WadeNpc w => w.Position, _ => null };
            if (at is not Vector3 p) continue;
            // Sample the line (stopping short of him): any point inside the body's upright cylinder means it blocks.
            for (int i = 1; i <= 12; i++)
            {
                Vector3 s = eye + lensView * (lensGone * i / 12f);
                float dx = s.X - p.X, dz = s.Z - p.Z;
                if (dx * dx + dz * dz < 0.45f * 0.45f && s.Y > p.Y && s.Y < p.Y + GameSettings.PlayerHeight) { lensBlockers.Add(e); break; }
            }
        }
        LensBlockersMax = Math.Max(LensBlockersMax, lensBlockers.Count);
    }

    void LensFadeBefore(Entity e)
    {
        if (lensBlockers.Contains(e)) ModelShading.SetBodyFade(lensGone, lensGone + 0.3f, GameSettings.CameraBodyFadeMost, lensView);
    }
}
