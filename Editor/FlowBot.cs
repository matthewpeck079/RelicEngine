using System.Globalization;
using System.Numerics;
using RelicEngine.Core;
using RelicEngine.Game;
using How = RelicEngine.Editor.MapTool.How;

namespace RelicEngine.Editor;

/// <summary>
/// A flow field over the level, built the way the rats find the player in docs/pragmatic-game-developer-tips.md
/// ("How do 300,000 rats find you?"): don't plan a path per agent; flood outward once from all the targets
/// (multi-source Dijkstra), so every place to stand holds an arrow to the next place on the cheapest way to the
/// nearest target. An agent just follows the arrow under it. Rebuilt only when the targets change.
///
/// The "floor cells" are the map tool's places to stand (MapTool.Grid), joined by the moves the player can really make:
/// walking, jumping (the real jump arc) and ledge grabs, each with a cost. Extra cost keeps the flow away from
/// danger, the way torches push the rats around them; moves the bot tried and couldn't make are taken out.
/// </summary>
internal sealed class FlowField
{
    readonly MapTool.Grid g;
    readonly List<(int From, How How, float Cost)>[] into;    // who can move onto each node, how, and what it costs
    readonly HashSet<long> banned = new();
    // A failed move also rules out the same kind of move from there to anywhere next to where it was going
    // (otherwise the field just offers the neighbouring version of the same impossible jump, over and over).
    readonly Dictionary<int, List<(Vector3 To, How How)>> failedFrom = new();
    public readonly float[] Extra;                            // added cost of standing on a node (near enemies)
    readonly float[] dist;
    readonly int[] next;
    readonly How[] nextHow;
    public int Rebuilds { get; private set; }
    public double RebuildMs { get; private set; }
    public int Edges { get; }

    public FlowField(PhysicsWorld world, MapTool.Grid grid, float radius)
    {
        g = grid;
        int n = g.H.Count;
        into = new List<(int, How, float)>[n];
        for (int i = 0; i < n; i++) into[i] = new();
        Extra = new float[n]; dist = new float[n]; next = new int[n]; nextHow = new How[n];
        int rc = (int)MathF.Ceiling(radius / g.Cell);
        for (int a = 0; a < n; a++)
        {
            int ac = g.Col[a], ax = ac % g.NX, az = ac / g.NX;
            Vector2 pa = g.Centre(ac);
            for (int dz = -rc; dz <= rc; dz++)
                for (int dx = -rc; dx <= rc; dx++)
                {
                    int bx = ax + dx, bz = az + dz;
                    if (bx < 0 || bz < 0 || bx >= g.NX || bz >= g.NZ || (dx == 0 && dz == 0)) continue;
                    int bc = bz * g.NX + bx;
                    float d = Vector2.Distance(pa, g.Centre(bc));
                    if (d > radius) continue;
                    foreach (int b in g.Columns[bc])
                    {
                        How m = MapTool.MoveBetween(world, g, a, b, d, How.Climb);
                        if (m == How.None) continue;
                        // Walking is cheapest; a jump or a grab can go wrong, so they cost more (prefer the safe way round).
                        float cost = d * 10f + (m == How.Jump ? 25f : m == How.Climb ? 60f : 0f) + (g.H[b] < g.H[a] - 1f ? 5f : 0f);
                        into[b].Add((a, m, cost));
                        Edges++;
                    }
                }
        }
        // Ladders, pipes and chains of holds (MapTool.AddLinks): a climb, dearer the higher it goes.
        foreach (var (a, b) in g.Links)
        {
            into[b].Add((a, How.Climb, 60f + MathF.Abs(g.H[b] - g.H[a]) * 5f));
            Edges++;
        }
    }

