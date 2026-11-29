"""What the learning bots found: a top-down heatmap of where they got to (with findings marked) and findings.md.
   python report.py <run_dir>"""
import json
import math
import os
import sys
from collections import defaultdict

import matplotlib
matplotlib.use("Agg")
import matplotlib.pyplot as plt  # noqa: E402

MARKS = {"unreachable": ("X", "#ff2d2d", "stood where the map says can't be reached"),
         "stuck": ("o", "#ff9f1a", "got stuck"), "exit": ("*", "#2bd94a", "reached an exit")}


def findings(run_dir):
    path = os.path.join(run_dir, "findings.jsonl")
    if not os.path.exists(path):
        return [], {}
    found, recs = [], {}
    for line in open(path, encoding="utf-8"):
        d = json.loads(line)
        if "recording" in d:
            recs[(d["env"], d["episode"])] = d["recording"]
        else:
            found.append(d)
    for f in found:
        f["recording"] = recs.get((f["env"], f["episode"]))
    return found, recs


def make(run_dir, title=""):
    cov_path = os.path.join(run_dir, "coverage.json")
    cov = json.load(open(cov_path)) if os.path.exists(cov_path) else {"cells": [], "deaths": []}
    top = defaultdict(int)
    for x, y, z, n in cov["cells"]:
        top[(x, z)] += n
    found, _ = findings(run_dir)
    fig, ax = plt.subplots(figsize=(9, 9), dpi=110)
    ax.set_facecolor("#15181d")
    if top:
        xs, zs = [k[0] + 0.5 for k in top], [k[1] + 0.5 for k in top]
        cs = [math.log10(1 + v) for v in top.values()]
        sc = ax.scatter(xs, zs, c=cs, cmap="viridis", marker="s", s=9, linewidths=0)
        fig.colorbar(sc, ax=ax, shrink=0.7, label="visits (log10)")
    if cov.get("deaths"):
        ax.scatter([d[0] for d in cov["deaths"]], [d[2] for d in cov["deaths"]], c="#ffffff", s=6, marker=".", alpha=0.5, label="deaths")
    for kind, (m, col, label) in MARKS.items():
        pts = [f["pos"] for f in found if f["kind"] == kind]
        if pts:
            ax.scatter([p[0] for p in pts], [p[2] for p in pts], marker=m, c=col, s=70, edgecolors="black", linewidths=0.6, label=f"{label} ({len(pts)})")
    ax.set_aspect("equal")
    ax.set_xlabel("x (m)")
    ax.set_ylabel("z (m)")
    ax.grid(color="#333", linewidth=0.4)
    ax.set_title(f"{title} - {len(cov['cells'])} cells reached, {len(found)} findings")
    if ax.get_legend_handles_labels()[0]:
        ax.legend(loc="upper right", fontsize=8, facecolor="#222", labelcolor="white")
    out = os.path.join(run_dir, "heatmap.png")
    fig.savefig(out, bbox_inches="tight")
    plt.close(fig)

    lines = [f"# What the learning bots found{(': ' + title) if title else ''}", "",
             f"{len(cov['cells'])} cells of 1 m reached, {len(cov.get('deaths', []))} deaths.", ""]
    for kind in ("unreachable", "stuck", "exit"):
        fs = [f for f in found if f["kind"] == kind]
        if not fs:
            continue
        lines.append(f"## {MARKS[kind][2]} ({len(fs)})")
        for f in fs[:60]:
            p = f["pos"]
            rec = f" - recording: {f['recording']}" if f.get("recording") else ""
            began = f", episode started at {f['start']} (its recording shows the route from there)" if f.get("start") else ""
            lines.append(f"- {p[0]:.1f} {p[1]:.1f} {p[2]:.1f}: {f['what']} (env {f['env']}, episode {f['episode']}, step {f['step']}{began}){rec}")
        lines.append("")
    open(os.path.join(run_dir, "findings.md"), "w", encoding="utf-8").write("\n".join(lines))
    return out


if __name__ == "__main__":
    print(make(sys.argv[1], sys.argv[2] if len(sys.argv) > 2 else ""))
