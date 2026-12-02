#!/usr/bin/env python3
"""
Eviterno Python brain  (standard library only, Python 3.8+)

Same design as radames_server.py, adapted to Eviterno's 12 attacks and two phases.
Unity talks to this process over UDP on 127.0.0.1 (JSON, one message per datagram).

  1. BEHAVIOUR DETECTION  - labels what the player did in the 0.7 s after every 0.25 s tick
                            (Hold, Approach, Retreat, Jump, Dash, Teleport, Attack, Heal/Parry).
  2. HEDGE                - 6 experts: uniform, mode, short habit, long habit, attack|last-move habit and a tiny online
                            softmax regression (pure Python; Eviterno has no C# net to lend). Weight_i ~ exp(-eta*loss_i),
                            loss = 1 - p_i(true move) in [0,1], eta_t = sqrt(8 ln N / t). The blend's loss stays within
                            2*sqrt(T/2 * ln N) + sqrt(ln N / 8) of the best expert, and "uniform" is one of the experts, so
                            the blend can never be much worse than guessing.
  3. THOMPSON BANDIT      - attack choice. One Beta(hits, misses) per (situation, attack); situation = distance bucket
                            (close/mid/far) x grounded x dash-ready = 12 cells. One draw per candidate, highest
                            (draw * damage) wins. Needs no model of the player, so noisy labels cannot fool it.
  4. PHYSICS AIM          - bolts, pillars, bombs: position + velocity * delay, clamped to the arena, plus alternates.

Run by hand:   python eviterno_server.py --state-dir ../../PlayerTelemetry
Unity starts it automatically (EviternoPyBridge.autoLaunch). Port 47822, so it can run next to the Radames brain (47821).
"""
import argparse
import json
import math
import os
import random
import socket
import sys
import time
from collections import deque

K = 8
NA = 13                                     # 0 = none, then the 12 EviternoBoss.Atk values
CLS = ["Hold", "Approach", "Retreat", "Jump", "Dash", "Teleport", "Attack", "Heal/Parry"]
ATK_NAMES = ["-", "Orb volley", "Big bomb", "Lightning", "Tele-dash", "Hitable orb", "Combo", "Lunge", "Waves",
             "Penances", "Tele-combo", "Red chain", "Cages"]
HORIZON = 0.7
EXPERT_NAMES = ["uniform", "mode", "short 20", "long 200", "habit atk|last", "softmax (py)"]
NE = len(EXPERT_NAMES)
LN_NE = math.log(NE)
DIST_EDGES = (6.0, 10.0)                    # close / mid / far (EviternoBoss.PickAttack splits at 5, 6.5 and 10)
DIST_NAMES = ("close", "mid", "far")
MAX_RUN = 9.0                               # clamp for the velocity used by the aim
NF = 1 + NA + 8 + (K + 1)                   # softmax feature count

#            none, orbs, bomb, bolt, dash, hitable, combo, lunge, waves, penance, telecombo, chain, cages
DEFAULT_DMG = [0, 140, 200, 210, 180, 160, 200, 200, 160, 210, 200, 210, 230]
#                 Hold  Appr  Retr  Jump  Dash  Tele  Atk   Heal
DEFAULT_PRIOR = [
    [0.5] * 8,
    [0.55, 0.45, 0.50, 0.35, 0.25, 0.20, 0.45, 0.75],   # Orb volley
    [0.60, 0.50, 0.55, 0.50, 0.35, 0.25, 0.55, 0.80],   # Big bomb
    [0.65, 0.50, 0.50, 0.45, 0.30, 0.25, 0.55, 0.80],   # Lightning
    [0.75, 0.70, 0.60, 0.30, 0.25, 0.20, 0.60, 0.80],   # Tele-dash
    [0.60, 0.35, 0.55, 0.30, 0.30, 0.20, 0.15, 0.70],   # Hitable orb (striking it back is the answer)
    [0.80, 0.80, 0.45, 0.35, 0.25, 0.20, 0.65, 0.85],   # Combo
    [0.75, 0.70, 0.50, 0.35, 0.25, 0.20, 0.60, 0.80],   # Lunge
    [0.60, 0.50, 0.55, 0.25, 0.30, 0.20, 0.55, 0.75],   # Waves
    [0.75, 0.55, 0.55, 0.50, 0.40, 0.30, 0.65, 0.85],   # Penances
    [0.80, 0.80, 0.50, 0.40, 0.30, 0.25, 0.65, 0.85],   # Tele-combo
    [0.65, 0.55, 0.45, 0.45, 0.35, 0.25, 0.60, 0.80],   # Red chain
    [0.70, 0.60, 0.55, 0.50, 0.40, 0.30, 0.65, 0.80],   # Cages
]