    /// <summary>Flood out from all the targets at once: afterwards every node knows its next step toward the nearest.</summary>
    public void Rebuild(IEnumerable<int> targets)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        Array.Fill(dist, float.PositiveInfinity);
        Array.Fill(next, -1);
        var pq = new PriorityQueue<int, float>();
        foreach (int t in targets) { dist[t] = 0f; pq.Enqueue(t, 0f); }
        while (pq.TryDequeue(out int b, out float d))
        {
            if (d > dist[b]) continue;
            foreach (var (a, how, cost) in into[b])
            {
                if (banned.Contains(Key(a, b))) continue;
                if (how != How.Walk && failedFrom.TryGetValue(a, out var fails) && fails.Any(f => f.How == how && Vector3.Distance(f.To, g.Position(b)) < 1.6f)) continue;
                float nd = d + cost + Extra[a];
                if (nd < dist[a]) { dist[a] = nd; next[a] = b; nextHow[a] = how; pq.Enqueue(a, nd); }
            }
        }
        Rebuilds++;
        RebuildMs += sw.Elapsed.TotalMilliseconds;
    }

    public float Distance(int node) => dist[node];
    public int Next(int node) => next[node];
    public How NextHow(int node) => nextHow[node];

    /// <summary>Take a move out (the bot tried it and couldn't make it). Takes effect at the next Rebuild.</summary>
    public void Ban(int a, int b, How how)
    {
        banned.Add(Key(a, b));
        if (!failedFrom.TryGetValue(a, out var list)) failedFrom[a] = list = new();
        list.Add((g.Position(b), how));
    }

    static long Key(int a, int b) => ((long)a << 32) | (uint)b;
}

/// <summary>
/// "--fuzz level.json --flowbot": a bot that plays the level purposefully by following a flow field (FlowField above):
/// first to every treasure, glint and ammo pickup (all at once as targets, so it always heads for the nearest), then to
/// ground it hasn't been on yet, and last to the exits. It steers with the mouse and keys like a player (so its runs
/// are recorded and replay exactly), runs and jumps where the field says to jump, grabs and climbs ledges.
/// When a move the map said was possible fails (it gets stuck, or misses a jump and falls), the move is taken out of
/// the field and listed in the report: the map tool's "probably reachable" checked by actually playing it.
/// The fuzz bot's rules (no getting inside walls, no flying off...) are checked the whole time.
/// </summary>
internal sealed class FlowBot
{
    const float GridCell = 1f, MoveRadius = 6f, EnemyAvoidRadius = 9f, EnemyCost = 120f;

    GameScene? scene;
    MapTool.Grid g = null!;
    FlowField field = null!;
    readonly List<Goal> goals = new();
    readonly HashSet<(int, int)> visitedBlocks = new();
    enum Phase { Goals, Explore, Exits, Done }
    Phase phase;
    int lastNode = -1, jumpFrom = -1, jumpTo = -1;
    How jumpHow;
    float sinceProgress, sinceRebuild, jumpCooldown, hangTime, bestLeft = float.PositiveInfinity;
    int levelsSeen, failedMoves;
    string target = "";

    public List<float[]> ExtraGoals = new();

    sealed class Goal { public required string Name; public required Vector3 At; public int Node = -1; public bool Exit; public double? ReachedAt; public string? Why; }

    public IEnumerable<string> Report()
    {
        yield return $"Flow-field bot: {levelsSeen} level(s); field {field?.Edges ?? 0} moves, rebuilt {field?.Rebuilds ?? 0} times ({field?.RebuildMs ?? 0:0} ms in all); phase at the end: {phase}";
        yield return $"Ground explored: {visitedBlocks.Count} squares of 3 m.";
        yield return "Goals:";
        foreach (var gl in goals)
            yield return string.Format(CultureInfo.InvariantCulture, "  {0,-4} {1} at {2:0.0} {3:0.0} {4:0.0}{5}",
                gl.ReachedAt != null ? "yes" : "NO", gl.Name, gl.At.X, gl.At.Y, gl.At.Z,
                gl.ReachedAt is double t ? $" ({t:0.0} s)" : gl.Why != null ? $" ({gl.Why})" : " (not reached in time)");
        if (goals.Count == 0) yield return "  (none in this level)";
        yield return failedMoves == 0 ? "Every move it tried worked." : $"Moves the map allows that the bot couldn't make ({failedMoves} tries, {failureGroups.Count} places):";
        foreach (var (line, count, first) in failureGroups.Values.OrderBy(f => f.First).Take(20))
            yield return FormattableString.Invariant($"  {line}{(count > 1 ? $" (x{count})" : "")}, first at {first:0.0} s");
    }

