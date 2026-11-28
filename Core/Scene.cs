using Raylib_cs;
using static Raylib_cs.Raylib;

namespace RelicEngine.Core;

/// <summary>Base class for anything that lives in a scene.</summary>
public abstract class Entity
{
    public Scene? Scene { get; internal set; }
    public bool IsAlive { get; private set; } = true;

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

    public virtual void Update(float dt)
    {
        FlushAdds();
        for (int i = 0; i < entities.Count; i++)
            if (entities[i].IsAlive) entities[i].Update(dt);
        entities.RemoveAll(e => !e.IsAlive);
    }

    public virtual void FixedUpdate(float dt)
    {
        FlushAdds();
        for (int i = 0; i < entities.Count; i++)
            if (entities[i].IsAlive) entities[i].FixedUpdate(dt);
    }

    public virtual void Draw(float alpha)
    {
        DrawBackground();
        BeginMode3D(Camera);
        DrawWorld3D(alpha);
        foreach (var e in entities) e.Draw3D(alpha);
        DrawTransparent3D(alpha);
        EndMode3D();

        if (!HideEntityUi)
            foreach (var e in entities) e.DrawUi();
        DrawHud();
    }

    /// <summary>2D drawing behind the 3D world (sky gradient, etc.).</summary>
    protected virtual void DrawBackground() { }

    /// <summary>Scene-level 3D drawing (level geometry, debug shapes).</summary>
    protected virtual void DrawWorld3D(float alpha) { }

    /// <summary>See-through 3D drawing, after everything solid (glows, sunbeams).</summary>
    protected virtual void DrawTransparent3D(float alpha) { }

    /// <summary>Scene-level 2D drawing.</summary>
    protected virtual void DrawHud() { }

    void FlushAdds()
    {
        if (toAdd.Count == 0) return;
        entities.AddRange(toAdd);
        toAdd.Clear();
    }
}
