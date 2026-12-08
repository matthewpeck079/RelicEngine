using Raylib_cs;
using static Raylib_cs.Raylib;

namespace RelicEngine.Core;

/// <summary>Base class for anything that lives in a scene.</summary>
public abstract class Entity
{
    static int nextId;

    public Scene? Scene { get; internal set; }
    public bool IsAlive { get; private set; } = true;

    /// <summary>A number for telling entities apart in the event log ("Enemy#12").</summary>
    public int Id { get; } = ++nextId;
    public string Name => GetType().Name + "#" + Id;

    /// <summary>Called once per rendered frame. Read input here.</summary>
    public virtual void Update(float dt) { }

    /// <summary>Called at the fixed physics rate. Move and collide here.</summary>
    public virtual void FixedUpdate(float dt) { }

    /// <summary>Draw in 3D. alpha (0..1) is how far we are between physics steps.</summary>
    public virtual void Draw3D(float alpha) { }

    /// <summary>Draw 2D on top of the 3D view (HUD, labels).</summary>
    public virtual void DrawUi() { }

    public void Destroy() => IsAlive = false;
}

/// <summary>A level or screen: a list of entities plus a camera.</summary>
public abstract class Scene
{
    readonly List<Entity> entities = new();
    readonly List<Entity> toAdd = new();

    public IReadOnlyList<Entity> Entities => entities;
    public Color ClearColor { get; protected set; } = Color.SkyBlue;

    /// <summary>Skip every entity's DrawUi (for clean screenshots / testing without HUD).</summary>
    public bool HideEntityUi { get; set; }

    /// <summary>The camera the 3D pass renders with.</summary>
    public abstract Camera3D Camera { get; }

    public T Add<T>(T entity) where T : Entity
    {
        entity.Scene = this;
        toAdd.Add(entity);
        return entity;
    }

    public virtual void Load() { }
    public virtual void Unload() { }

    /// <summary>The loading cover: while the next scene loads, show black, not this scene's last frame frozen.</summary>
    public virtual bool CoverWhileLoading => false;

    /// <summary>
    /// Small fingerprints of the scene's state, up to Recorder.HashParts of them (named by StateHashNames). Recordings
    /// keep them twice a frame, so a replay that goes differently says the frame, the step and the part where it
    /// started (Core/Recorder.cs). A scene that leaves them zero just isn't checked.
    /// </summary>
    public virtual void StateHash(Span<uint> parts) { }
    public virtual string[] StateHashNames => Array.Empty<string>();

    public virtual void Update(float dt)
    {
        FlushAdds();
        for (int i = 0; i < entities.Count; i++)
            if (entities[i].IsAlive)
                using (Profiler.Measure(Names(entities[i]).Update))
                    entities[i].Update(dt);
        entities.RemoveAll(e =>
        {
            if (!e.IsAlive) EventLog.Add(e.Name, "removed");
            return !e.IsAlive;
        });
    }

    public virtual void FixedUpdate(float dt)
    {
        FlushAdds();
        for (int i = 0; i < entities.Count; i++)
            if (entities[i].IsAlive)
                using (Profiler.Measure(Names(entities[i]).Physics))
                    entities[i].FixedUpdate(dt);
    }

    // The profiler's names per kind of entity, made once ("update: Enemy", "physics: Enemy", "draw: Enemy").
    static readonly Dictionary<Type, (string Update, string Physics, string Draw)> names = new();
    static (string Update, string Physics, string Draw) Names(Entity e)
    {
        var t = e.GetType();
        if (!names.TryGetValue(t, out var n)) names[t] = n = ("update: " + t.Name, "physics: " + t.Name, "draw: " + t.Name);
        return n;
    }

    public virtual void Draw(float alpha)
    {
        GpuTimer.Mark("start");
        using (Profiler.Measure("draw: before the world (shadow map...)")) BeginWorldPass(alpha);
        GpuTimer.Mark("gpu: shadow map");
        DrawBackground();
        BeginMode3D(Camera);
        DrawWorld3D(alpha);
        GpuTimer.Mark("gpu: world (the rest)");
        foreach (var e in entities)
            using (Profiler.Measure(Names(e).Draw))
            {
                BeforeEntityDraw(e);
                e.Draw3D(alpha);
                AfterEntityDraw(e);
            }
        GpuTimer.Mark("gpu: characters and things");
        using (Profiler.Measure("draw: see-through things")) DrawTransparent3D(alpha);
        EndMode3D();
        GpuTimer.Mark("gpu: see-through things");
        using (Profiler.Measure("draw: after the world (post-process...)")) EndWorldPass(alpha);
        GpuTimer.Mark("gpu: post: the rest (anti-aliasing...)");
        DebugDraw.DrawOver(Camera);

        if (!HideEntityUi)
            foreach (var e in entities) e.DrawUi();
        DrawHud();
        GpuTimer.Mark("gpu: hud");
    }

    /// <summary>Before the world is drawn (shadow maps, starting a post-process picture).</summary>
    protected virtual void BeginWorldPass(float alpha) { }

    /// <summary>After the world, before entity UI and the HUD (finishing the post-process).</summary>
    protected virtual void EndWorldPass(float alpha) { }

    /// <summary>2D drawing behind the 3D world (sky gradient, etc.).</summary>
    protected virtual void DrawBackground() { }

    /// <summary>Scene-level 3D drawing (level geometry, debug shapes).</summary>
    protected virtual void DrawWorld3D(float alpha) { }

    /// <summary>Just before and after one entity draws in the solid pass (a shader setting for that entity alone).</summary>
    protected virtual void BeforeEntityDraw(Entity e) { }
    protected virtual void AfterEntityDraw(Entity e) { }

    /// <summary>See-through 3D drawing, after everything solid (glows, sunbeams).</summary>
    protected virtual void DrawTransparent3D(float alpha) { }

    /// <summary>Scene-level 2D drawing.</summary>
    protected virtual void DrawHud() { }

    void FlushAdds()
    {
        if (toAdd.Count == 0) return;
        foreach (var e in toAdd) EventLog.Add(e.Name, "added");
        entities.AddRange(toAdd);
        toAdd.Clear();
    }
}