    public void Step(GameScene game, Player p)
    {
        if (!ReferenceEquals(scene, game)) Setup(game);
        float dt = Clock.Delta;
        jumpCooldown -= dt;
        Input.FakeDown.Clear();
        Input.FakeMouseDelta = Vector2.Zero;
        if (p.IsDead) return;

        // On a ledge, a pole or a swing: push on and jump to climb up (or across).
        if (p.State is PlayerState.Hanging or PlayerState.OnPole or PlayerState.Swinging)
        {
            hangTime += dt;
            // Camera behind, so forward is up the wall or pipe (the player faces it), like a player climbing.
            var cam = game.TestCamera;
            float want = MathF.Atan2(-p.Facing.X, -p.Facing.Z);
            Input.FakeMouseDelta = new Vector2(-MathF.IEEERemainder(want - cam.Yaw, MathF.Tau) / cam.MouseSensitivity, 0f);
            Input.FakeDown.Add(GameActions.MoveForward);
            // Up a pipe or ladder, holding on is enough: a jump there leaps off it (sideways, or kicked away).
            if (p.State != PlayerState.OnPole && hangTime > 0.35f && jumpCooldown <= 0f) { Input.FakePress(GameActions.Jump); jumpCooldown = 0.6f; }
            return;
        }
        hangTime = 0f;
        if (p.State is PlayerState.ClimbingUp or PlayerState.Vaulting) return;

        int? hereN = g.NodeNear(p.Position);
        if (p.State == PlayerState.Airborne || hereN is not int here)
        {
            // Jumping about without getting anywhere is being stuck too.
            sinceProgress += dt;
            if (sinceProgress > 5f && lastNode >= 0 && field.Next(lastNode) is int stuckTo && stuckTo >= 0)
            {
                Fail(lastNode, stuckTo, field.NextHow(lastNode), "kept jumping, got nowhere");
                return;
            }
            // In the air: keep going the way we were going (the jump was aimed on the ground).
            if (lastNode >= 0 && field.Next(lastNode) is int n && n >= 0) Steer(game, p, g.Position(n), field.NextHow(lastNode));
            return;
        }

        // Landed after a jump somewhere it wasn't meant to go (and lower): the jump fails, out it goes.
        if (jumpFrom >= 0 && here != jumpTo && here != jumpFrom)
        {
            if (g.H[here] < g.H[jumpTo] - 0.8f) Fail(jumpFrom, jumpTo, jumpHow, jumpHow == How.Climb ? "jumped and didn't catch the edge" : "jumped and fell short");
            jumpFrom = jumpTo = -1;
        }
        else if (here == jumpTo) jumpFrom = jumpTo = -1;

        // Progress is getting nearer the target along the field, not just moving: shuffling between two spots isn't progress.
        lastNode = here;
        float left = field.Distance(here);
        if (left < bestLeft - 0.5f) { bestLeft = left; sinceProgress = 0f; }
        else sinceProgress += dt;
        var pos = g.Position(here);
        visitedBlocks.Add(((int)MathF.Floor(pos.X / 3f), (int)MathF.Floor(pos.Z / 3f)));

        // At a target (or near enough to a goal point): tick it off and aim for the next.
        foreach (var gl in goals.Where(gl => gl.ReachedAt == null && gl.Node >= 0 && !gl.Exit))
            if (Vector3.Distance(p.Position, gl.At) < 1.3f || gl.Node == here) { gl.ReachedAt = Clock.Now; Retarget(); }
        sinceRebuild += dt;
        if (phase == Phase.Explore && (sinceRebuild > 2f || field.Distance(here) == 0f)) Retarget();

        int nxt = field.Next(here);
        if (nxt < 0 && sinceRebuild < 0.5f) return;   // a rebuild costs tens of ms: not every frame while it has no way on
        if (nxt < 0)
        {
            if (float.IsPositiveInfinity(field.Distance(here)))
            {
                foreach (var gl in goals.Where(gl => gl.ReachedAt == null && gl.Why == null && PhaseOf(gl) == phase)) gl.Why = "no way there from where the bot got to";
                if (phase < FlowBot.Phase.Done) phase++;
            }
            Retarget();
            return;
        }

        // Stuck on the same spot: this move doesn't work.
        if (sinceProgress > 3.5f)
        {
            Fail(here, nxt, field.NextHow(here), "stuck");
            sinceProgress = 0f;
            return;
        }
        // A ladder, pipe or chain of holds (MapTool.AddLinks): head for its foot or first hold, not the top it leads to.
        bool link = g.Via.TryGetValue(MapTool.Grid.Pair(here, nxt), out Vector3 via);
        Steer(game, p, link ? via : g.Position(nxt), field.NextHow(here));

        // Jumps and grabs: take off at the right moment.
        How how = field.NextHow(here);
        Vector3 to = link ? new Vector3(via.X, g.H[nxt], via.Z) : g.Position(nxt);
        Vector2 flat = new(to.X - p.Position.X, to.Z - p.Position.Z);
        float d = flat.Length();
        if (how is How.Jump or How.Climb && jumpCooldown <= 0f && d > 0.05f)
        {
            // Take off the way a player judges it: at the edge of a gap, or right in front of the wall to get up
            // (the target spot itself can be well past the edge, so its distance alone is no guide).
            Vector3 dir = new(flat.X / d, 0f, flat.Y / d);
            float dh = to.Y - p.Position.Y;
            var ahead = p.Position + dir * 0.55f + new Vector3(0f, 0.4f, 0f);
            bool groundAhead = game.TestWorld.Raycast(ahead, -Vector3.UnitY, 0.9f, out _, out _, c => c.Solid && !c.Fallen);
            bool wallAhead = game.TestWorld.Raycast(p.Position + new Vector3(0f, 0.9f, 0f), dir, GameSettings.PlayerRadius + 0.6f, out _, out _, c => c.Solid && !c.Fallen);
            DebugDraw.Ray(p.Position + new Vector3(0f, 0.9f, 0f), dir, GameSettings.PlayerRadius + 0.6f, wallAhead);
            bool up = dh > GameSettings.StepHeight;
            // Over a gap, or over something low in the way (a trunk); up onto something when it's right in front.
            if ((how == How.Jump && !up && (!groundAhead || wallAhead) && d > 0.6f) || (up && (wallAhead || d < 1.2f))) Jump(here, nxt, how);
        }

        if (DebugDraw.On) ShowPath(here);
    }

