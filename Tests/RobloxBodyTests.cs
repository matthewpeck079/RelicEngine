using System.Text.Json;
using Xunit;

namespace RelicEngine.Tests;

/// <summary>
/// The Roblox game's characters on the full skeleton (Art/build_roblox_body.py): the Explorer and Wade carry every clip
/// FullBody plays and a bone per gun per hand where the grip fits hold it; Wade is white (a fair skin, not the blend's tan).
/// Reads the GLBs' own JSON (no window needed).
/// </summary>
public class RobloxBodyTests
{
    static JsonElement Gltf(string name)
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
        {
            string p = Path.Combine(dir.FullName, "Content", "Models", name);
            if (!File.Exists(p)) continue;
            byte[] glb = File.ReadAllBytes(p);
            int len = BitConverter.ToInt32(glb, 12);
            return JsonDocument.Parse(glb.AsMemory(20, len)).RootElement.Clone();
        }
        throw new FileNotFoundException(name);
    }

    [Theory]
    [InlineData("explorer_full.glb")]
    [InlineData("wade_full.glb")]
    public void Body_has_every_clip_and_the_gun_bones(string file)
    {
        var g = Gltf(file);
        var clips = g.GetProperty("animations").EnumerateArray().Select(a => a.GetProperty("name").GetString()).ToHashSet();
        foreach (string c in new[] { "idle", "walk", "jog", "sprint", "jump_start", "jump", "land", "run_jump", "pistol_aim", "rifle_aim",
                                         "strafe_left", "strafe_right", "walk_back",
                                         "ledge_hang", "ledge_climb_up", "ladder_climb", "pipe_climb", "wall_climb",
                                         "clamber_up", "rope_hang", "rope_swing",
                                         "ledge_shimmy_right", "ledge_shimmy_left" })   // the shimmy: authored on ledge_hang, not mocap
            Assert.Contains(c, clips);
        var nodes = g.GetProperty("nodes").EnumerateArray().Select(n => n.TryGetProperty("name", out var s) ? s.GetString() : "").ToHashSet();
        foreach (string b in new[] { "gun_rifle.R", "gun_rifle.L", "gun_pistol.R", "DEF-f_index.03.R", "DEF-toe.L" })
            Assert.Contains(b, nodes);
    }

    /// <summary>Where each climbing clip grips (build_roblox_body.climb_marks) sits beside the body for the game: the lip
    /// the hang's fingers lie on, the climb-up's move onto the ledge, and the on-the-spot climbs' speeds.</summary>
    [Theory]
    [InlineData("explorer_full_climb.json")]
    [InlineData("wade_full_climb.json")]
    public void Climb_places_sit_beside_the_body(string file)
    {
        string? p = null;
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null && p == null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "Content", "Models", file))) p = Path.Combine(dir.FullName, "Content", "Models", file);
        var j = JsonDocument.Parse(File.ReadAllText(p ?? throw new FileNotFoundException(file))).RootElement;
        Assert.InRange(j.GetProperty("ledge_hang").GetProperty("lip")[2].GetDouble(), 1.9, 2.4);   // hands above the head
        Assert.InRange(j.GetProperty("ledge_climb_up").GetProperty("end_move")[2].GetDouble(), 1.8, 2.4);   // up onto the ledge
        foreach (string c in new[] { "ladder_climb", "pipe_climb", "wall_climb" })
            Assert.InRange(j.GetProperty(c).GetProperty("speed").GetDouble(), 0.2, 1.0);
        Assert.InRange(j.GetProperty("clamber_up").GetProperty("rise").GetDouble(), 0.8, 1.2);   // onto a 1 m block
        foreach (string c in new[] { "rope_hang", "rope_swing" })
            Assert.InRange(j.GetProperty(c).GetProperty("hands_above_ankles").GetDouble(), 1.5, 2.3);
        foreach (string c in new[] { "ledge_shimmy_right", "ledge_shimmy_left" })
        {
            var s = j.GetProperty(c);
            Assert.Equal("on the mocap ledge_hang, not captured", s.GetProperty("authored").GetString());
            Assert.InRange(s.GetProperty("travel_per_cycle").GetDouble(), 0.25, 0.4);
            Assert.True(s.GetProperty("planted_drift_cm").GetDouble() < 1.0);   // a planted hand holds the edge
        }
    }

    /// <summary>Each gun part is the colour the Roblox game gave it (swap_*.lua, Color3.fromRGB), not the blend's own.</summary>
    [Theory]
    [InlineData("Guns/ak_body.glb", "ak2/swap_akm.lua")]
    [InlineData("Guns/ak_mag.glb", "ak2/swap_akm.lua")]
    [InlineData("Guns/pistol_frame.glb", "cz/swap_cz.lua")]
    [InlineData("Guns/pistol_slide.glb", "cz/swap_cz.lua")]
    public void Gun_parts_have_the_Roblox_colours(string glb, string swap)
    {
        string lua = "";
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null && lua == ""; dir = dir.Parent)
        {
            string p = Path.Combine(dir.FullName, "Port", "roblox", "art_src", swap);
            if (File.Exists(p)) lua = File.ReadAllText(p);
        }
        Assert.NotEqual("", lua);
        var want = System.Text.RegularExpressions.Regex.Matches(lua, @"(\w+)\s*=\s*\{\s*Vector3[^{}]*?Color3\.fromRGB\((\d+),\s*(\d+),\s*(\d+)\)")
            .ToDictionary(m => "M_" + m.Groups[1].Value, m => new[] { int.Parse(m.Groups[2].Value), int.Parse(m.Groups[3].Value), int.Parse(m.Groups[4].Value) });
        foreach (var mat in Gltf(glb).GetProperty("materials").EnumerateArray())
        {
            string name = mat.GetProperty("name").GetString()!;
            if (!want.TryGetValue(name, out var rgb)) continue;
            var c = mat.GetProperty("pbrMetallicRoughness").GetProperty("baseColorFactor").EnumerateArray().Select(v => v.GetSingle() * 255f).ToArray();
            for (int k = 0; k < 3; k++) Assert.True(MathF.Abs(c[k] - rgb[k]) < 1.5f, $"{glb} {name}: {c[0]:0} {c[1]:0} {c[2]:0}, the game had {rgb[0]} {rgb[1]} {rgb[2]}");
        }
    }

    /// <summary>The fingers fitted round the AK (build_roblox_body.py fit_support writes each finger bone's gap to the gun,
    /// mm): the support hand's fingers curl over the handguard with their middle and end bones resting on it and the
    /// thumb's tip on its left side, and no bone of either hand sinks into the gun.</summary>
    [Theory]
    [InlineData("explorer_full_grip.json")]
    [InlineData("wade_full_grip.json")]
    public void Fingers_rest_on_the_AK(string file)
    {
        string? path = null;
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null && path == null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "Content", "Models", file))) path = Path.Combine(dir.FullName, "Content", "Models", file);
        Assert.NotNull(path);
        var g = JsonDocument.Parse(File.ReadAllText(path!)).RootElement;
        foreach (string f in new[] { "index", "middle", "ring", "pinky" })
            foreach (int i in new[] { 2, 3 })
            {
                float gap = g.GetProperty("L").GetProperty($"DEF-f_{f}.0{i}.L").GetSingle();
                Assert.True(gap > -1f && gap < 1.5f, $"left {f}.0{i}: {gap} mm off the handguard");
            }
        float thumb = g.GetProperty("L").GetProperty("DEF-thumb.03.L").GetSingle();
        Assert.True(thumb > -1f && thumb < 1.5f, $"left thumb tip: {thumb} mm");
        foreach (string side in new[] { "L", "R" })
            foreach (var b in g.GetProperty(side).EnumerateObject())
                Assert.True(b.Value.GetSingle() > -2f, $"{b.Name} is {b.Value.GetSingle()} mm inside the gun");
    }

    [Fact]
    public void Wade_is_white()
    {
        var skin = Gltf("wade_full.glb").GetProperty("materials").EnumerateArray()
            .First(m => m.GetProperty("name").GetString() == "Explorer_Skin_Mat")
            .GetProperty("pbrMetallicRoughness").GetProperty("baseColorFactor").EnumerateArray().Select(v => v.GetSingle()).ToArray();
        // display colour (sRGB): a fair skin is light and only a little warmer in red than in blue
        Assert.True(skin[0] > 0.85f && skin[1] > 0.68f && skin[2] > 0.6f, $"skin {skin[0]:0.00} {skin[1]:0.00} {skin[2]:0.00}");
    }
}