def uniform():
    return [1.0 / K] * K


def normalise(p):
    p = [max(1e-6, float(x)) for x in p]
    s = sum(p)
    return [x / s for x in p]


def counts_to_dist(counts, a=0.5):
    n = sum(counts) + a * K
    return [(c + a) / n for c in counts]


def argmax(a):
    best = 0
    for i in range(1, len(a)):
        if a[i] > a[best]:
            best = i
    return best


def r3(a):
    return [round(float(x), 3) for x in a]


def features(atk, d, dx, vx, vy, g, dr, tr, hp, ph, last):
    """Feature vector for the softmax expert (all roughly in [-1.5, 1.5])."""
    x = [1.0]
    oh = [0.0] * NA
    if 0 <= atk < NA:
        oh[atk] = 1.0
    x += oh
    toward = -vx if dx > 0 else vx                      # speed toward the boss
    x += [min(1.0, d / 12.0), 1.0 if g else 0.0, 1.0 if dr else 0.0, 1.0 if tr else 0.0,
          max(-1.5, min(1.5, vy / 15.0)), max(0.0, min(1.0, hp)), 1.0 if ph == 2 else 0.0,
          max(-1.5, min(1.5, toward / 8.0))]
    lo = [0.0] * (K + 1)
    lo[last + 1 if 0 <= last < K else 0] = 1.0
    return x + lo


class Softmax:
    """Tiny online multinomial logistic regression. The Python stand-in for Radames' C# net."""

    def __init__(self):
        self.w = [[0.0] * NF for _ in range(K)]
        self.n = 0

    def predict(self, x):
        z = [sum(wi * xi for wi, xi in zip(self.w[k], x)) for k in range(K)]
        m = max(z)
        e = [math.exp(v - m) for v in z]
        s = sum(e)
        return [v / s for v in e]

    def train(self, x, y):
        lr = max(0.02, 0.10 / (1.0 + self.n / 120.0))
        p = self.predict(x)
        for k in range(K):
            g = (1.0 if k == y else 0.0) - p[k]
            wk = self.w[k]
            for i, xi in enumerate(x):
                if xi:
                    wk[i] += lr * g * xi - lr * 1e-3 * wk[i]
        self.n += 1


class Pend:
    __slots__ = ("id", "t", "d0", "atk", "last", "x", "dists", "blend")

    def __init__(self, id_, t, d0, atk, last, x, dists, blend):
        self.id, self.t, self.d0, self.atk, self.last, self.x, self.dists, self.blend = id_, t, d0, atk, last, x, dists, blend