    Phase PhaseOf(Goal gl) => gl.Exit ? FlowBot.Phase.Exits : FlowBot.Phase.Goals;

    void Jump(int from, int to, How how)
    {
        var a = g.Position(from); var b = g.Position(to);
        EventLog.Add("flowbot", how == How.Climb ? "grab" : "jump", FormattableString.Invariant($"{a.X:0.0} {a.Y:0.0} {a.Z:0.0} -> {b.X:0.0} {b.Y:0.0} {b.Z:0.0}"));
        Input.FakePress(GameActions.Jump);
        jumpCooldown = 0.5f;
        jumpFrom = from; jumpTo = to; jumpHow = how;
    }

    // Failures, grouped: the same kind of move from about the same place to about the same place is one line.
    readonly Dictionary<string, (string Line, int Count, double First)> failureGroups = new();

    void Fail(int from, int to, How how, string why)
    {
        field.Ban(from, to, how);
        failedMoves++;
        var a = g.Position(from); var b = g.Position(to);
        string key = $"{how}|{MathF.Round(a.X / 2)}|{MathF.Round(a.Z / 2)}|{MathF.Round(b.X / 2)}|{MathF.Round(b.Z / 2)}|{why}";
        string line = string.Format(CultureInfo.InvariantCulture, "{0} from {1:0.0} {2:0.0} {3:0.0} to {4:0.0} {5:0.0} {6:0.0} ({7:0.0} m across, {8:+0.0;-0.0} m up): {9}",
            how, a.X, a.Y, a.Z, b.X, b.Y, b.Z, Vector2.Distance(new(a.X, a.Z), new(b.X, b.Z)), b.Y - a.Y, why);
        failureGroups[key] = failureGroups.TryGetValue(key, out var old) ? (old.Line, old.Count + 1, old.First) : (line, 1, Clock.Now);
        EventLog.Add("flowbot", "failed", line);
        Retarget();
    }

