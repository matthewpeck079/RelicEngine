"""Self-check: an episode a learning bot saves replays exactly (ends where the bot ended).
   python verify_replay.py <game_dir> <level> <run_dir>   (exit 1 if it doesn't)"""
import os
import re
import subprocess
import sys

import numpy as np

from relic_env import RelicEnv

game_dir, level, run_dir = sys.argv[1], sys.argv[2], sys.argv[3]
env = RelicEnv(game_dir, level, run_dir, env_id=99, frontier=1.0)
env.reset()
rng = np.random.default_rng(7)
for _ in range(120):   # somewhere to start the next episode from
    env.step(rng.integers(env.action_space.nvec))
env.reset()   # a second episode, started from a spot already reached (frontier): it must replay exactly too
for _ in range(150):
    obs, *_ = env.step(rng.integers(env.action_space.nvec))
end = obs[:3]
env.flag = "verify"
episode = env.episode
env.reset()
env.close()
rec = os.path.join(run_dir, "recordings", f"env99_ep{episode}_verify.relicrec")
out = os.path.join(run_dir, "verify_replay")
subprocess.run([os.path.join(game_dir, "RelicEngine.exe"), "--replay", rec, "--out", out], cwd=game_dir, capture_output=True, timeout=300)
report = open(os.path.join(out, "replay_report.txt"), encoding="utf-8").read() if os.path.exists(os.path.join(out, "replay_report.txt")) else ""
m = re.search(r"Player at (-?[\d.]+) (-?[\d.]+) (-?[\d.]+)", report)
if not m:
    print("FAIL: no replay report\n" + report[:2000]); sys.exit(1)
replayed = [float(v) for v in m.groups()]
# The recording also holds the reset's last frame, so allow a step's worth of movement.
d = float(np.linalg.norm(np.array(replayed) - end))
print(f"bot ended at {np.round(end, 2)}, replay ended at {replayed}: {d:.3f} m apart -> {'PASS' if d < 0.6 else 'FAIL'}")
sys.exit(0 if d < 0.6 else 1)
