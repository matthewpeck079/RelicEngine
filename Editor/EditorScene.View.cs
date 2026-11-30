using System.Numerics;
using Raylib_cs;
using RelicEngine.Core;
using RelicEngine.Game;
using static Raylib_cs.Raylib;

namespace RelicEngine.Editor;

/// <summary>The 3D view: the level as the game draws it, plus markers, the stamp ghost and handles.</summary>
public sealed partial class EditorScene
{
    static readonly CharacterRig spawnRig = new(GameSettings.PlayerHeight);
    static readonly List<CharacterRig> guardRigs = new();

    static readonly Color ZoneColor = Theme.Hex(0xB07CE8);
    static readonly Color CollisionColor = Theme.Hex(0x47B5C9);

    protected override void DrawBackground()
        => DrawRectangleGradientV(0, 0, GetScreenWidth(), GetScreenHeight(), skyTop, horizon);

    float DrawDistance => lighting != null ? lighting.FogEnd + 15f : 2000f;

    PostProcess? post;

    /// <summary>The editor shows the sun's shadows and the placed lights; L also shows the game's final look (post-processing).</summary>
    protected override void BeginWorldPass(float alpha)
    {
        if (lighting == null || L.Lighting == null) return;
        var sun = LevelLoader.ToVector3(L.Lighting.SunDirection);
        if (sun.LengthSquared() < 1e-6f) sun = GameSettings.SunDirection;
        LightEngine.RenderShadows(EditorSession.Focus, Vector3.Normalize(sun), s =>
        {
            LevelDrawing.DrawColliders(world.Colliders.Concat(drawOnly), s, null, 1000f);
            terrain?.Draw(null);
            decor?.Draw(s, 1000f, null);
            foliage?.Draw(s, 1000f);
        });
        if (EditorSession.FinalLook && GameSettings.PostProcessing) (post ??= new PostProcess()).Begin(horizon);
    }

    protected override void EndWorldPass(float alpha)
    {
        if (post == null || PostProcess.Capturing != post || L.Lighting == null) return;
        var sun = LevelLoader.ToVector3(L.Lighting.SunDirection);
        if (sun.LengthSquared() < 1e-6f) sun = GameSettings.SunDirection;
        Color sc = MathUtil.ParseHexColor(L.Lighting.SunColor, Color.White);
        post.End(cam, Vector3.Normalize(sun), new Vector3(sc.R, sc.G, sc.B) / 255f * L.Lighting.SunStrength, L.Lighting);
    }

    protected override void DrawWorld3D(float alpha)
    {
        Surfaces.Bind();
        if (lighting != null) LightEngine.BeginFrame(cam.Position);
        lighting?.Begin(cam);
        ModelShading.SetCamera(cam.Position);
        LevelDrawing.DrawColliders(world.Colliders.Concat(drawOnly), cam, lighting, DrawDistance);
        terrain?.Draw(lighting);
        lighting?.SetSurface(Surface.None);
        decor?.Draw(cam, DrawDistance, lighting);
        foliage?.Draw(cam, DrawDistance);
        water?.Draw3D(1f);
    }

