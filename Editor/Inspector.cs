using System.Collections;
using System.Numerics;
using System.Reflection;
using Raylib_cs;
using RelicEngine.Game;
using static Raylib_cs.Raylib;

namespace RelicEngine.Editor;

/// <summary>
/// Builds the property panel straight from the level format, so every field of every object can be
/// edited (and a field added to the format later shows up here by itself).
/// Friendly names and help text live in the Labels table below.
/// </summary>
public sealed class Inspector
{
    /// <summary>Called with (field id, change) for every edit, so the editor can record undo and refresh.</summary>
    readonly Action<string, Action> edit;
    readonly Func<LevelData> level;

    public Inspector(Func<LevelData> level, Action<string, Action> edit)
    {
        this.level = level;
        this.edit = edit;
    }

    const float RowH = 30, Gap = 4, LabelW = 132;

    // ---------------------------------------------------------------- names and help

    static readonly Dictionary<string, (string Label, string Help)> Labels = new()
    {
        ["Position"] = ("Position", "Where it is: x (left/right), y (up), z (forward/back)"),
        ["Size"] = ("Size", "Width, height and depth in meters"),
        ["Color"] = ("Color", "Its color (photo textures add detail on top)"),
        ["Climbable"] = ("Climbable", "The player can grab its top edge and climb up"),
        ["Dynamic"] = ("Physics", "A real physics object: it falls, tumbles and stacks; the player shoves it and bullets knock it"),
        ["Mass"] = ("Mass", "Kilograms (empty = worked out from its size). Heavier is harder to shove"),
        ["PhysicsShape"] = ("Rolls like", "box (the default) or sphere: a sphere rolls (boulders, drums on their side)"),
        ["BlocksCamera"] = ("Blocks camera", "The camera moves in front of it instead of seeing through it"),
        ["Hidden"] = ("Invisible", "Can't be seen. Solid + invisible = invisible wall; not solid + invisible = an event zone"),
        ["Style"] = ("Look", "box: plain block · rock: mossy boulder · tree: tree as tall as the box · ruin: old stonework"),
        ["Tag"] = ("Name tag", "Optional name. Shows in the game's Teleport list; some story systems look for a tag (e.g. hull)"),
        ["Model"] = ("Model", "A Blender model drawn filling the box"),
        ["Surface"] = ("Texture", "Photo texture laid over it (auto = rock for rocks, stone for ruins, bark for trees)"),
        ["Flip"] = ("Facing", "Which way the model faces"),
        ["Shape"] = ("Shape", "What kind of scenery this is"),
        ["Radius"] = ("Radius", "How big around it is (meters)"),
        ["RadiusTop"] = ("Top radius", "Make the top narrower or wider than the bottom"),
        ["Height"] = ("Height", "How tall it is (meters)"),
        ["Hazy"] = ("Fade with distance", "For far-off scenery like islands on the horizon"),
        ["Outline"] = ("Edge lines", "Draw lines around the edges"),
        ["Points"] = ("Path points", "The points it runs through (drag the white balls in the view)"),
        ["Closed"] = ("Loop", "Join the last point back to the first"),
        ["Seed"] = ("Variation", "Change this for a different random arrangement"),
        ["Barnacles"] = ("Barnacles", "How many barnacles cover it"),
        ["Count"] = ("Amount", "How many leaves / blades / stones"),
        ["Health"] = ("Health", "How many hits it takes"),
        ["Solid"] = ("Solid", "You bump into it and can stand on it. Off: you walk right through it"),
        ["Turn"] = ("Facing", "Which way it faces (models, rocks and trees). R turns it a quarter turn"),
        ["Say"] = ("Show subtitle", "A line of subtitle shown when the player touches it"),
        ["Checkpoint"] = ("Checkpoint", "Dying restarts the player here once they've touched it"),
        ["GoToLevel"] = ("Go to level", "Touching it takes the player to this level"),
        ["CutsceneText"] = ("Cutscene text", "Shown on a cutscene screen on the way (leave empty to go straight there)"),
        ["Once"] = ("Only once", "Off: it happens every time the player touches it"),
        ["Collapse"] = ("Sets off collapse", "Touching it makes this collapse group fall apart"),
        ["Crumble"] = ("Crumbles", "Falls when climbed on: just after the player leaves it, or after shaking while they're on it"),
        ["CrumbleDelay"] = ("Crumble delay", "Seconds: after leaving it (Crumbles after) or of shaking (Gives way). Empty = the usual"),
        ["Group"] = ("Collapse group", "Everything with the same group name falls together when a Collapse event sets it off"),
        ["Type"] = ("Enemy type", "Which kind of enemy (from EnemyTypes.cs)"),
        ["StartSubtitle"] = ("Opening subtitle", "A line of subtitle when the level starts"),
        ["Name"] = ("Level name", "Shown in the dev menu and the level list"),
        ["PlayerSpawn"] = ("Player start", "Where the player starts"),
        ["PlayerSpawnYawDegrees"] = ("Start facing", "Which way the player faces at the start, in degrees"),
        ["SkyColor"] = ("Sky (horizon)", "Sky color at the horizon; also the fog color"),
        ["SkyTopColor"] = ("Sky (overhead)", "Sky color straight up"),
        ["WaterLevel"] = ("Water", "Sea or river water at this height"),
        ["WaterDeepColor"] = ("Deep water", "Water color in deep parts"),
        ["WaterShallowColor"] = ("Shallow water", "Water color in shallow parts"),
        ["WaveScale"] = ("Wave size", "1 = ocean swell, 0.05 = calm stream"),
        ["Lighting"] = ("Sunlight & fog", "Sun, shade and distance haze"),
        ["SunDirection"] = ("Sun direction", "Where the sunlight comes from"),
        ["SunColor"] = ("Sun color", ""),
        ["SunStrength"] = ("Sun strength", ""),
        ["AmbientColor"] = ("Shade color", "Light in the shadows"),
        ["FogStart"] = ("Fog starts at", "Meters from the camera"),
        ["FogEnd"] = ("Fully foggy at", "Meters from the camera; nothing past this is drawn"),
        ["GroundCalm"] = ("Calm ground", "0-1: tones down busy ground textures so the plants stand out"),
        ["Moss"] = ("Moss patches", "0-1: big soft patches of moss and damp earth over the ground"),
        ["Mist"] = ("Ground mist", "0-1: low mist lying in the hollows, drifting slowly"),
        ["MistHeight"] = ("Mist height", "How tall the mist is, in meters"),
        ["MistFloor"] = ("Mist lies at", "The height the mist sits on (usually the ground)"),
        ["MistColor"] = ("Mist color", ""),
        ["Intensity"] = ("Brightness", "How bright the light is (1.5 is a torch)"),
        ["Flicker"] = ("Flicker", "0 = steady, 0.3 = a fire. Empty: torches flicker, lamps don't"),
        ["Shadows"] = ("Sun shadows", "The sun casts real shadows"),
        ["BounceColor"] = ("Ground bounce", "Light bounced up off the ground, on surfaces facing down (empty = from the shade color)"),
        ["Specular"] = ("Sun highlights", "Glints on stone, rock and glossy leaves (0 = matte)"),
        ["Exposure"] = ("Exposure", "How bright the final picture is"),
        ["Bloom"] = ("Bloom", "Bright things glow"),
        ["SunShafts"] = ("Sun shafts", "Rays of sunlight streaming past trees and edges when you look toward the sun"),
        ["AmbientOcclusion"] = ("Ambient occlusion", "Soft darkening in corners, under ledges and between plants"),
        ["Saturation"] = ("Saturation", "How strong the colors are"),
        ["Contrast"] = ("Contrast", ""),
        ["Ambience"] = ("Ambience", "Life in the background: falling leaves, butterflies, birds overhead, drifting mist"),
        ["EnemyWaves"] = ("Enemy boat waves", "Boats full of enemies that come one after another (needs water)"),
        ["FirstBoatDelay"] = ("First boat after", "Seconds after the level starts"),
        ["BoatInterval"] = ("Between boats", "Seconds between boats"),
        ["BoardingTime"] = ("Boarding after", "Seconds before the crew dive in and swim over to board"),
        ["CrewPerBoat"] = ("Crew per boat", ""),
        ["MaxBoats"] = ("Number of boats", "0 = they keep coming forever"),
        ["EnemyType"] = ("Enemy type", "From EnemyTypes.cs"),
        ["BoardTag"] = ("Boat to board", "Tag of the box the enemies swim to and climb"),
        ["Lanes"] = ("Boat routes", "Each route: where a boat starts far out, and where it stops"),
        ["From"] = ("Starts at", "x, z far out at sea"),
        ["To"] = ("Stops at", "x, z near the action"),
        ["RescuePlane"] = ("Rescue plane", "A seaplane that flies in and lands (needs water)"),
        ["Delay"] = ("Delay", "Seconds after it's triggered"),
        ["ApproachPath"] = ("Flight path", "The plane flies through these points and stops at the last one"),
        ["RpgAmbush"] = ("RPG boat", "One last boat with an RPG; its rocket hit cuts to the cutscene and the next level"),
        ["FireDelay"] = ("Fires after", "Seconds after it stops"),
        ["NextLevel"] = ("Then go to", "The level that loads after the cutscene"),
        ["LoadingText"] = ("Cutscene text", "Text on the cutscene screen"),
    };

