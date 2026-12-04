# Real recorded sounds in place of the ones made in code: cuts single steps, shots and hits out of the CC0
# recordings in Art/sounds_src/bigsoundbank (BigSoundBank, Joseph Sardin, CC0) and writes Content/Sounds/<name>_N.wav,
# which GameAudio plays instead of its own (Game/GameAudio.cs, OverrideFiles).
#   py -3 -I Art/import_real_sounds.py            write them all
#   py -3 -I Art/import_real_sounds.py --probe    list where each recording's hits start (to pick cuts)
#   py -3 -I Art/import_real_sounds.py --recut    only the re-cut group (RECUT and the beds): cut on the hit, levelled
#                                                 to loudness, peaks under -2 dBFS
# The enemies' gunfire has no file: GameAudio plays the player's rifle file, quieter, duller and later with distance.
# Needs ffmpeg (FFMPEG, or the Waves copy) to decode the .ogg files. Pure Python: no numpy.
import array, glob, math, os, subprocess, sys, wave

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
SRC = os.path.join(ROOT, "Art", "sounds_src", "bigsoundbank")
OUT = os.path.join(ROOT, "Content", "Sounds")
FFMPEG = os.environ.get("FFMPEG", r"C:\ProgramData\Waves Audio\Modules\ffmpeg.exe")
RATE = 44100
HOP = 256

def load(sid, channels=1):
    raw = subprocess.run([FFMPEG, "-v", "error", "-i", os.path.join(SRC, sid + ".ogg"), "-ac", str(channels), "-ar", str(RATE),
                          "-f", "f32le", "-"], capture_output=True, check=True).stdout
    a = array.array("f"); a.frombytes(raw)
    return a

def envelope(a):
    return [max(abs(x) for x in a[i:i + HOP]) for i in range(0, len(a) - HOP, HOP)]

def onsets(a, rel=0.2, gap=0.18):
    """Where hits start: the envelope rising through rel x its loudest, at least gap seconds apart. (time, peak)."""
    env = envelope(a)
    top = max(env) or 1.0
    found, last = [], -1e9
    for i in range(1, len(env)):
        t = i * HOP / RATE
        if env[i] >= top * rel > env[i - 1] and t - last >= gap:
            peak = max(env[i:i + int(0.08 * RATE / HOP) + 1])
            found.append((t, peak)); last = t
    return found

def cut(a, start, length, fade_in=0.004, fade_out=0.05):
    i0 = max(0, int((start - 0.006) * RATE)); n = min(int(length * RATE), len(a) - i0)
    seg = array.array("f", a[i0:i0 + n])
    fi, fo = max(1, int(fade_in * RATE)), max(1, int(fade_out * RATE))
    for k in range(min(fi, n)): seg[k] *= k / fi
    for k in range(min(fo, n)): seg[n - 1 - k] *= k / fo
    return seg

def normalize(seg, peak):
    top = max(abs(x) for x in seg) or 1.0
    return array.array("f", (x * peak / top for x in seg))

def write(path, seg, channels=1):
    pcm = array.array("h", (max(-32767, min(32767, int(x * 32767))) for x in seg))
    with wave.open(path, "wb") as w:
        w.setnchannels(channels); w.setsampwidth(2); w.setframerate(RATE); w.writeframes(pcm.tobytes())

def best(hits, n):
    """The n loudest hits, back in time order."""
    return sorted(sorted(hits, key=lambda h: -h[1])[:n])

