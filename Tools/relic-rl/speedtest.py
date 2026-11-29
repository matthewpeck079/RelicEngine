"""How fast one game runs as a learning environment, and that a saved episode is a real recording.
   python speedtest.py <game_dir> <level> <run_dir>"""
import sys
import time

import numpy as np

from relic_env import RelicEnv

game_dir, level, run_dir = sys.argv[1], sys.argv[2], sys.argv[3]
t0 = time.time()
env = RelicEnv(game_dir, level, run_dir, env_id=0)
print(f"started in {time.time() - t0:.1f} s; observation {env.observation_space.shape[0]} numbers, actions {env.action_space}")
obs, info = env.reset()
rng = np.random.default_rng(1)
t0, n = time.time(), 0
for _ in range(600):
    obs, r, term, trunc, info = env.step(rng.integers(env.action_space.nvec))
    n += 1
    if term or trunc:
        env.reset()
dt = time.time() - t0
print(f"{n} steps in {dt:.1f} s: {n / dt:.0f} steps/s ({n * env.frames / dt:.0f} game frames/s); {len(env.counts)} cells reached; at {info['state']} {obs[:3]}, reach {info['reach']}")
env.flag = "speedtest"
t0 = time.time()
env.reset()
print(f"reset with save took {time.time() - t0:.1f} s")
env.close()