    static (string Label, string Help) Info(string name)
        => Labels.TryGetValue(name, out var v) ? v : (LevelItems.Pretty(SplitWords(name)), "");

    static string SplitWords(string s)
    {
        var sb = new System.Text.StringBuilder();
        for (int i = 0; i < s.Length; i++)
        {
            if (i > 0 && char.IsUpper(s[i])) sb.Append(' ').Append(char.ToLowerInvariant(s[i]));
            else sb.Append(s[i]);
        }
        return sb.ToString();
    }

    static readonly string[] Styles = { "box", "rock", "tree", "ruin" };
    static readonly string[] Shapes =
    {
        "box", "cylinder", "cone", "model", "bush", "fern", "grass", "groundcover", "pebbles", "rope", "liana",
        "glyphs", "poster", "graffiti", "coffin", "waterfall", "flow", "lightshaft", "torch", "lantern", "light",
    };
    static readonly string[] SurfaceChoices = { "(auto)", "none", "ground", "rock", "stone", "bark" };
    static readonly string[] AmbienceChoices = { "(none)", "jungle", "sea" };

    /// <summary>Which DecorData fields matter for each shape (the rest are hidden to keep it simple).</summary>
    static readonly Dictionary<string, string[]> DecorFields = new()
    {
        ["box"] = new[] { "Position", "Size", "Color", "Hazy" },
        ["cylinder"] = new[] { "Position", "Radius", "RadiusTop", "Height", "Color", "Outline", "Hazy" },
        ["cone"] = new[] { "Position", "Radius", "Height", "Color", "Hazy" },
        ["model"] = new[] { "Model", "Position", "Size", "Surface", "Flip", "Seed" },
        ["bush"] = new[] { "Position", "Radius", "Seed" },
        ["fern"] = new[] { "Position", "Radius", "Count", "Seed" },
        ["grass"] = new[] { "Position", "Radius", "Count", "Seed" },
        ["groundcover"] = new[] { "Position", "Radius", "Count", "Seed" },
        ["pebbles"] = new[] { "Position", "Radius", "Count", "Seed" },
        ["rope"] = new[] { "Points", "Radius", "Color", "Closed" },
        ["liana"] = new[] { "Points", "Radius", "Color" },
        ["lightshaft"] = new[] { "Points", "Radius", "Color" },
        ["glyphs"] = new[] { "Position", "Size", "Color", "Seed" },
        ["poster"] = new[] { "Position", "Size", "Seed" },
        ["graffiti"] = new[] { "Position", "Size", "Color", "Seed" },
        ["coffin"] = new[] { "Position", "Size", "Color", "Seed", "Barnacles" },
        ["waterfall"] = new[] { "Position", "Size" },
        ["flow"] = new[] { "Position", "Size" },
        ["torch"] = new[] { "Position", "Radius", "Color", "Intensity", "Flicker" },
        ["lantern"] = new[] { "Position", "Radius", "Color", "Intensity", "Flicker" },
        ["light"] = new[] { "Position", "Radius", "Color", "Intensity", "Flicker" },
    };