    protected override void DrawTransparent3D(float alpha)
    {
        lighting?.End();
        decor?.DrawTransparent(cam, DrawDistance);

        if (EditorSession.ShowGrid) DrawEditorGrid();
        DrawMarkers(L, EditorSession.ShowCollision, thumbnail: false);
        DrawStampGhost();
        DrawBrush();
        DrawFoliageBrush();
        UpdateReach();
        DrawReachRuler3D();

        // Hover and selection outlines, then handles on top of everything.
        DrawFx();
        if (EditorSession.Tool != Tool.Stamp && hovered is Sel h && !EditorSession.Selection.Contains(h) && LevelItems.Exists(L, h))
            DrawBrackets(LevelItems.Bounds(L, h), EditorSession.Tool == Tool.Erase ? Theme.Danger : Theme.Hex(0xFFF6DC), 0.7f, pulse: false);

        foreach (var s in Selection)
        {
            var b = LevelItems.Bounds(L, s);
            bool main = EditorSession.Selected == s;
            // Faintly through walls, boldly in front.
            Rlgl.DrawRenderBatchActive();
            Rlgl.DisableDepthTest();
            DrawBoundingBox(b, Theme.Fade(Theme.Accent, 0.22f));
            Rlgl.DrawRenderBatchActive();
            Rlgl.EnableDepthTest();
            DrawBrackets(b, main ? Theme.Hex(0xE2463C) : Theme.Accent, main ? 1f : 0.75f, pulse: main);
        }

        if (EditorSession.Advanced && EditorSession.Selection.Count == 1 && EditorSession.Selected is Sel one && LevelItems.Exists(L, one) && EditorSession.Tool == Tool.Select)
        {
            Rlgl.DrawRenderBatchActive();
            Rlgl.DisableDepthTest();
            foreach (var hd in LevelItems.Handles(L, one))
            {
                float size = MathF.Max(0.12f, Vector3.Distance(cam.Position, hd.Position) * 0.018f);
                bool hot = Vector2.Distance(GetWorldToScreen(hd.Position, cam), Ui.Mouse) < 11f || dragHandle?.Position == hd.Position;
                if (hd.Axis == Vector3.Zero) DrawSphere(hd.Position, size * 0.8f, hot ? Theme.Accent : hd.Color);
                else
                {
                    DrawLine3D(hd.Position - hd.Axis * size * 3f, hd.Position, Theme.Fade(hd.Color, 0.6f));
                    DrawCube(hd.Position, size, size, size, hot ? Theme.Accent : hd.Color);
                }
            }
            Rlgl.DrawRenderBatchActive();
            Rlgl.EnableDepthTest();
        }
    }

    /// <summary>Stamp tool: an outline of what will be placed, sitting on the surface under the mouse.</summary>
    /// <summary>Draw tool: the squares the brush will paint, and a little grid around them.</summary>
    void DrawBrush()
    {
        if (EditorSession.Tool != Tool.Draw || brushCell is not (int, int) center) return;
        var map = Map;
        var grid = map.ToGrid();
        float cs = map.CellSize;
        Color col = EditorSession.Brush switch
        {
            Brush.Remove => Theme.Danger,
            Brush.Lower => Theme.Hex(0x5AA0F0),
            Brush.Higher => Theme.Good,
            Brush.Wall => Theme.Hex(0xD8D8D8),
            Brush.Level => Theme.Hex(0xE0C060),
            Brush.Smooth => Theme.Hex(0x9AD0C0),
            _ => Theme.Accent,
        };
        // Faint squared paper around the brush
        float gy = map.BaseY + 0.04f;
        for (int i = -6; i <= 7; i++)
        {
            var a = Theme.Fade(Theme.Hex(0xFFFFFF), 0.10f);
            DrawLine3D(new Vector3((center.X + i) * cs, gy, (center.Z - 6) * cs), new Vector3((center.X + i) * cs, gy, (center.Z + 7) * cs), a);
            DrawLine3D(new Vector3((center.X - 6) * cs, gy, (center.Z + i) * cs), new Vector3((center.X + 7) * cs, gy, (center.Z + i) * cs), a);
        }
        foreach (var c in BrushCells(center))
        {
            float top = map.BaseY + (grid.TryGetValue(c, out var v) ? v.H : 0) + 0.06f;
            var p = new Vector3((c.X + 0.5f) * cs, top, (c.Z + 0.5f) * cs);
            DrawCubeV(p, new Vector3(cs * 0.96f, 0.06f, cs * 0.96f), Theme.Fade(col, 0.35f));
            DrawCubeWiresV(p, new Vector3(cs, 0.08f, cs), col);
        }
    }

    float swayAngle;
    Vector2 lastStampMouse;

