# Tones down the red rust speckled over the white paint of the scanned boat models, which reads as blood in game.
# Only reddish pixels sitting in white paint are greyed toward dirt; big painted areas (red hull bands, orange
# lifebuoys, stripes) are left alone. Untouched copies are kept in Art/old_models/boat_scan/ and always used as the
# source, so running it again with another -Strength starts from the original, not from the last run.
#   pwsh Art\tone_rust.ps1 [-Strength 0.85] [-Models boat_hull,boat_wheelhouse,boat_mast]
param([double]$Strength = 0.85, [string[]]$Models = @("boat_hull", "boat_wheelhouse", "boat_mast"))
$ErrorActionPreference = "Stop"
$Models = $Models -split ','   # (pwsh -File passes "a,b" as one string)
$root = Split-Path $PSScriptRoot -Parent
$keep = Join-Path $root "Art\old_models\boat_scan"
New-Item -ItemType Directory -Force $keep | Out-Null

Add-Type -ReferencedAssemblies System.Drawing.Common, System.Drawing.Primitives, System.Private.Windows.GdiPlus, System.Private.Windows.Core, System.Text.Json, System.Memory, System.Runtime, System.Collections, System.Runtime.InteropServices -TypeDefinition @'
using System; using System.IO; using System.Text; using System.Collections.Generic; using System.Text.Json.Nodes;
using System.Drawing; using System.Drawing.Imaging; using System.Runtime.InteropServices;
public static class RustTone
{
    // Rewrites every image in a .glb through Tone and repacks the binary chunk (other buffer views copied as they are).
    public static int Glb(string src, string dst, double strength)
    {
        var d = File.ReadAllBytes(src);
        if (BitConverter.ToUInt32(d, 0) != 0x46546C67) throw new Exception(src + " isn't a .glb");
        int jl = BitConverter.ToInt32(d, 12);
        var j = JsonNode.Parse(Encoding.UTF8.GetString(d, 20, jl));
        if (j["images"] == null) { if (src != dst) File.Copy(src, dst, true); return 0; }
        int b0 = 20 + jl + 8;
        if (j["buffers"].AsArray().Count != 1) throw new Exception(src + ": expected one buffer");
        var views = j["bufferViews"].AsArray();
        var repl = new Dictionary<int, byte[]>();
        foreach (var im in j["images"].AsArray())
        {
            int v = (int)im["bufferView"];
            repl[v] = Tone(Slice(d, b0, views[v]), strength);
        }
        var bin = new MemoryStream();
        for (int i = 0; i < views.Count; i++)
        {
            while (bin.Length % 4 != 0) bin.WriteByte(0);
            byte[] bytes = repl.TryGetValue(i, out var r) ? r : Slice(d, b0, views[i]);
            views[i]["byteOffset"] = (int)bin.Length;
            views[i]["byteLength"] = bytes.Length;
            bin.Write(bytes, 0, bytes.Length);
        }
        while (bin.Length % 4 != 0) bin.WriteByte(0);
        j["buffers"][0]["byteLength"] = (int)bin.Length;
        var json = Encoding.UTF8.GetBytes(j.ToJsonString());
        int jpad = (4 - json.Length % 4) % 4;
        using var o = new BinaryWriter(File.Create(dst));
        o.Write(0x46546C67u); o.Write(2u); o.Write((uint)(12 + 8 + json.Length + jpad + 8 + bin.Length));
        o.Write((uint)(json.Length + jpad)); o.Write(0x4E4F534Au); o.Write(json); for (int i = 0; i < jpad; i++) o.Write((byte)' ');
        o.Write((uint)bin.Length); o.Write(0x004E4942u); o.Write(bin.ToArray());
        return repl.Count;
    }

    static byte[] Slice(byte[] d, int b0, JsonNode bv)
    {
        int off = b0 + (bv["byteOffset"] == null ? 0 : (int)bv["byteOffset"]), len = (int)bv["byteLength"];
        var b = new byte[len]; Array.Copy(d, off, b, 0, len); return b;
    }

