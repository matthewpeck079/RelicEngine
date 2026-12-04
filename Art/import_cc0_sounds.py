# Ready-made CC0 recordings into the game's sound names (Content/Sounds/<name>_N.wav, which GameAudio plays).
# Sources: Art/sounds_src/cc0/<pack>/, downloaded 2026-12-04 from the pages in Content/Sounds/CREDITS.md. Each is only
# cut, faded, levelled to loudness and capped under -2 dBFS (true peak under -1 dBTP): no synthesis, no layering.
#   py -3 -I Art/import_cc0_sounds.py            write them all
#   py -3 -I Art/import_cc0_sounds.py --probe    every source: length, and where its hits start (to pick cuts)
# Shares the cutting and levelling helpers with Art/import_real_sounds.py (the BigSoundBank re-cut).
import glob, os, subprocess, sys, array
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import import_real_sounds as R

SRC = os.path.join(R.ROOT, "Art", "sounds_src", "cc0")

def load(rel):
    raw = subprocess.run([R.FFMPEG, "-v", "error", "-i", os.path.join(SRC, rel), "-ac", "1", "-ar", str(R.RATE), "-f", "f32le", "-"],
                         capture_output=True, check=True).stdout
    a = array.array("f"); a.frombytes(raw)
    return a

def one(rel, length, target_db, start=None, fade_out=0.05):
    """A whole short recording (or a cut of it from `start`), from its first hit, levelled. Returns [segment]."""
    a = load(rel)
    t = start if start is not None else (R.onsets(a, 0.1, 0.05)[0][0] if R.onsets(a, 0.1, 0.05) else 0.0)
    s = R.cut(a, R.on_the_hit(a, t), min(length, len(a) / R.RATE - max(0.0, t - 0.006)), fade_out=fade_out)
    return [s], target_db

def many(rels, length, target_db):
    return [one(r, length, target_db)[0][0] for r in rels], target_db

WHOLE = {"reload", "reload_ak", "death"}   # several events in one sound: levelled on all of it, not its first 150 ms

def level(segs, target_db, whole=False):
    """Same as the re-cut: each to target_db RMS over its hit (or all of it), then all turned down together under the
    peak cap."""
    want = 10 ** (target_db / 20)
    rms = (lambda s: R.hit_rms(s, len(s) / R.RATE)) if whole else R.hit_rms
    segs = [array.array("f", (x * want / (rms(s) or 1.0) for x in s)) for s in segs]
    top = max(max(abs(x) for x in s) for s in segs)
    if top > R.PEAK_CAP: segs = [array.array("f", (x * R.PEAK_CAP / top for x in s)) for s in segs]
    return segs

# name: (segments, loudness target in dBFS RMS over the hit). Gunfire (shot, shot_ak) is the loudest thing in the
# game at about -12 / -9; everything here sits under it, and GameAudio's per-play volume is on top.
SOUNDS = {
    "reload":         lambda: one("oga_reload/reload.wav", 1.6, -27),
    "reload_ak":      lambda: one("oga_gunreload/assaultriflereload1.wav", 2.6, -27),
    "impact_metal":   lambda: many(["oga_metal/bing1.wav", "oga_metal/clink1_0.wav", "oga_metal/clink2.wav", "oga_metal/clink3.wav"], 0.6, -22),
    "grenade_bounce": lambda: many(["oga_metal/thud2.wav", "oga_metal/thud3.wav"], 0.5, -22),
    "grenade_throw":  lambda: many(["oga_swishes/swish-1.wav", "oga_swishes/swish-4.wav", "oga_swishes/swish-7.wav"], 0.6, -26),
    "step_wood":      lambda: many(["oga_steps/wood01.ogg", "oga_steps/wood02.ogg", "oga_steps/wood03.ogg"], 0.3, -31),
    # The player's voice: three short takes from one man (qubodup's pack), so his hurts don't sound like different
    # people. Picked by length and shape, not by ear: listen before keeping them.
    "hurt":           lambda: many(["oga_vocal/slightscream-02.flac", "oga_vocal/slightscream-08.flac", "oga_vocal/slightscream-11.flac"], 0.6, -19.5),
    # Death: the first grunt of thebardofblasphemy's 50 s take (the next starts 3.5 s later).
    "death":          lambda: one("oga_grunts/death pain grunts.wav", 1.5, -19.5, start=0.54, fade_out=0.2),
}

def true_peak(seg):
    """ffmpeg's ebur128 true peak (4x oversampled) of a segment, dBTP."""
    import re
    raw = array.array("f", seg).tobytes()
    out = subprocess.run([R.FFMPEG, "-hide_banner", "-nostats", "-f", "f32le", "-ar", str(R.RATE), "-ac", "1", "-i", "-",
                          "-af", "ebur128=peak=true", "-f", "null", "-"], input=raw, capture_output=True).stderr.decode(errors="replace")
    found = re.findall(r"Peak:\s+(-?[\d.]+|-inf) dBFS", out)
    return float(found[-1]) if found and found[-1] != "-inf" else -99.0

def probe():
    for path in sorted(glob.glob(os.path.join(SRC, "*", "*"))):
        rel = os.path.relpath(path, SRC).replace("\\", "/")
        a = load(rel)
        hits = R.onsets(a, 0.2, 0.15)
        print(f"{rel:40} {len(a) / R.RATE:6.2f}s  peak {R.db(max(abs(x) for x in a)):6.1f}  hits " +
              " ".join(f"{t:.2f}:{R.db(p):.0f}" for t, p in hits[:12]) + (" ..." if len(hits) > 12 else ""))

def main():
    if "--probe" in sys.argv: probe(); return
    for name, make in SOUNDS.items():
        segs, target = make()
        segs = level(segs, target, name in WHOLE)
        # Clipped recordings (the reloads) hide peaks between samples: measured true peak must be under -1 dBTP too,
        # so the whole set is turned down by whatever its worst file is over -1.2.
        over = max(true_peak(s) for s in segs) + 1.2
        if over > 0: segs = [array.array("f", (x * 10 ** (-over / 20) for x in s)) for s in segs]
        for old in glob.glob(os.path.join(R.OUT, name + "_*.wav")):
            if os.path.basename(old)[len(name) + 1:-4].isdigit(): os.remove(old)
        for i, s in enumerate(segs): R.write(os.path.join(R.OUT, f"{name}_{i}.wav"), s)
        print(name + ":", len(segs), "x", ", ".join("%.2fs" % (len(s) / R.RATE) for s in segs))

if __name__ == "__main__":
    main()