    /// <summary>Shared properties every piece of scenery can have, whatever its shape.</summary>
    static readonly string[] ThingFields = { "Tag", "Solid", "Climbable", "BlocksCamera", "Say", "Checkpoint", "GoToLevel", "CutsceneText", "Once", "Collapse" };

    /// <summary>What happens when the player touches it: drawn in its own section.</summary>
    static readonly HashSet<string> BehaviorFields = new() { "Say", "Checkpoint", "GoToLevel", "CutsceneText", "Once", "Collapse" };

    static float StepFor(string name) => name switch
    {
        "Radius" or "RadiusTop" or "SunStrength" or "WaveScale" or "GroundCalm" or "Moss" or "Mist" or "Specular" or "Exposure" or "Bloom"
            or "SunShafts" or "AmbientOcclusion" or "Saturation" or "Contrast" or "Flicker" => 0.05f,
        "Intensity" => 0.1f,
        "PlayerSpawnYawDegrees" => 15f,
        "Health" => 10f,
        "FirstBoatDelay" or "BoatInterval" or "BoardingTime" or "Delay" or "FireDelay" => 1f,
        "FogStart" or "FogEnd" => 5f,
        _ => EditorSession.Snap ? EditorSession.SnapStep : 0.1f,
    };

    // ---------------------------------------------------------------- drawing