    void DrawStampGhost()
    {
        if (EditorSession.Tool != Tool.Stamp || !stampValid || StampEntry is not PaletteEntry entry) return;
        var scratch = new LevelData { PlayerSpawn = new[] { 0f, -5000f, 0f }, WaterLevel = L.WaterLevel };
        List<Sel> added;
        try { added = entry.Add(scratch, stampPoint); }
        catch (Exception) { return; }

        // A ripple of dots spreading out from it when it's picked: where things can go.
        float now = (float)(Clock.Now - armTime);
        if (now < 1.6f)
        {
            float step = EditorSession.Snap ? MathF.Max(EditorSession.SnapStep, 1f) : 1f;
            float fade = now > 1.1f ? 1f - (now - 1.1f) / 0.5f : 1f;
            for (int gx = -7; gx <= 7; gx++)
                for (int gz = -7; gz <= 7; gz++)
                {
                    float dist = MathF.Sqrt(gx * gx + gz * gz);
                    if (dist > 7f) continue;
                    float a = Math.Clamp((now - dist * 0.04f) / 0.12f, 0f, 1f) * (1f - dist / 7.5f) * 0.7f * fade;
                    if (a <= 0.01f) continue;
                    var p = new Vector3(MathF.Round(stampPoint.X / step + gx) * step, stampPoint.Y + 0.03f, MathF.Round(stampPoint.Z / step + gz) * step);
                    DrawCubeV(p, new Vector3(0.14f, 0.02f, 0.14f), Theme.Fade(Theme.Accent, a));
                }
        }

        // It sways a little with the mouse, like you're carrying it.
        float dt = MathF.Max(Clock.Delta, 0.001f);
        float vx = (Ui.Mouse.X - lastStampMouse.X) / dt;
        lastStampMouse = Ui.Mouse;
        float target = Math.Clamp(-vx * 0.012f, -12f, 12f);
        swayAngle += (target - swayAngle) * (1f - MathF.Exp(-12f * dt));
        Vector3 axis = Vector3.Normalize(new Vector3(cam.Target.X - cam.Position.X, 0f, cam.Target.Z - cam.Position.Z));
        DrawCircle3D(stampPoint + new Vector3(0, 0.02f, 0), 0.6f, Vector3.UnitX, 90f, Theme.Fade(Theme.Hex(0x000000), 0.5f));
        Rlgl.PushMatrix();
        Rlgl.Translatef(stampPoint.X, stampPoint.Y, stampPoint.Z);
        Rlgl.Rotatef(swayAngle, axis.X, 0f, axis.Z);
        Rlgl.Rotatef(-90f * stampTurn, 0f, 1f, 0f);   // R turns it before you drop it
        Rlgl.Translatef(-stampPoint.X, -stampPoint.Y, -stampPoint.Z);
        foreach (var s in added)
        {
            var b = LevelItems.Bounds(scratch, s);
            Vector3 size = b.Max - b.Min;
            if (size.Length() > 120f) continue; // huge things (routes, islands): the marker is enough
            DrawCubeV((b.Min + b.Max) * 0.5f, size, Theme.Fade(Theme.Accent, 0.16f));
            DrawBoundingBox(b, Theme.Accent);
        }
        DrawMarkers(scratch, true, thumbnail: true);
        Rlgl.PopMatrix();
        // A little cross on the surface so it's clear exactly where it lands.
        DrawLine3D(stampPoint - Vector3.UnitX * 0.4f, stampPoint + Vector3.UnitX * 0.4f, Theme.Accent);
        DrawLine3D(stampPoint - Vector3.UnitZ * 0.4f, stampPoint + Vector3.UnitZ * 0.4f, Theme.Accent);
    }

    void DrawEditorGrid()
    {
        float y = (L.WaterLevel ?? 0f) + 0.01f;
        Vector3 c = cam.Position;
        int cx = (int)MathF.Round(c.X), cz = (int)MathF.Round(c.Z);
        const int half = 60;
        // Lines fade out toward the edge, so the grid melts into the distance instead of ending in a square.
        for (int i = -half; i <= half; i++)
        {
            float fade = 1f - MathF.Abs(i) / (float)half;
            fade *= fade;
            bool boldX = (cx + i) % 10 == 0, boldZ = (cz + i) % 10 == 0;
            var colX = Theme.Fade(Theme.Hex(0xFFFFFF), (boldX ? 0.2f : 0.07f) * fade);
            var colZ = Theme.Fade(Theme.Hex(0xFFFFFF), (boldZ ? 0.2f : 0.07f) * fade);
            float reach = half * MathF.Sqrt(MathF.Max(0f, 1f - (i / (float)half) * (i / (float)half)));   // a round patch
            DrawLine3D(new Vector3(cx + i, y, cz - reach), new Vector3(cx + i, y, cz + reach), colX);
            DrawLine3D(new Vector3(cx - reach, y, cz + i), new Vector3(cx + reach, y, cz + i), colZ);
        }
        DrawLine3D(new Vector3(-1000, y, 0), new Vector3(1000, y, 0), Theme.Fade(Theme.AxisX, 0.5f));
        DrawLine3D(new Vector3(0, y, -1000), new Vector3(0, y, 1000), Theme.Fade(Theme.AxisZ, 0.5f));
    }