    // Reddish, not fully saturated pixels whose surroundings are mostly white paint -> warm grey dirt.
    public static byte[] Tone(byte[] png, double strength)
    {
        using var src = new Bitmap(new MemoryStream(png));
        using var bmp = src.Clone(new Rectangle(0, 0, src.Width, src.Height), PixelFormat.Format32bppArgb);
        int w = bmp.Width, h = bmp.Height;
        var lk = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
        var px = new byte[w * h * 4];
        Marshal.Copy(lk.Scan0, px, 0, px.Length);
        // a sheet that's mostly bright orange/red paint (the lifebuoys) has no rust to fix: leave it untouched
        int loud = 0;
        for (int i = 0; i < px.Length; i += 4)
        {
            int mx = Math.Max(px[i + 2], Math.Max(px[i + 1], px[i])), mn = Math.Min(px[i + 2], Math.Min(px[i + 1], px[i]));
            if (mx == px[i + 2] && mx > 120 && mx - mn > 0.6 * mx && px[i + 1] - px[i] > 0.15 * (mx - mn)) loud++;   // orange, not pure red
        }
        if (loud > w * h * 0.3) return png;
        // integral image of "white paint" so each pixel can ask how white its neighbourhood is
        var sum = new int[(w + 1) * (h + 1)];
        for (int y = 0; y < h; y++)
            for (int x = 0, row = 0; x < w; x++)
            {
                int i = (y * w + x) * 4;
                int mx = Math.Max(px[i + 2], Math.Max(px[i + 1], px[i])), mn = Math.Min(px[i + 2], Math.Min(px[i + 1], px[i]));
                row += mx > 150 && (mx - mn) < 0.2 * mx ? 1 : 0;
                sum[(y + 1) * (w + 1) + x + 1] = sum[y * (w + 1) + x + 1] + row;
            }
        int rad = Math.Max(3, w / 64);
        double Box(int[] s, int x, int y, int r)
        {
            int x0 = Math.Max(0, x - r), x1 = Math.Min(w, x + r + 1), y0 = Math.Max(0, y - r), y1 = Math.Min(h, y + r + 1);
            return (s[y1 * (w + 1) + x1] - s[y0 * (w + 1) + x1] - s[y1 * (w + 1) + x0] + s[y0 * (w + 1) + x0]) / (double)((x1 - x0) * (y1 - y0));
        }
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int i = (y * w + x) * 4;
                double b = px[i] / 255.0, g = px[i + 1] / 255.0, r = px[i + 2] / 255.0;
                double mx = Math.Max(r, Math.Max(g, b)), mn = Math.Min(r, Math.Min(g, b)), c = mx - mn;
                if (mx != r || c < 0.04) continue;                       // red channel must lead
                double hue = 60 * ((g - b) / c); if (hue < 0) hue += 360;
                double sat = c / mx;
                if (hue > 20 && hue < 340) continue;
                double rusty = Math.Clamp((20 - (hue > 180 ? hue - 360 : hue)) / 3, 0, 1);   // rust is hue 7-18; wood planks are ~21, keep them
                // painted stripes and bands are almost fully saturated pure red (sat ~0.98); rust tops out around 0.85
                double paint = Math.Clamp((sat - 0.86) / 0.06, 0, 1) * Math.Clamp((14 - (hue > 180 ? hue - 360 : hue)) / 4, 0, 1);
                paint = Math.Max(paint, Math.Clamp((mx - 0.75) / 0.1, 0, 1) * Math.Clamp((sat - 0.3) / 0.1, 0, 1));   // bright coloured paint (salmon patches); rust is darker
                if (paint >= 1) continue;
                double k = Math.Clamp((Box(sum, x, y, rad) - 0.08) / 0.22, 0, 1) * (1 - paint) * rusty * strength;
                if (k <= 0) continue;
                double lum = 0.3 * r + 0.59 * g + 0.11 * b;
                lum += (0.8 - lum) * 0.3;                                 // softer than the rust, still visible as dirt
                double nr = lum * 1.04, ng = lum * 1.0, nb = lum * 0.93;
                px[i + 2] = (byte)Math.Clamp(Math.Round((r + (nr - r) * k) * 255), 0, 255);
                px[i + 1] = (byte)Math.Clamp(Math.Round((g + (ng - g) * k) * 255), 0, 255);
                px[i] = (byte)Math.Clamp(Math.Round((b + (nb - b) * k) * 255), 0, 255);
            }
        Marshal.Copy(px, 0, lk.Scan0, px.Length);
        bmp.UnlockBits(lk);
        var ms = new MemoryStream();
        bmp.Save(ms, ImageFormat.Png);
        return ms.ToArray();
    }
}
'@

foreach ($m in $Models) {
    $live = Join-Path $root "Content\Models\$m.glb"
    $orig = Join-Path $keep "$m.glb"
    if (-not (Test-Path $orig)) { Copy-Item $live $orig }
    $n = [RustTone]::Glb($orig, $live, $Strength)
    "$m : $n textures toned (strength $Strength)"
}
