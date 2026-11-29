"""Relic Engine as a gymnasium environment for learning bots (EA SEED-style curiosity playtesting agents).

The game runs as `RelicEngine.exe --gym <level>` (Editor/GymSession.cs) and is driven a step at a time. The reward is
count-based curiosity, the way EA's playtesting agents explore: reaching a 1 m cell of the level pays 1/sqrt(times
that cell has been reached), so the agent keeps pushing into places it (and every player before it) rarely gets to.
Along the way it writes findings: standing somewhere the map tool says can't be reached (a sequence break or an
exploit), getting stuck, and dying. Episodes with a finding are saved as recordings that replay exactly.
"""
import json
import math
import os
import subprocess
from collections import defaultdict, deque

import gymnasium as gym
import numpy as np
from gymnasium import spaces

MARK = "@@GYM "
NO_WINDOW = 0x08000000  # CREATE_NO_WINDOW


class RelicEnv(gym.Env):
    metadata = {"render_modes": []}

    def __init__(self, game_dir, level, run_dir, env_id=0, seed=1, frames=4, max_steps=1500, cell=1.0, frontier=0.5):
        super().__init__()
        self.level, self.run_dir, self.env_id = level, run_dir, env_id
        self.frames, self.max_steps, self.cell, self.frontier = frames, max_steps, cell, frontier
        self.rng = np.random.default_rng(seed)
        os.makedirs(os.path.join(run_dir, "recordings"), exist_ok=True)
        exe = os.path.join(game_dir, "RelicEngine.exe")
        self.proc = subprocess.Popen(
            [exe, "--gym", level, "--seed", str(seed), "--out", os.path.join(run_dir, f"env{env_id}")],
            cwd=game_dir, stdin=subprocess.PIPE, stdout=subprocess.PIPE, stderr=subprocess.DEVNULL,
            text=True, bufsize=1, creationflags=NO_WINDOW)
        self.first = self._read()            # the game sends the first look once the level has settled
        self._send("info")
        self.layout = self._read()["layout"]
        n = len(self.first["obs"]) + 2       # + this cell's novelty, + how far through the episode
        self.observation_space = spaces.Box(-np.inf, np.inf, (n,), np.float32)
        self.action_space = spaces.MultiDiscrete([9, 2, 2, 2, 3])   # move, run, jump, drop, turn
        self.counts = defaultdict(int)       # every cell this bot has ever reached, and how often
        self.how = defaultdict(set)          # ...and in which states (standing, hanging, climbing...)
        self.spot = {}                       # where exactly it stood in each cell (to start episodes from)
        self.deaths, self.findings_seen = [], set()
        self.episode, self.steps, self.started = 0, 0, False
        self.start_at = None                 # where this episode began, when it wasn't the level start
        self.flag, self.last_pos, self.still = None, None, 0
        self.recent = deque(maxlen=60)
        self.findings_file = os.path.join(run_dir, "findings.jsonl")

    # ------------------------------------------------------------------ talking to the game
    def _send(self, line):
        self.proc.stdin.write(line + "\n")
        self.proc.stdin.flush()

    def _read(self):
        while True:
            line = self.proc.stdout.readline()
            if not line:
                raise RuntimeError(f"the game (env {self.env_id}) stopped")
            if line.startswith(MARK):
                return json.loads(line[len(MARK):])

    # ------------------------------------------------------------------ gymnasium
    def _cell(self, obs):
        x, y, z = obs[0], obs[1], obs[2]
        return (math.floor(x / self.cell), math.floor(y / self.cell), math.floor(z / self.cell))

    @staticmethod
    def _info(r):
        # stable-baselines3 keeps info["episode"] for its own episode stats, so the game's number goes by another name
        info = dict(r["info"])
        info["game_episode"] = info.pop("episode", None)
        return info

    def _obs(self, r):
        o = np.asarray(r["obs"], dtype=np.float32)
        novelty = 1.0 / math.sqrt(1 + self.counts.get(self._cell(o), 0))   # .get: reading must not add the cell
        return np.concatenate([o, [novelty, self.steps / self.max_steps]]).astype(np.float32)

    def reset(self, seed=None, options=None):
        super().reset(seed=seed)
        if not self.started:
            self.started, r = True, self.first
        else:
            save = ""
            if self.flag:
                path = os.path.join(self.run_dir, "recordings", f"env{self.env_id}_ep{self.episode}_{self.flag}.relicrec")
                save = f" save {path}"
                self._note({"recording": path, "about": self.flag})
            start = self._start()
            self.start_at = start.replace(" at ", "") or None
            self._send("reset" + save + start)
            r = self._read()
            self.episode += 1
        self.steps, self.flag, self.last_pos, self.still = 0, None, None, 0
        self.recent.clear()
        return self._obs(r), self._info(r)

    def step(self, action):
        m, run, jump, drop, turn = (int(a) for a in action)
        self._send(f"step {m} {run} {jump} {drop} {turn} {self.frames}")
        r = self._read()
        info, obs = self._info(r), r["obs"]
        self.steps += 1
        reward = -0.001
        c = self._cell(obs)
        # Only places the player is actually on (standing, hanging, climbing) count: mid-air cells would pay for
        # bouncing around instead of getting somewhere.
        if info.get("state") != "Airborne" and c != getattr(self, "_last_cell", None):
            reward += 1.0 / math.sqrt(1 + self.counts[c])
            self.counts[c] += 1
            self.how[c].add(info.get("state"))
            if info.get("state") == "Grounded":
                self.spot[c] = (float(obs[0]), float(obs[1]), float(obs[2]))
            self._last_cell = c
        ev = info.get("events", {})
        reward += 2.0 * ev.get("picked up", 0)
        terminated = False
        pos = (round(obs[0], 2), round(obs[1], 2), round(obs[2], 2))

        if info.get("dead"):
            reward -= 1.0
            terminated = True
            self.deaths.append(pos)
        if info.get("level") != self.level:   # went through an exit
            reward += 5.0
            terminated = True
            self._find("exit", pos, f"reached the exit to {info.get('level')}")
        # Standing somewhere the map tool says nobody can get to: a sequence break, or the map is wrong.
        if info.get("reach") in ("None", "High") and info.get("state") == "Grounded":
            self._find("unreachable", pos, f"standing where the map says can't be reached ({info['reach']})")
        # Trapped: over the last 60 steps (4 s) it tried at least 4 directions and a jump and never got 0.3 m from
        # where it was. Walking into one wall or tree isn't stuck; not being able to get out any way is.
        self.recent.append((pos, m, jump))
        if len(self.recent) == 60:
            start = self.recent[0][0]
            moved = max(math.dist(start, p) for p, _, _ in self.recent)
            tried = {mm for _, mm, _ in self.recent if mm != 0}
            jumped = any(j for _, _, j in self.recent)
            if moved < 0.3 and len(tried) >= 4 and jumped and info.get("state") == "Grounded":
                self._find("stuck", pos, f"trapped: tried {len(tried)} directions and jumping for 4 s, never got 0.3 m away")
        self.last_pos = pos
        truncated = self.steps >= self.max_steps
        return self._obs(r), float(reward), terminated, truncated, info

    def _start(self):
        # Go-Explore style: half the episodes start from somewhere already stood on, mostly the rarely reached
        # places (the frontier), so the bots spend their time pushing outward instead of re-walking the start.
        if not self.spot or self.rng.random() >= self.frontier:
            return ""
        cells = list(self.spot)
        w = np.array([1.0 / math.sqrt(self.counts.get(c, 1)) for c in cells])
        x, y, z = self.spot[cells[self.rng.choice(len(cells), p=w / w.sum())]]
        return f" at {x:.3f} {y + 0.05:.3f} {z:.3f}"

    # ------------------------------------------------------------------ findings and coverage
    def _note(self, d):
        with open(self.findings_file, "a", encoding="utf-8") as f:
            f.write(json.dumps({"env": self.env_id, "episode": self.episode, **d}) + "\n")

    def _find(self, kind, pos, what):
        key = (kind, round(pos[0]), round(pos[1]), round(pos[2]))
        if key in self.findings_seen:
            return
        self.findings_seen.add(key)
        self.flag = self.flag or kind
        self._note({"kind": kind, "pos": pos, "what": what, "step": self.steps, "start": self.start_at})

    def coverage(self):
        return {"cells": [[*k, v] for k, v in self.counts.items() if v > 0], "deaths": self.deaths[-2000:],
                "how": {f"{k[0]},{k[1]},{k[2]}": sorted(v) for k, v in self.how.items()}}

    def close(self):
        try:
            self._send("quit")
            self.proc.wait(timeout=5)
        except Exception:
            self.proc.kill()
