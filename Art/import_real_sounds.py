# Real recorded sounds in place of the ones made in code: cuts single steps, shots and hits out of the CC0
# recordings in Art/sounds_src/bigsoundbank (BigSoundBank, Joseph Sardin, CC0) and writes Content/Sounds/<name>_N.wav,
# which GameAudio plays instead of its own (Game/GameAudio.cs, OverrideFiles).
#   py -3 -I Art/import_real_sounds.py            write them all
#   py -3 -I Art/import_real_sounds.py --probe    list where each recording's hits start (to pick cuts)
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
    "enemyshot": lambda: hits_from(["2853", "2854"], 2, 1.8, 0.95, which=lambda hs: hs[:1]),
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
    r = math.sqrt(sum(x * x for x in a) / max(1, len(a))) or 1.0
    g = target / r
    return array.array("f", (max(-0.98, min(0.98, x * g)) for x in a))

def jungle_bed():
    birds, cicadas = load("0100"), load("3002")
    n = min(len(birds), len(cicadas), int(46 * RATE))
    mix = array.array("f", (birds[i] * 1.0 + cicadas[i] * 0.35 for i in range(n)))
    return rms_to(seamless(mix, 42, 3), 0.08)

def sea_bed():
    sea = load("2565", channels=2)
    return rms_to(seamless(sea, 60, 4, channels=2), 0.09)

def main():
    if "--probe" in sys.argv:
        for path in sorted(glob.glob(os.path.join(SRC, "*.ogg"))):
            sid = os.path.basename(path)[:-4]
            a = load(sid)
            if len(a) > 40 * RATE: print(sid, f"{len(a) / RATE:.1f}s (bed)"); continue
            print(sid, f"{len(a) / RATE:.1f}s", " ".join(f"{t:.2f}:{p:.2f}" for t, p in onsets(a)))
        return
    for name, make in list(SOUNDS.items()) + [("bed_jungle", lambda: [jungle_bed()]), ("bed_sea", lambda: [sea_bed()])]:
        segs = make()
        ch = 2 if name == "bed_sea" else 1
        for old in glob.glob(os.path.join(OUT, name + "_*.wav")): os.remove(old)
        for i, s in enumerate(segs):
            write(os.path.join(OUT, f"{name}_{i}.wav"), s, ch)
        print(name + ":", len(segs), "x", ", ".join("%.2fs" % (len(s) / RATE / ch) for s in segs))

if __name__ == "__main__":
    main()