    /// <summary>Turn the camera (with the mouse, like a player) so "forward" points at the next spot, and walk or run there.</summary>
    static void Steer(GameScene game, Player p, Vector3 to, How how)
    {
        var cam = game.TestCamera;
        Vector2 d = new(to.X - p.Position.X, to.Z - p.Position.Z);
        if (d.LengthSquared() > 1e-4f)
        {
            float want = MathF.Atan2(-d.X, -d.Y);
            float diff = MathF.IEEERemainder(want - cam.Yaw, MathF.Tau);
            // The camera turns by Yaw -= mouse.X * sensitivity: this much mouse turns it all the way in one frame.
            Input.FakeMouseDelta = new Vector2(-diff / cam.MouseSensitivity, (0.35f - cam.Pitch) / cam.MouseSensitivity);
        }
        Input.FakeDown.Add(GameActions.MoveForward);
        if (how == How.Jump || how == How.Climb || d.Length() > 3f) Input.FakeDown.Add(GameActions.Run);
    }

    void Setup(GameScene game)
    {
        scene = game;
        levelsSeen++;
        var level = game.TestLevel;
        var world = game.TestWorld;
        g = MapTool.Surfaces(level, world, MapTool.Area(level, world), GridCell);
        field = new FlowField(world, g, MoveRadius);
        goals.Clear();
        void Point(string name, float[] at) => goals.Add(new Goal { Name = name, At = new Vector3(at[0], at[1], at[2]), Node = NearestNode(new Vector3(at[0], at[1], at[2]), 1.6f) });
        foreach (var k in PointKinds.All)
            foreach (var t in k.List(level)) Point(k.Word, t);
        foreach (var t in ExtraGoals) Point("goal", t);   // "--goals": places asked for on the command line
        // The story's way through: checkpoints and the chapter's end (the map tool's "things to get to" too).
        foreach (var b in level.Boxes.Where(b => (b.Checkpoint || b.EndChapter) && string.IsNullOrWhiteSpace(b.GoToLevel)))
        {
            var a = b.Bounds();
            var at = new Vector3(a.Center.X, a.Min.Y, a.Center.Z);
            // The chapter's end ends the run like an exit does: it's the last thing gone for.
            goals.Add(new Goal { Name = b.EndChapter ? "end of chapter" : "checkpoint", At = at, Exit = b.EndChapter,
                                 Node = NearestNode(at, MathF.Max(1.6f, MathF.Max(a.Size.X, a.Size.Z) / 2f)) });
        }
        foreach (var b in level.Boxes.Where(b => !string.IsNullOrWhiteSpace(b.GoToLevel)))
        {
            var a = b.Bounds();
            goals.Add(new Goal { Name = "exit to " + b.GoToLevel, At = new Vector3(a.Center.X, a.Min.Y, a.Center.Z), Exit = true, Node = NearestNode(new Vector3(a.Center.X, a.Min.Y, a.Center.Z), MathF.Max(a.Size.X, a.Size.Z)) });
        }
        foreach (var gl in goals.Where(gl => gl.Node < 0)) gl.Why = "nowhere to stand near it";
        phase = FlowBot.Phase.Goals;
        lastNode = jumpFrom = jumpTo = -1;
        sinceProgress = 0f;
        Retarget();
    }