    /// <summary>Draws every editable field of obj. y moves down as rows are added.</summary>
    public void Draw(object obj, string path, float x, ref float y, float w, Func<PropertyInfo, bool>? show = null)
    {
        var props = obj.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance)
                       .Where(p => p.CanRead && p.CanWrite && p.Name != "Flip").ToList();
        if (obj is DecorData decor && DecorFields.TryGetValue(decor.Shape, out var wanted))
            props = props.Where(p => p.Name == "Shape" || wanted.Contains(p.Name) || ThingFields.Contains(p.Name)
                                     || (p.Name == "Turn" && decor.Shape == "model")).ToList();
        if (obj is ThingData thing)
        {
            // Climbing and the camera only matter for solid things; cutscene text only with a level to go to.
            if (!thing.Solid) props = props.Where(p => p.Name is not ("Climbable" or "BlocksCamera")).ToList();
            if (string.IsNullOrWhiteSpace(thing.GoToLevel)) props = props.Where(p => p.Name != "CutsceneText").ToList();
            if (!thing.HasBehavior) props = props.Where(p => p.Name != "Once").ToList();
            // Only solid blocks crumble (scenery is drawn in one go and can't fall apart piece by piece).
            if (obj is not BoxData || !thing.Solid) props = props.Where(p => p.Name is not ("Crumble" or "CrumbleDelay" or "Group")).ToList();
            if (thing.Crumble == null) props = props.Where(p => p.Name != "CrumbleDelay").ToList();
            // Physics: solid blocks only; its mass and shape only once it's a physics object (and never with crumbling).
            if (obj is not BoxData || !thing.Solid || thing.Crumbles) props = props.Where(p => p.Name != "Dynamic").ToList();
            if (obj is not BoxData { Dynamic: true }) props = props.Where(p => p.Name is not ("Mass" or "PhysicsShape")).ToList();
            if (obj is BoxData b && string.IsNullOrEmpty(b.Model) && b.Style is not ("rock" or "tree"))
                props = props.Where(p => p.Name != "Turn").ToList();
        }
        if (show != null) props = props.Where(show).ToList();