def typical(hits, n):
    """n ordinary hits: skips the loudest few (stomps, scuffs), so the variants sound alike."""
    ranked = sorted(hits, key=lambda h: -h[1])
    return sorted(ranked[max(0, len(ranked) // 6):][:n])

# ---------------------------------------------------------------- what each game sound is cut from

def hits_from(ids, n, length, peak, rel=0.2, gap=0.18, which=None):
    out = []
    per = max(1, math.ceil(n / len(ids)))
    for sid in ids:
        a = load(sid)
        hs = onsets(a, rel, gap)
        hs = which(hs) if which else best(hs, per)
        out += [normalize(cut(a, t, length), peak) for t, _ in hs[:per]]
    return out[:n]

# ---------------------------------------------------------------- re-cut: on the hit, levelled to loudness

PEAK_CAP = 0.79     # -2 dBFS sample peak: leaves room for inter-sample peaks, so true peak stays under -1 dBTP

def db(x): return 20 * math.log10(max(x, 1e-9))

def on_the_hit(a, t, window=0.12):
    """Where the loudest moment near an onset really starts: the first sample within 40 ms before that moment's peak
    that reaches 40% of it. (A whole-recording onset can fire on a scuff just before the step's real hit.)"""
    i0, i1 = int(t * RATE), min(len(a), int((t + window) * RATE))
    top = max(range(i0, i1), key=lambda i: abs(a[i]))
    lo = max(0, top - int(0.04 * RATE))
    first = next(i for i in range(lo, top + 1) if abs(a[i]) >= abs(a[top]) * 0.4)
    return first / RATE

def hit_rms(seg, seconds=0.15):
    """The hit's loudness: RMS over its first 150 ms (what the ear takes as how loud a one-shot is)."""
    n = min(len(seg), int(seconds * RATE))
    return math.sqrt(sum(x * x for x in seg[:n]) / max(1, n))

def leveled(ids, n, length, target_db, rel=0.2, gap=0.18, which=None, one_hit=True):
    """n hits cut on their hit, each scaled to the same loudness (target_db RMS over the hit), then all together
    turned down just enough that none peaks over PEAK_CAP, so the variants stay matched."""
    per = max(1, math.ceil(n / len(ids)))
    segs = []
    for sid in ids:
        a = load(sid)
        hs = onsets(a, rel, gap)
        hs = which(hs) if which else best(hs, len(hs))
        # one_hit (steps, landings): only clean cuts, nothing after the first 0.1 s as much as half as loud as the hit (no second footfall).
        clean = []
        for t, _ in hs:
            s = cut(a, on_the_hit(a, t), length)
            k = int(0.1 * RATE)
            if not one_hit or max((abs(x) for x in s[k:]), default=0) < 0.5 * max(abs(x) for x in s[:k]): clean.append(s)
        # the sharpest footfalls first (highest crest over the hit), not quiet shuffles levelled up into noise
        crest = lambda s: max(abs(x) for x in s[:int(0.1 * RATE)]) / (hit_rms(s, 0.1) or 1e-9)
        segs += sorted(clean, key=crest, reverse=True)[:per] if one_hit else clean[:per]
    segs = segs[:n]
    assert len(segs) == n, f"only {len(segs)} clean hits in {ids}, wanted {n}"
    want = 10 ** (target_db / 20)
    segs = [array.array("f", (x * want / (hit_rms(s) or 1.0) for x in s)) for s in segs]
    top = max(max(abs(x) for x in s) for s in segs)
    if top > PEAK_CAP: segs = [array.array("f", (x * PEAK_CAP / top for x in s)) for s in segs]
    return segs

# The approved re-cut group (2026-12-04): step, stepstone, land, hurt, pickup and the beds, levelled to loudness.
# Loudness targets (RMS over the hit, dBFS); GameAudio's per-play volume sits on top. hurt was the loudest sound in
# the game (hit -11.6 dB), now 8 dB down at -19.5.
RECUT = {
    "step":      lambda: leveled(["0854"], 6, 0.28, -24, gap=0.3, which=lambda hs: typical(hs, len(hs))),
    "stepstone": lambda: leveled(["0606"], 4, 0.25, -24, gap=0.3, which=lambda hs: typical(hs, len(hs))),
    "land":      lambda: leveled(["1837", "1838"], 2, 0.40, -20, which=lambda hs: sorted(hs, key=lambda h: -h[1])[:3]),
    "hurt":      lambda: leveled(["2361"], 1, 0.9, -19.5, which=lambda hs: hs[:1], one_hit=False),
    "pickup":    lambda: leveled(["0339"], 1, 1.2, -22, which=lambda hs: hs[:1], one_hit=False),
}

SOUNDS = {
    # name: (variants) made by a function; peaks are under full scale, GameAudio sets each play's volume.
    "step":      lambda: hits_from(["0854"], 6, 0.28, 0.8, gap=0.3, which=lambda hs: typical(hs, 6)),
    "stepstone": lambda: hits_from(["0606"], 4, 0.25, 0.8, gap=0.3, which=lambda hs: typical(hs, 4)),
    # The jump recordings have no push-off you can hear (only the landing), so a jump is a short swish of the jacket.
    "jump":      lambda: hits_from(["1104"], 2, 0.20, 0.5, rel=0.3, gap=0.5, which=lambda hs: typical(hs, 2)),
    "land":      lambda: hits_from(["1837", "1838"], 2, 0.40, 0.9, which=lambda hs: best(hs, 1)),     # the loudest: feet down
    "grab":      lambda: hits_from(["2459", "2460", "2461"], 3, 0.20, 0.7),
    "climb":     lambda: hits_from(["1104"], 2, 0.45, 0.6, rel=0.3, gap=1.0),
    "shot":      lambda: hits_from(["0438", "0437"], 2, 1.6, 0.95, which=lambda hs: hs[:1]),
    "hit":       lambda: hits_from(["2462", "2463", "2464"], 3, 0.25, 0.85),
    "hurt":      lambda: hits_from(["2361"], 1, 0.9, 0.85, which=lambda hs: hs[:1]),
    "pickup":    lambda: hits_from(["0339"], 1, 1.2, 0.8, which=lambda hs: hs[:1]),
}

# ---------------------------------------------------------------- the beds (looping backgrounds)

def seamless(a, seconds, fade, channels=1):
    """seconds of a that loop without a seam: the end is crossfaded into the start."""
    n, f = int(seconds * RATE) * channels, int(fade * RATE) * channels
    body = array.array("f", a[f:f + n])
    for k in range(f):   # the last f samples blend from the loop's end into what came just before its start
        w = k / f
        body[n - f + k] = body[n - f + k] * (1 - w) + a[k] * w
    return body

def rms_to(a, target):
    """Scaled to an RMS, but never past PEAK_CAP (turned down as a whole instead: no clipping)."""
    r = math.sqrt(sum(x * x for x in a) / max(1, len(a))) or 1.0
    g = min(target / r, PEAK_CAP / (max(abs(x) for x in a) or 1.0))
    return array.array("f", (x * g for x in a))

def jungle_bed():
    birds, cicadas = load("0100"), load("3002")
    n = min(len(birds), len(cicadas), int(46 * RATE))
    mix = array.array("f", (birds[i] * 1.0 + cicadas[i] * 0.35 for i in range(n)))
    return rms_to(seamless(mix, 42, 3), 10 ** (-26 / 20))

def sea_bed():
    sea = load("2565", channels=2)
    return rms_to(seamless(sea, 60, 4, channels=2), 10 ** (-26 / 20))

def main():
    if "--probe" in sys.argv:
        for path in sorted(glob.glob(os.path.join(SRC, "*.ogg"))):
            sid = os.path.basename(path)[:-4]
            a = load(sid)
            if len(a) > 40 * RATE: print(sid, f"{len(a) / RATE:.1f}s (bed)"); continue
            print(sid, f"{len(a) / RATE:.1f}s", " ".join(f"{t:.2f}:{p:.2f}" for t, p in onsets(a)))
        return
    beds = [("bed_jungle", lambda: [jungle_bed()]), ("bed_sea", lambda: [sea_bed()])]
    todo = list(RECUT.items()) + beds if "--recut" in sys.argv else list({**SOUNDS, **RECUT}.items()) + beds
    for name, make in todo:
        segs = make()
        ch = 2 if name == "bed_sea" else 1
        for old in glob.glob(os.path.join(OUT, name + "_*.wav")):   # name_0.wav..., not step_sand_0.wav for "step"
            if os.path.basename(old)[len(name) + 1:-4].isdigit(): os.remove(old)
        for i, s in enumerate(segs):
            write(os.path.join(OUT, f"{name}_{i}.wav"), s, ch)
        print(name + ":", len(segs), "x", ", ".join("%.2fs" % (len(s) / RATE / ch) for s in segs))

if __name__ == "__main__":
    main()
