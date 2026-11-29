"""Train EA-style curiosity playtesting bots on a level (PPO, stable-baselines3), several games at once.
   python train.py --game-dir <copy of the built game> --level jungle_level.json --run-dir <folder> [--steps 2000000]
   [--envs 6] [--minutes 0] [--frames 4] [--max-steps 1500] [--device cpu] [--resume]
Writes into the run folder as it goes: status.json, coverage.json, findings.jsonl, heatmap.png, findings.md,
recordings/ (episodes with a finding; they replay exactly), model.zip + vecnormalize.pkl. A file named STOP in the
run folder ends it cleanly."""
import argparse
import json
import os
import time
from collections import defaultdict

from stable_baselines3 import PPO
from stable_baselines3.common.callbacks import BaseCallback
from stable_baselines3.common.vec_env import SubprocVecEnv, VecMonitor, VecNormalize

import report
from relic_env import RelicEnv


def make(a, i):
    return lambda: RelicEnv(a.game_dir, a.level, a.run_dir, env_id=i, seed=i + 1, frames=a.frames, max_steps=a.max_steps)


class Status(BaseCallback):
    def __init__(self, a, every=25000):
        super().__init__()
        self.a, self.every, self.last, self.t0 = a, every, 0, time.time()

    def _on_step(self):
        if self.a.minutes and time.time() - self.t0 > self.a.minutes * 60:
            self.write("finished")
            return False
        if os.path.exists(os.path.join(self.a.run_dir, "STOP")):
            self.write("stopping")
            return False
        if self.num_timesteps - self.last >= self.every:
            self.last = self.num_timesteps
            self.write("running")
        return True

    def write(self, state):
        a = self.a
        merged, deaths, how = defaultdict(int), [], defaultdict(set)
        for cov in self.training_env.env_method("coverage"):
            for x, y, z, n in cov["cells"]:
                merged[(x, y, z)] += n
            deaths += cov["deaths"]
            for k, v in cov.get("how", {}).items():
                how[k].update(v)
        json.dump({"cells": [[*k, v] for k, v in merged.items()], "deaths": deaths[-5000:], "how": {k: sorted(v) for k, v in how.items()}}, open(os.path.join(a.run_dir, "coverage.json"), "w"))
        report.make(a.run_dir, a.level)
        found, _ = report.findings(a.run_dir)
        kinds = defaultdict(int)
        for f in found:
            kinds[f["kind"]] += 1
        eps = list(self.model.ep_info_buffer)
        elapsed = time.time() - self.t0
        status = {
            "state": state, "level": a.level, "steps": int(self.num_timesteps), "target_steps": a.steps,
            "steps_per_s": round(self.num_timesteps / max(1, elapsed)), "elapsed_min": round(elapsed / 60, 1),
            "episodes_recent_mean_reward": round(float(sum(float(e["r"]) for e in eps)) / len(eps), 2) if eps else None,
            "episodes_recent_mean_length": round(sum(int(e["l"]) for e in eps) / len(eps)) if eps else None,
            "cells_reached": len(merged), "deaths": len(deaths), "findings": dict(kinds), "envs": a.envs,
            "updated": time.strftime("%Y-%m-%d %H:%M:%S"),
        }
        json.dump(status, open(os.path.join(a.run_dir, "status.json"), "w"), indent=2)
        self.model.save(os.path.join(a.run_dir, "model.zip"))
        self.training_env.save(os.path.join(a.run_dir, "vecnormalize.pkl"))


def main():
    p = argparse.ArgumentParser()
    p.add_argument("--game-dir", required=True)
    p.add_argument("--level", required=True)
    p.add_argument("--run-dir", required=True)
    p.add_argument("--steps", type=int, default=2_000_000)
    p.add_argument("--envs", type=int, default=6)
    p.add_argument("--minutes", type=float, default=0)   # stop after this long (0: when --steps are done)
    p.add_argument("--frames", type=int, default=4)
    p.add_argument("--max-steps", type=int, default=1500)
    p.add_argument("--device", default="cpu")   # a small policy network trains faster on the CPU; the games are the slow part
    p.add_argument("--resume", action="store_true")
    a = p.parse_args()
    os.makedirs(a.run_dir, exist_ok=True)
    json.dump(vars(a), open(os.path.join(a.run_dir, "config.json"), "w"), indent=2)

    venv = VecMonitor(SubprocVecEnv([make(a, i) for i in range(a.envs)]))
    norm_path, model_path = os.path.join(a.run_dir, "vecnormalize.pkl"), os.path.join(a.run_dir, "model.zip")
    if a.resume and os.path.exists(model_path):
        venv = VecNormalize.load(norm_path, venv)
        model = PPO.load(model_path, env=venv, device=a.device)
    else:
        venv = VecNormalize(venv, norm_obs=True, norm_reward=True, gamma=0.995)
        model = PPO("MlpPolicy", venv, n_steps=512, batch_size=1024, n_epochs=4, gamma=0.995, gae_lambda=0.95,
                    ent_coef=0.01, learning_rate=3e-4, policy_kwargs={"net_arch": [256, 256]}, device=a.device,
                    tensorboard_log=os.path.join(a.run_dir, "tb"), verbose=0)
    cb = Status(a)
    try:
        model.learn(total_timesteps=a.steps, callback=cb, reset_num_timesteps=not a.resume)
        if not os.path.exists(os.path.join(a.run_dir, "STOP")):
            cb.write("finished")
        else:
            cb.write("stopped")
    except Exception as e:
        json.dump({"state": "failed", "error": repr(e)}, open(os.path.join(a.run_dir, "status.json"), "w"))
        raise
    finally:
        venv.close()


if __name__ == "__main__":
    main()