        foreach (var p in props.Where(p => !BehaviorFields.Contains(p.Name)))
            Row(obj, p, path + "." + p.Name, x, ref y, w);

        var behaviors = props.Where(p => BehaviorFields.Contains(p.Name)).ToList();
        if (behaviors.Count > 0)
        {
            y += 6;
            Ui.SectionHeader(new Rectangle(x - 6, y, w + 6, 24), "When the player touches it");
            y += 28;
            Ui.Text(obj is ThingData { Solid: false } ? "Walking into it sets these off." : "Bumping into or standing on it sets these off.",
                    x, y, 13, Theme.TextFaint);
            y += 22;
            foreach (var p in behaviors) Row(obj, p, path + "." + p.Name, x, ref y, w);
        }
    }

    void Row(object obj, PropertyInfo p, string id, float x, ref float y, float w)
    {
        var (label, help) = Info(p.Name);
        Type t = p.PropertyType;
        object? value = p.GetValue(obj);
        float rowY = y;
        var labelRect = new Rectangle(x, y, LabelW, RowH);
        var field = new Rectangle(x + LabelW, y + 2, w - LabelW, RowH - 4);
        void Label()
        {
            Ui.Text(Ui.Fit(label, LabelW - 8, 15), x, rowY + 6, 15, Theme.TextDim);
            if (Ui.Hover(labelRect) && help.Length > 0) Ui.Hint = help;
        }
        void Set(object? v) => edit(id, () => p.SetValue(obj, v));

        // ---- numbers
        if (t == typeof(float))
        {
            Label();
            if (Ui.Number(id, field, (float)value!, StepFor(p.Name), out float v, help)) Set(v);
            y += RowH + Gap;
        }
        else if (t == typeof(int))
        {
            Label();
            if (Ui.Number(id, field, (int)value!, 1f, out float v, help)) Set((int)MathF.Round(v));
            y += RowH + Gap;
        }
        else if (t == typeof(float?))
        {
            bool on = value != null;
            if (Ui.Toggle(new Rectangle(x, y, w, RowH), label, on, out bool now, help))
                Set(now ? (float?)(p.Name == "WaterLevel" ? 0f : 1f) : null);
            y += RowH + Gap;
            if (value is float f)
            {
                Ui.Text("height", x + 14, y + 6, 13, Theme.TextFaint);
                if (Ui.Number(id, field with { Y = y + 2 }, f, StepFor(p.Name), out float v, help)) Set((float?)v);
                y += RowH + Gap;
            }
        }
        else if (t == typeof(int?) && p.Name == "Turn")
        {
            Label();
            string current = value is int turn ? (((turn % 4) + 4) % 4).ToString() : "random";
            Ui.Dropdown(id, field, current, new[] { "random", "0", "1", "2", "3" },
                c => Set(c == "random" ? null : (int?)int.Parse(c)), help,
                c => c switch { "0" => "Normal", "1" => "Turned 90°", "2" => "Turned around (180°)", "3" => "Turned 270°", _ => "Random (variety)" });
            y += RowH + Gap;
        }
        else if (t == typeof(int?))
        {
            bool on = value != null;
            if (Ui.Toggle(new Rectangle(x, y, w, RowH), label + (on ? "" : "  (random)"), on, out bool now, help))
                Set(now ? (int?)new Random().Next(1, 999) : null);
            y += RowH + Gap;
            if (value is int iv)
            {
                if (Ui.Number(id, field with { Y = y + 2 }, iv, 1f, out float v, help)) Set((int?)(int)MathF.Round(v));
                y += RowH + Gap;
            }
        }
        // ---- switches
        else if (t == typeof(bool))
        {
            if (Ui.Toggle(new Rectangle(x, y, w, RowH), label, (bool)value!, out bool now, help)) Set(now);
            y += RowH + Gap;
        }
        else if (t == typeof(bool?))
        {
            Label();
            string current = value is bool b ? (b ? "turned" : "normal") : "random";
            Ui.Dropdown(id, field, current, new[] { "random", "normal", "turned" },
                c => Set(c switch { "normal" => (bool?)false, "turned" => (bool?)true, _ => null }), help,
                c => c switch { "normal" => "Normal", "turned" => "Turned around (180°)", _ => "Random (variety)" });
            y += RowH + Gap;
        }
        // ---- text
        else if (t == typeof(string))
        {
            Label();
            StringField(obj, p, id, field, value as string, help, Set);
            y += RowH + Gap;
        }
        // ---- vectors and point lists
        else if (t == typeof(float[]))
        {
            Label();
            var arr = value as float[] ?? new float[p.Name is "From" or "To" ? 2 : 3];
            VectorFields(id, field, arr, p.Name is "From" or "To", help, Set);
            y += RowH + Gap;
        }
        else if (t == typeof(List<float[]>))
        {
            var list = (List<float[]>)value!;
            Ui.Text(label, x, y + 6, 15, Theme.TextDim);
            if (help.Length > 0 && Ui.Hover(labelRect)) Ui.Hint = help;
            y += RowH;
            for (int i = 0; i < list.Count; i++)
            {
                int k = i;
                Ui.Text($"{i + 1}", x + 10, y + 6, 13, Theme.TextFaint);
                var row = new Rectangle(x + 30, y + 2, w - 64, RowH - 4);
                VectorFields(id + "[" + i + "]", row, list[i], false, help, v => edit(id + "[" + k + "]", () => list[k] = (float[])v!));
                if (Ui.Button(new Rectangle(x + w - 28, y + 2, 28, RowH - 4), "×", Ui.Style.Ghost, "Remove this point"))
                    edit(id + "-remove", () => list.RemoveAt(k));
                y += RowH + Gap;
            }
            if (Ui.Button(new Rectangle(x + 30, y, w - 30, RowH - 4), "+ Add point", Ui.Style.Normal, "Adds a point after the last one"))
                edit(id + "-add", () =>
                {
                    var last = list.Count > 0 ? list[^1] : new float[3];
                    var next = (float[])last.Clone();
                    if (next.Length >= 3) next[0] += 1f;
                    list.Add(next);
                });
            y += RowH + Gap;
        }
        // ---- lists of objects (boat routes)
        else if (t.IsGenericType && t.GetGenericTypeDefinition() == typeof(List<>) && t.GetGenericArguments()[0].IsClass)
        {
            var list = (IList)value!;
            Type itemType = t.GetGenericArguments()[0];
            Ui.Text(label, x, y + 6, 15, Theme.TextDim);
            if (help.Length > 0 && Ui.Hover(labelRect)) Ui.Hint = help;
            y += RowH;
            for (int i = 0; i < list.Count; i++)
            {
                int k = i;
                var head = new Rectangle(x + 10, y, w - 10, 24);
                Ui.Fill(head, Theme.PanelAlt);
                Ui.Text($"{Info(p.Name).Label.TrimEnd('s')} {i + 1}", head.X + 8, head.Y + 4, 13, Theme.TextDim, bold: true);
                if (Ui.Button(new Rectangle(head.X + head.Width - 26, head.Y + 1, 24, 22), "×", Ui.Style.Ghost, "Remove"))
                    edit(id + "-remove", () => list.RemoveAt(k));
                y += 28;
                if (k < list.Count) Draw(list[k]!, id + "[" + k + "]", x + 10, ref y, w - 10);
            }
            if (Ui.Button(new Rectangle(x + 10, y, w - 10, RowH - 4), "+ Add " + Info(p.Name).Label.ToLowerInvariant().TrimEnd('s'), Ui.Style.Normal))
                edit(id + "-add", () => list.Add(NewItem(itemType, list)));
            y += RowH + Gap;
        }
        // ---- optional systems (sunlight, enemy waves, plane, RPG boat)
        else if (t.IsClass)
        {
            if (value == null)
            {
                if (Ui.Button(new Rectangle(x, y, w, RowH), "+ Add " + label.ToLowerInvariant(), Ui.Style.Normal, help))
                    edit(id + "-add", () => p.SetValue(obj, NewSystem(t)));
                y += RowH + Gap;
            }
            else
            {
                Ui.SectionHeader(new Rectangle(x - 6, y, w + 6, 24), label);
                if (help.Length > 0 && Ui.Hover(new Rectangle(x, y, w, 24))) Ui.Hint = help;
                y += 30;
                Draw(value, id, x + 6, ref y, w - 6);
                if (Ui.Button(new Rectangle(x + 6, y, w - 6, RowH - 4), "Remove " + label.ToLowerInvariant(), Ui.Style.Ghost))
                    edit(id + "-remove", () => p.SetValue(obj, null));
                y += RowH + Gap;
            }
        }
    }

    void StringField(object obj, PropertyInfo p, string id, Rectangle field, string? value, string help, Action<object?> set)
    {
        string name = p.Name;
        if (name.EndsWith("Color"))
        {
            if (value == null && name == "SkyTopColor")
            {
                if (Ui.Button(field, "+ Add", Ui.Style.Normal, "Give the sky a different color overhead")) set("#4F86C0");
                return;
            }
            Ui.ColorField(id, field, value ?? "#888888", c => set(c));
            return;
        }
        switch (name)
        {
            case "Style":
                Ui.Dropdown(id, field, value ?? "box", Styles, c => set(c), help, LevelItems.Pretty);
                return;
            case "Shape":
                Ui.Dropdown(id, field, value ?? "box", Shapes, c => set(c), help, LevelItems.Pretty);
                return;
            case "Model":
            {
                var models = new[] { "" }.Concat(ModelLibrary.Available()).ToArray();
                Ui.Dropdown(id, field, value ?? "", models, c => set(c.Length == 0 ? null : c), help,
                            c => c.Length == 0 ? "(none)" : LevelItems.Pretty(c));
                return;
            }
            case "Surface":
                Ui.Dropdown(id, field, value ?? "(auto)", SurfaceChoices, c => set(c == "(auto)" ? null : c), help, LevelItems.Pretty);
                return;
            case "Ambience":
                Ui.Dropdown(id, field, value ?? "(none)", AmbienceChoices, c => set(c == "(none)" ? null : c), help, LevelItems.Pretty);
                return;
            case "EnemyType":
                Ui.Dropdown(id, field, value ?? "", EnemyTypes.All.Select(e => e.Name).ToArray(), c => set(c), help);
                return;
            case "NextLevel":
                Ui.Dropdown(id, field, value ?? "", EditorScene.LevelFiles(), c => set(c), help);
                return;
            case "GoToLevel":
            {
                var levels = new[] { "" }.Concat(EditorScene.LevelFiles()).ToArray();
                Ui.Dropdown(id, field, value ?? "", levels, c => set(c.Length == 0 ? null : c), help, c => c.Length == 0 ? "(nowhere)" : c);
                return;
            }
            case "Crumble":
                Ui.Dropdown(id, field, value ?? "", new[] { "", "after", "hold" }, c => set(c.Length == 0 ? null : c), help,
                            c => c switch { "after" => "After the player leaves it", "hold" => "Gives way while they're on it", _ => "No (it holds)" });
                return;
            case "Group" or "Collapse":
            {
                var groups = LevelItems.Groups(level());
                if (Ui.TextField(id, new Rectangle(field.X, field.Y, field.Width - 36, field.Height), value ?? "", out string g, help))
                    set(g.Trim().Length == 0 ? null : g.Trim());
                Ui.Dropdown(id + "-pick", new Rectangle(field.X + field.Width - 32, field.Y, 32, field.Height), "", groups, c => set(c), "Pick a group that's already in the level", _ => "");
                return;
            }
            case "Type" when obj is GuardData:
                Ui.Dropdown(id, field, value ?? "", EnemyTypes.All.Select(e => e.Name).ToArray(), c => set(c), help);
                return;
            case "BoardTag":
            {
                var tags = level().Boxes.Select(b => b.Tag).Where(tg => tg.Length > 0).Distinct().OrderBy(tg => tg).ToArray();
                if (tags.Length == 0) tags = new[] { value ?? "" };
                Ui.Dropdown(id, field, value ?? "", tags, c => set(c), help);
                return;
            }
        }
        if (p.Name is "Say" or "StartSubtitle")
        {
            // Conversations keep one line per row; here they show on one line with " / " between them.
            if (Ui.TextField(id, field, (value ?? "").Replace("\n", " / "), out string lines, help + " (\" / \" starts the next line)"))
                set(lines.Replace(" / ", "\n"));
            return;
        }
        if (Ui.TextField(id, field, value ?? "", out string typed, help)) set(typed);
    }

    void VectorFields(string id, Rectangle r, float[] arr, bool xz, string help, Action<object?> set)
    {
        int n = xz ? 2 : 3;
        string[] names = xz ? new[] { "x", "z" } : new[] { "x", "y", "z" };
        Color[] colors = xz ? new[] { Theme.AxisX, Theme.AxisZ } : new[] { Theme.AxisX, Theme.AxisY, Theme.AxisZ };
        float cw = (r.Width - (n - 1) * 4) / n;
        for (int i = 0; i < n; i++)
        {
            int k = i;
            var cell = new Rectangle(r.X + i * (cw + 4), r.Y, cw, r.Height);
            float current = k < arr.Length ? arr[k] : 0f;
            if (Ui.Number(id + "." + names[k], cell, current, EditorSession.Snap ? EditorSession.SnapStep : 0.1f, out float v,
                          (help.Length > 0 ? help + "  ·  " : "") + names[k].ToUpperInvariant(), colors[k]))
            {
                var copy = new float[Math.Max(arr.Length, n)];
                Array.Copy(arr, copy, arr.Length);
                copy[k] = v;
                set(copy);
            }
        }
    }

    // ---------------------------------------------------------------- sensible starting values

    object NewItem(Type type, IList list)
    {
        if (type == typeof(BoatLaneData))
        {
            float a = list.Count * 1.7f;
            return new BoatLaneData
            {
                From = new[] { MathF.Cos(a) * 170f, MathF.Sin(a) * 170f },
                To = new[] { MathF.Cos(a) * 30f, MathF.Sin(a) * 30f },
            };
        }
        return Activator.CreateInstance(type)!;
    }

    object NewSystem(Type type)
    {
        if (type == typeof(EnemyWaveData))
            return new EnemyWaveData { MaxBoats = 3, Lanes = { new BoatLaneData { From = new[] { 170f, 25f }, To = new[] { 28f, 4f } } } };
        if (type == typeof(RpgAmbushData))
            return new RpgAmbushData { From = new[] { 190f, -60f }, To = new[] { 30f, -6f } };
        if (type == typeof(RescuePlaneData))
            return new RescuePlaneData
            {
                Delay = 0f,
                ApproachPath = { new[] { -150f, 40f, -140f }, new[] { -60f, 20f, -110f }, new[] { -11.5f, 4f, -70f }, new[] { -11.5f, 0f, -45f }, new[] { -11.5f, 0f, 6f } },
            };
        return Activator.CreateInstance(type)!;
    }

    /// <summary>The height the panel needs (draws nothing). Used for scrolling.</summary>
    public static float RowHeight => RowH + Gap;
}