    int NearestNode(Vector3 at, float reach)
    {
        int best = -1; float bestD = float.MaxValue;
        for (int n = 0; n < g.H.Count; n++)
        {
            var p = g.Position(n);
            float across = Vector2.Distance(new(p.X, p.Z), new(at.X, at.Z)), up = MathF.Abs(p.Y - at.Y);
            if (across <= reach && up <= 1.6f && across + up < bestD) { bestD = across + up; best = n; }
        }
        return best;
    }

    /// <summary>Pick the targets for this phase and flood the field from them (only when they change, as the tip says).</summary>
    void Retarget()
    {
        sinceRebuild = 0f;
        bestLeft = float.PositiveInfinity;   // a new field: distances start again
        sinceProgress = 0f;
        // Enemies are the torches: the flow goes round them.
        Array.Clear(field.Extra);
        foreach (var e in scene!.Entities.OfType<Enemy>().Where(e => e.IsAlive && !e.IsDefeated))
            for (int n = 0; n < g.H.Count; n++)
            {
                float d = Vector3.Distance(g.Position(n), e.Position);
                if (d < EnemyAvoidRadius) field.Extra[n] += EnemyCost * (1f - d / EnemyAvoidRadius);
            }

        for (; phase < FlowBot.Phase.Done; phase++)   // "<", not "!=": stepped past Done, "!=" never ends (it hung on short levels)
        {
            List<int> targets = phase switch
            {
                FlowBot.Phase.Goals => goals.Where(gl => !gl.Exit && gl.ReachedAt == null && gl.Why == null).Select(gl => gl.Node).ToList(),
                FlowBot.Phase.Explore => Enumerable.Range(0, g.H.Count).Where(n =>
                {
                    var p = g.Position(n);
                    return !visitedBlocks.Contains(((int)MathF.Floor(p.X / 3f), (int)MathF.Floor(p.Z / 3f)));
                }).ToList(),
                FlowBot.Phase.Exits => goals.Where(gl => gl.Exit && gl.Why == null).Select(gl => gl.Node).ToList(),
                _ => new List<int>(),
            };
            if (targets.Count == 0) continue;
            field.Rebuild(targets);
            if (lastNode >= 0 && float.IsPositiveInfinity(field.Distance(lastNode)) && phase != FlowBot.Phase.Explore)
            {
                foreach (var gl in goals.Where(gl => gl.ReachedAt == null && gl.Why == null && PhaseOf(gl) == phase)) gl.Why = "no way there from where the bot got to";
                continue;
            }
            target = $"{phase}: {targets.Count} target(s)";
            if (lastNode < 0 || !float.IsPositiveInfinity(field.Distance(lastNode))) return;
        }
    }

    /// <summary>Debug drawing: the next 30 steps the arrows lead to, coloured by move, and the current targets' count.</summary>
    void ShowPath(int from)
    {
        int n = from;
        for (int i = 0; i < 30 && field.Next(n) is int m && m >= 0; i++, n = m)
        {
            How how = field.NextHow(n);
            DebugDraw.Line(g.Position(n) + new Vector3(0, 0.15f, 0), g.Position(m) + new Vector3(0, 0.15f, 0),
                how == How.Walk ? DebugDraw.Good : how == How.Jump ? DebugDraw.Note : DebugDraw.Bad);
        }
        DebugDraw.Text(g.Position(from) + new Vector3(0, 2.6f, 0), target, DebugDraw.Info);
    }
}