    /// <summary>
    /// Things the game shows differently (or not at all) get a marker: the player start, invisible walls,
    /// event zones, enemies, treasure, ammo, boat routes and the plane's flight path.
    /// </summary>
    public static void DrawMarkers(LevelData l, bool showCollision, bool thumbnail)
    {
        foreach (var b in l.Boxes)
        {
            Vector3 c = LevelLoader.ToVector3(b.Position), s = LevelLoader.ToVector3(b.Size);
            if (b.HasBehavior && (b.Hidden || !b.Solid))
            {
                // Event zones: a see-through block in the event's color (message, checkpoint, level end).
                Color zc = LevelItems.EventColor(b);
                DrawCubeV(c, s, Theme.Fade(zc, 0.16f));
                DrawCubeWiresV(c, s, Theme.Fade(zc, 0.95f));
            }
            else if (b.Hidden && showCollision)
                DrawCubeWiresV(c, s, Theme.Fade(CollisionColor, 0.5f));
            else if (b.HasBehavior)
                DrawCubeWiresV(c, s + new Vector3(0.04f), Theme.Fade(LevelItems.EventColor(b), 0.8f));
        }
        foreach (var d in l.Decor.Where(d => d.HasBehavior || d.Solid))
        {
            var a = d.Bounds();
            DrawCubeWiresV(a.Center, a.Size, d.HasBehavior ? Theme.Fade(ZoneColor, 0.7f) : Theme.Fade(CollisionColor, 0.4f));
        }

        // Player start: a figure with an arrow showing which way it faces
        Vector3 spawn = LevelLoader.ToVector3(l.PlayerSpawn);
        if (spawn.Y > -1000f)
        {
            float yaw = l.PlayerSpawnYawDegrees * MathF.PI / 180f;
            Vector3 face = new(MathF.Sin(yaw), 0f, MathF.Cos(yaw));
            // The explorer himself, breathing, facing the way the level starts.
            spawnRig.Animate(new CharacterInput
            {
                Motion = CharacterMotion.Stand, Feet = spawn, Facing = face,
                WalkSpeed = GameSettings.WalkSpeed, RunSpeed = GameSettings.RunSpeed,
            }, Clock.Delta);
            if (SkinnedBody.Get("explorer") is SkinnedBody body) body.Draw(spawnRig);
            else spawnRig.Draw(CharacterLook.Explorer);
            DrawLine3D(spawn + new Vector3(0, 0.05f, 0), spawn + new Vector3(0, 0.05f, 0) + face * 1.4f, Theme.Good);
            DrawSphere(spawn + new Vector3(0, 0.05f, 0) + face * 1.4f, 0.09f, Theme.Good);
        }

        // Enemies: the crew member in their own clothes, rifle up, facing the player start (they turn to you in the game).
        while (guardRigs.Count < l.Guards.Count) guardRigs.Add(new CharacterRig(GameSettings.EnemyHeight));
        for (int i = 0; i < l.Guards.Count; i++)
        {
            var g = l.Guards[i];
            Vector3 p = LevelLoader.ToVector3(g.Position);
            var def = EnemyTypes.Find(g.Type);
            Vector3 toStart = spawn - p; toStart.Y = 0f;
            Vector3 f = toStart.LengthSquared() > 0.01f ? Vector3.Normalize(toStart) : Vector3.UnitZ;
            Vector3 right = Vector3.Cross(f, Vector3.UnitY);
            Vector3 grip = p + new Vector3(0f, 1.3f, 0f) + right * 0.2f;
            guardRigs[i].Animate(new CharacterInput
            {
                Motion = CharacterMotion.Stand, Feet = p, Facing = f, WalkSpeed = 2.5f, RunSpeed = 6f,
                RightHand = grip + f * 0.08f, LeftHand = grip + f * 0.42f - right * 0.04f,
            }, Clock.Delta);
            guardRigs[i].Draw(CharacterLook.Crew(MathUtil.ParseHexColor(def.OutfitColor, Color.DarkGreen),
                                                 MathUtil.ParseHexColor(def.AccentColor, Color.Maroon)));
            DrawCylinderEx(grip, grip + f * 0.65f, 0.045f, 0.035f, 6, Theme.Hex(0x2A2A2A));
        }
        foreach (var k in PointKinds.All)
            foreach (var pt in k.List(l))
            {
                Vector3 p = LevelLoader.ToVector3(pt);
                switch (k.Id)
                {
                    case "Ammo":
                        p += new Vector3(0f, 0.11f, 0f);
                        DrawCube(p, 0.5f, 0.22f, 0.3f, Theme.Hex(0x4A5234));
                        DrawCube(p + new Vector3(0f, 0.02f, 0.151f), 0.42f, 0.04f, 0.005f, Theme.Hex(0xD6B248));
                        break;
                    case "Glint":
                        DrawSphere(p + new Vector3(0, 0.15f, 0), 0.15f, Theme.Hex(0xF2C14E));
                        DrawLine3D(p, p + new Vector3(0, 1.2f, 0), Theme.Fade(Theme.Hex(0xF2C14E), 0.7f));
                        break;
                    case "Treasure":
                        DrawCube(p + new Vector3(0, 0.3f, 0), 0.5f, 0.4f, 0.35f, Theme.Hex(0xD9A520));
                        DrawCubeWires(p + new Vector3(0, 0.3f, 0), 0.5f, 0.4f, 0.35f, Theme.Hex(0xF2C14E));
                        break;
                    default:   // any other kind: its pick box in its color
                        Vector3 c = p + (k.BoxMin + k.BoxMax) * 0.5f, s = k.BoxMax - k.BoxMin;
                        DrawCube(c, s.X, s.Y, s.Z, Theme.Fade(Theme.Hex(k.Color), 0.6f));
                        DrawCubeWires(c, s.X, s.Y, s.Z, Theme.Hex(k.Color));
                        break;
                }
            }

        // Boat routes: a line from where the boat starts to where it stops
        float wy = LevelItems.WaterY(l) + 0.3f;
        if (l.EnemyWaves != null)
            foreach (var lane in l.EnemyWaves.Lanes)
                Route(LevelItems.Flat(lane.From, l) with { Y = wy }, LevelItems.Flat(lane.To, l) with { Y = wy }, Theme.Hex(0xE88B3D));
        if (l.RpgAmbush != null)
            Route(LevelItems.Flat(l.RpgAmbush.From, l) with { Y = wy }, LevelItems.Flat(l.RpgAmbush.To, l) with { Y = wy }, Theme.Danger);
        if (l.RescuePlane != null)
        {
            var path = l.RescuePlane.ApproachPath.Select(LevelLoader.ToVector3).ToList();
            for (int i = 0; i + 1 < path.Count; i++) DrawLine3D(path[i], path[i + 1], Theme.AxisZ);
            foreach (var p in path) DrawSphere(p, thumbnail ? 0.8f : 0.35f, Theme.Fade(Theme.AxisZ, 0.8f));
        }
    }

    static void Route(Vector3 from, Vector3 to, Color color)
    {
        DrawLine3D(from, to, color);
        DrawCube(from, 1.2f, 0.6f, 1.2f, Theme.Fade(color, 0.6f));
        DrawCube(to, 1.6f, 0.8f, 1.6f, color);
        Vector3 dir = to - from;
        if (dir.LengthSquared() < 1e-4f) return;
        dir = Vector3.Normalize(dir);
        Vector3 side = Vector3.Cross(dir, Vector3.UnitY) * 1.2f;
        Vector3 tip = to - dir * 1.2f;
        DrawLine3D(tip, tip - dir * 2f + side, color);
        DrawLine3D(tip, tip - dir * 2f - side, color);
    }
}
