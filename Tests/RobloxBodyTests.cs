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
        foreach (string c in new[] { "idle", "walk", "jog", "sprint", "jump_start", "jump", "land", "pistol_aim", "rifle_aim" })
            Assert.Contains(c, clips);
        var nodes = g.GetProperty("nodes").EnumerateArray().Select(n => n.TryGetProperty("name", out var s) ? s.GetString() : "").ToHashSet();
        foreach (string b in new[] { "gun_rifle.R", "gun_rifle.L", "gun_pistol.R", "DEF-f_index.03.R", "DEF-toe.L" })
            Assert.Contains(b, nodes);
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