class Brain:
    def __init__(self):
        self.state_dir = ""
        self.logf = None
        self.prior = [row[:] for row in DEFAULT_PRIOR]
        self.dmg = DEFAULT_DMG[:]
        self.sid = None
        self.quit = False
        self.reset_learning()

    # ------------------------------------------------------------------ state
    def reset_learning(self):
        self.events = deque(maxlen=120)
        self.last_acts = [-1, -1, -1]
        self.pending = deque()
        self.last_label = -1
        self.hist = deque(maxlen=200)
        self.freq = [1.0 / K] * K
        self.habit = {}
        self.sm = Softmax()
        self.cum = [0.0] * NE
        self.rounds = 0
        self.blend_cum = 0.0
        self.acc = 1.0 / K
        self.samples = 0
        self.hits = {}
        self.miss = {}
        self.prior_strength = 2.0      # 0 = pure Beta(1,1) start; >0 = start from the designer's hit belief
        self.discount = 1.0            # <1 forgets old outcomes (tracks a player who adapts) but loses the guarantee
        self.use_damage = True
        self.open = {}
        self.decisions = {}
        self.last_dec = None
        self.n_decisions = 0
        self.ab = {"cs": [0, 0], "thompson": [0, 0], "base": [0, 0]}
        self.vx_ema = 0.0

    def state_path(self):
        return os.path.join(self.state_dir, "eviterno_py_state.json") if self.state_dir else ""

    def set_state_dir(self, d):
        if not d or self.state_dir:
            return
        self.state_dir = d
        try:
            os.makedirs(d, exist_ok=True)
            lp = os.path.join(d, "eviterno_py_log.jsonl")
            if os.path.exists(lp) and os.path.getsize(lp) > 20 * 1024 * 1024:
                os.replace(lp, lp + ".old")
            self.logf = open(lp, "a", encoding="utf-8")
        except OSError as e:
            print("log open failed:", e, file=sys.stderr)
        self.load()

    def save(self):
        p = self.state_path()
        if not p:
            return
        st = {
            "v": 1, "na": NA, "samples": self.samples, "rounds": self.rounds, "cum": self.cum,
            "blend_cum": self.blend_cum, "acc": self.acc, "hist": list(self.hist), "freq": self.freq,
            "habit": dict(self.habit), "sm": self.sm.w, "smn": self.sm.n,
            "hits": {"%d,%d" % k: v for k, v in self.hits.items()},
            "miss": {"%d,%d" % k: v for k, v in self.miss.items()},
            "ab": self.ab, "n_decisions": self.n_decisions,
            "prior_strength": self.prior_strength, "discount": self.discount, "use_damage": self.use_damage,
        }
        try:
            tmp = p + ".tmp"
            with open(tmp, "w", encoding="utf-8") as f:
                json.dump(st, f)
            os.replace(tmp, p)
        except OSError as e:
            print("save failed:", e, file=sys.stderr)

    def load(self):
        p = self.state_path()
        if not p or not os.path.exists(p):
            return
        try:
            with open(p, "r", encoding="utf-8") as f:
                st = json.load(f)
            if st.get("v") != 1 or st.get("na") != NA or len(st["cum"]) != NE or len(st["freq"]) != K:
                return
            if len(st["sm"]) != K or any(len(r) != NF for r in st["sm"]):
                return
            self.samples, self.rounds = int(st["samples"]), int(st["rounds"])
            self.cum, self.blend_cum, self.acc = [float(x) for x in st["cum"]], float(st["blend_cum"]), float(st["acc"])
            self.hist = deque([int(y) for y in st["hist"]], maxlen=200)
            self.freq = [float(x) for x in st["freq"]]
            self.habit = {k: [float(x) for x in v] for k, v in st["habit"].items()}
            self.sm.w = [[float(x) for x in r] for r in st["sm"]]
            self.sm.n = int(st["smn"])
            self.hits = {tuple(int(x) for x in k.split(",")): float(v) for k, v in st["hits"].items()}
            self.miss = {tuple(int(x) for x in k.split(",")): float(v) for k, v in st["miss"].items()}
            self.ab = st["ab"]
            self.n_decisions = int(st.get("n_decisions", 0))
            self.prior_strength = float(st.get("prior_strength", 2.0))
            self.discount = float(st.get("discount", 1.0))
            self.use_damage = bool(st.get("use_damage", True))
            print("loaded state: %d labels, %d outcomes" % (self.samples, int(sum(self.hits.values()) + sum(self.miss.values()))))
        except Exception as e:  # corrupt or old file: start fresh
            print("state ignored:", e, file=sys.stderr)
            self.reset_learning()

    def log(self, rec):
        if self.logf:
            try:
                self.logf.write(json.dumps(rec, separators=(",", ":")) + "\n")
                self.logf.flush()
            except OSError:
                pass

    # ------------------------------------------------------------------ 1. behaviour detection
    def label(self, t0, t1, d0, d1):
        """First rare action in the window wins (Teleport, Dash, Jump, Heal/Parry, Attack), else movement relative to the boss."""
        for c in (5, 4, 3, 7, 6):
            for (t, cc) in self.events:
                if cc == c and t0 < t <= t1:
                    return c
        if d1 - d0 > 0.9:
            return 2
        if d0 - d1 > 0.9:
            return 1
        return 0

    def on_event(self, m):
        c = int(m["c"])
        self.events.append((float(m["ts"]), c))
        self.last_acts = [c, self.last_acts[0], self.last_acts[1]]

    # ------------------------------------------------------------------ 2. experts + hedge
    def expert_dists(self, atk, x):
        h = list(self.hist)

        def cnt(seq):
            c = [0] * K
            for y in seq:
                c[y] += 1
            return c

        short = counts_to_dist(cnt(h[-20:]))
        long_ = counts_to_dist(cnt(h))
        if self.samples < 5:
            mode = uniform()
        else:
            mode = [0.3 / K] * K
            mode[argmax(self.freq)] += 0.7
        zeros = [0] * K
        last = self.last_acts[0]
        c0 = self.habit.get("%d" % atk, zeros)
        c1 = self.habit.get("%d|%d" % (atk, last), zeros)

        def smooth(counts, back, s):
            n = sum(counts)
            return [(counts[k] + s * back[k]) / (n + s) for k in range(K)]

        habit = smooth(c1, smooth(c0, long_, 2.0), 2.0)
        sm = normalise(self.sm.predict(x))
        return [uniform(), mode, short, long_, habit, sm]

    def weights(self):
        eta = math.sqrt(8.0 * LN_NE / (self.rounds + 1))
        lo = min(self.cum)
        w = [math.exp(-eta * (c - lo)) for c in self.cum]
        s = sum(w)
        return [v / s for v in w]

    def blend(self, dists):
        w = self.weights()
        return [sum(w[i] * dists[i][k] for i in range(NE)) for k in range(K)]

    def bound(self):
        t = max(1, self.rounds)
        return 2.0 * math.sqrt(t / 2.0 * LN_NE) + math.sqrt(LN_NE / 8.0)

    def learn(self, p, d1):
        y = self.label(p.t, p.t + HORIZON, p.d0, d1)
        for i in range(NE):
            self.cum[i] += 1.0 - p.dists[i][y]
        self.blend_cum += 1.0 - p.blend[y]
        self.rounds += 1
        self.acc += 0.04 * ((1.0 if argmax(p.blend) == y else 0.0) - self.acc)
        self.hist.append(y)
        self.freq = [self.freq[k] * 0.995 + (0.005 if k == y else 0.0) for k in range(K)]
        for key in ("%d" % p.atk, "%d|%d" % (p.atk, p.last)):
            c = self.habit.setdefault(key, [0.0] * K)
            c[y] += 1.0
        self.sm.train(p.x, y)
        self.samples += 1
        self.last_label = y
        self.log({"k": "lab", "t": round(p.t, 2), "atk": p.atk, "last": p.last, "y": y,
                  "d": [r3(v) for v in p.dists], "bl": r3(p.blend)})
        return {"t": "lb", "y": y, "id": p.id}

    # ------------------------------------------------------------------ tick
    def on_tick(self, m):
        t = float(m["ts"])
        px, bx = float(m["px"]), float(m["bx"])
        d0 = abs(px - bx)
        vx = float(m["vx"])
        self.vx_ema = 0.5 * self.vx_ema + 0.5 * vx
        atk = int(m["atk"])
        x = features(atk, d0, px - bx, vx, float(m.get("vy", 0.0)), m.get("g", 1), m.get("dr", 1), m.get("tr", 1),
                     float(m.get("hp", 1.0)), int(m.get("ph", 1)), self.last_acts[0])
        dists = self.expert_dists(atk, x)
        bl = self.blend(dists)
        self.pending.append(Pend(int(m["id"]), t, d0, atk, self.last_acts[0], x, dists, bl))
        labels = []
        while self.pending and self.pending[0].t + HORIZON <= t:
            labels.append(self.learn(self.pending.popleft(), d0))
        aim = self.aim(1.0, px, vx, float(m["amin"]), float(m["amax"]))
        return {"t": "tk", "id": int(m["id"]), "blend": r3(bl), "top": argmax(bl), "aim": aim,
                "lab": labels[-1]["y"] if labels else -1}

    # ------------------------------------------------------------------ 4. physics aim
    def aim(self, sec, px, vx, amin, amax):
        v = max(-MAX_RUN, min(MAX_RUN, 0.6 * vx + 0.4 * self.vx_ema))

        def clamp(x):
            return max(amin, min(amax, x))

        center = clamp(px + v * sec)
        if abs(v) > 1.0:
            spots = [center, clamp(px), clamp(px + 0.5 * v * sec)]      # keeps going / stops dead / slows down
        else:
            spots = [clamp(px), clamp(px - 2.2), clamp(px + 2.2)]       # standing: could slip either way
        return {"x": round(center, 3), "v": round(v, 3), "spots": r3(spots)}

    def on_aim(self, m):
        a = self.aim(float(m["sec"]), float(m["px"]), float(m["vx"]), float(m["amin"]), float(m["amax"]))
        return {"t": "aim", "rid": int(m["rid"]), "x": a["x"], "v": a["v"], "spots": a["spots"]}

    # ------------------------------------------------------------------ 3. contextual Thompson bandit
    @staticmethod
    def bucket(ctx):
        d = float(ctx.get("d", 0.0))
        db = 0 if d < DIST_EDGES[0] else (1 if d < DIST_EDGES[1] else 2)
        return db * 4 + (2 if ctx.get("g") else 0) + (1 if ctx.get("dr") else 0)

    @staticmethod
    def bucket_name(b):
        return "%s / %s / %s" % (DIST_NAMES[b // 4], "grounded" if (b & 2) else "airborne",
                                 "dash ready" if (b & 1) else "dash used")

    def posterior(self, b, a, p0):
        s = self.prior_strength
        return (1.0 + self.hits.get((b, a), 0.0) + s * p0, 1.0 + self.miss.get((b, a), 0.0) + s * (1.0 - p0))

    def on_decide(self, m):
        ctx, cands = m["ctx"], m["c"]
        n = len(cands)
        b = self.bucket(ctx)
        trust = 1.0 - math.exp(-self.samples / 80.0)
        ruth = float(m.get("ruth", 0.85)) * (0.35 + 0.65 * trust)
        d = float(ctx.get("d", 0.0))

        p0, post, dmgw, atks = [], [], [], []
        for c in cands:
            a = int(c["a"])
            atks.append(a)
            x = features(a, d, float(ctx.get("dx", 0.0)), float(ctx.get("vx", 0.0)), float(ctx.get("vy", 0.0)),
                         ctx.get("g", 1), ctx.get("dr", 1), ctx.get("tr", 1), float(ctx.get("hp", 1.0)),
                         int(ctx.get("ph", 1)), self.last_acts[0])
            bl = self.blend(self.expert_dists(a, x))
            p = sum(bl[k] * self.prior[a][k] for k in range(K))
            if ctx.get("heal"):
                p += (0.92 - p) * 0.7              # a heal leaves him standing still
            p = min(0.97, max(0.03, p))
            p0.append(p)
            post.append(self.posterior(b, a, p))
            dmgw.append(self.dmg[a] / 250.0 if self.use_damage else 1.0)

        theta = [random.betavariate(x, y) for (x, y) in post]
        ts_pick = argmax([theta[i] * dmgw[i] for i in range(n)])

        wins = [0] * n
        M = 200
        for _ in range(M):
            wins[argmax([random.betavariate(x, y) * dmgw[i] for i, (x, y) in enumerate(post)])] += 1
        bw = [max(float(c["w"]), 1e-4) for c in cands]
        sw = sum(bw)
        base_p = [x / sw for x in bw]
        prob = [ruth * wins[i] / M + (1.0 - ruth) * base_p[i] for i in range(n)]

        if random.random() < ruth:
            pick, src = ts_pick, "thompson"
        else:
            r, pick = random.random(), n - 1
            for i in range(n):
                r -= base_p[i]
                if r <= 0:
                    pick = i
                    break
            src = "base"

        did = int(m["did"])
        self.n_decisions += 1
        now = time.time()
        self.decisions[did] = (atks[pick], src, now)
        for k in [k for k, v in self.decisions.items() if now - v[2] > 30.0]:
            del self.decisions[k]
        mean = [x / (x + y) for (x, y) in post]
        self.last_dec = {"b": b, "atks": atks, "theta": theta, "mean": mean, "pick": pick}
        self.log({"k": "dec", "b": b, "atks": atks, "pick": pick, "src": src, "ruth": round(ruth, 3),
                  "theta": r3(theta), "mean": r3(mean)})
        return {"t": "dec", "did": did, "pick": pick, "src": src, "ruth": round(ruth, 4), "bucket": self.bucket_name(b),
                "theta": r3(theta), "mean": r3(mean), "p0": r3(p0), "prob": r3(prob)}

    def on_begin(self, m):
        a, did = int(m["a"]), int(m.get("did", 0))
        d = self.decisions.get(did)
        src = d[1] if d and d[0] == a else "cs"
        now = time.time()
        self.open[int(m["oid"])] = (self.bucket(m["ctx"]), a, src, now)
        for k in [k for k, v in self.open.items() if now - v[3] > 120.0]:
            del self.open[k]

    def on_outcome(self, m):
        o = self.open.pop(int(m["oid"]), None)
        if o is None:
            return
        b, a, src, _ = o
        hit = 1 if m.get("hit") else 0
        key = (b, a)
        if self.discount < 1.0:
            self.hits[key] = self.hits.get(key, 0.0) * self.discount
            self.miss[key] = self.miss.get(key, 0.0) * self.discount
        self.hits[key] = self.hits.get(key, 0.0) + hit
        self.miss[key] = self.miss.get(key, 0.0) + (1 - hit)
        rec = self.ab.setdefault(src, [0, 0])
        rec[0] += hit
        rec[1] += 1
        self.log({"k": "out", "b": b, "a": a, "hit": hit, "src": src})

    # ------------------------------------------------------------------ stats for the F8 overlay
    def by_attack(self):
        out = []
        for a in range(1, NA):
            h = sum(v for (b, aa), v in self.hits.items() if aa == a)
            mi = sum(v for (b, aa), v in self.miss.items() if aa == a)
            if h + mi > 0:
                out.append({"a": a, "hits": round(h, 2), "n": round(h + mi, 2)})
        return out

    def stats(self):
        w, r = self.weights(), max(1, self.rounds)
        best = min(range(NE), key=lambda i: self.cum[i])
        experts = [{"name": EXPERT_NAMES[i], "w": round(w[i], 4), "cum": round(self.cum[i], 2),
                    "mp": round(1.0 - self.cum[i] / r, 4)} for i in range(NE)]
        arms, bucket, bn = [], "-", 0
        if self.last_dec:
            d = self.last_dec
            bucket = self.bucket_name(d["b"])
            for i, a in enumerate(d["atks"]):
                h, mi = self.hits.get((d["b"], a), 0.0), self.miss.get((d["b"], a), 0.0)
                bn += int(h + mi)
                arms.append({"a": a, "hits": h, "misses": mi, "mean": round(d["mean"][i], 3),
                             "theta": round(d["theta"][i], 3), "pick": 1 if i == d["pick"] else 0})
        ab = self.ab
        return {"t": "st", "samples": self.samples, "rounds": self.rounds,
                "regret": round(self.blend_cum - min(self.cum), 3), "bound": round(self.bound(), 2),
                "blendMp": round(1.0 - self.blend_cum / r, 4), "bestMp": round(1.0 - self.cum[best] / r, 4),
                "bestName": EXPERT_NAMES[best], "acc": round(self.acc, 3), "lastLabel": self.last_label,
                "bucket": bucket, "bucketN": bn, "arms": arms, "experts": experts,
                "decisions": self.n_decisions, "outcomes": int(sum(self.hits.values()) + sum(self.miss.values())),
                "byAtk": self.by_attack(),
                "ab": {"tsH": ab["thompson"][0], "tsN": ab["thompson"][1], "baseH": ab["base"][0], "baseN": ab["base"][1],
                       "csH": ab["cs"][0], "csN": ab["cs"][1]}}

    # ------------------------------------------------------------------ dispatch
    def on_hello(self, m):
        if len(m.get("prior", [])) == NA * K:
            p = [float(x) for x in m["prior"]]
            self.prior = [p[i * K:(i + 1) * K] for i in range(NA)]
        if len(m.get("dmg", [])) == NA:
            self.dmg = [float(x) for x in m["dmg"]]
        sid = m.get("sid")
        if sid != self.sid:
            self.sid = sid
            self.pending.clear()
            self.open.clear()
            self.events.clear()
            self.last_acts = [-1, -1, -1]
        self.set_state_dir(m.get("dir", ""))
        return {"t": "pong", "v": 1, "samples": self.samples}

    def handle(self, m):
        t = m.get("t")
        if t == "tk":
            return self.on_tick(m)
        if t == "ev":
            self.on_event(m)
        elif t == "dec":
            return self.on_decide(m)
        elif t == "aim":
            return self.on_aim(m)
        elif t == "bg":
            self.on_begin(m)
        elif t == "oc":
            self.on_outcome(m)
        elif t == "cx":
            self.open.pop(int(m["oid"]), None)
        elif t == "clr":
            self.pending.clear()
        elif t == "hello":
            return self.on_hello(m)
        elif t == "sv":
            self.save()
        elif t == "rst":
            self.reset_learning()
            p = self.state_path()
            if p and os.path.exists(p):
                os.remove(p)
            print("model reset")
        elif t == "quit":
            self.quit = True
        return None


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--port", type=int, default=47822)
    ap.add_argument("--state-dir", default="")
    ap.add_argument("--idle-exit", type=float, default=0.0, help="exit after this many seconds without a message (0 = never)")
    args = ap.parse_args()

    sock = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
    try:
        sock.bind(("127.0.0.1", args.port))
    except OSError:
        print("port %d already in use: another server is running" % args.port)
        return
    sock.setsockopt(socket.SOL_SOCKET, socket.SO_RCVBUF, 1 << 20)
    sock.settimeout(0.25)

    brain = Brain()
    if args.state_dir:
        brain.set_state_dir(args.state_dir)
    print("eviterno python brain listening on 127.0.0.1:%d" % args.port, flush=True)

    client, last_stats, last_save, last_rx = None, 0.0, time.time(), time.time()
    while True:
        data = None
        try:
            data, addr = sock.recvfrom(65535)
            client, last_rx = addr, time.time()
        except socket.timeout:
            pass
        except ConnectionResetError:
            continue
        if data:
            try:
                reply = brain.handle(json.loads(data.decode("utf-8")))
                if reply is not None:
                    sock.sendto(json.dumps(reply, separators=(",", ":")).encode("utf-8"), client)
            except Exception as e:      # never let one bad packet kill the brain
                print("error:", repr(e), file=sys.stderr, flush=True)
        now = time.time()
        if client and now - last_stats >= 1.0:
            last_stats = now
            try:
                sock.sendto(json.dumps(brain.stats(), separators=(",", ":")).encode("utf-8"), client)
            except Exception:
                pass
        if now - last_save >= 30.0:
            last_save = now
            brain.save()
        if brain.quit or (args.idle_exit > 0 and now - last_rx > args.idle_exit):
            brain.save()
            print("bye")
            return


if __name__ == "__main__":
    main()
