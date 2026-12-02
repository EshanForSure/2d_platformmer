#!/usr/bin/env python3
"""
Replay the log eviterno_server.py writes (eviterno_py_log.jsonl) and show how well each predictor, the Hedge blend and
the attack picker did. Standard library only.

    python eviterno_replay.py                       # default: ../../PlayerTelemetry/eviterno_py_log.jsonl
    python eviterno_replay.py path/to/log.jsonl
"""
import json
import math
import os
import sys
from collections import defaultdict

CLS = ["Hold", "Approach", "Retreat", "Jump", "Dash", "Teleport", "Attack", "Heal/Parry"]
ATK = ["-", "Orb volley", "Big bomb", "Lightning", "Tele-dash", "Hitable orb", "Combo", "Lunge", "Waves",
       "Penances", "Tele-combo", "Red chain", "Cages"]
EXPERTS = ["uniform", "mode", "short 20", "long 200", "habit atk|last", "softmax (py)"]
DIST = ("close", "mid", "far")


def bucket_name(b):
    return "%s/%s/%s" % (DIST[b // 4], "ground" if b & 2 else "air", "dash" if b & 1 else "nodash")


def pct(h, n):
    return "%5.1f%% (%d/%d)" % (100.0 * h / n, h, n) if n else "    -"


def main():
    here = os.path.dirname(os.path.abspath(__file__))
    path = sys.argv[1] if len(sys.argv) > 1 else os.path.normpath(os.path.join(here, "..", "..", "PlayerTelemetry", "eviterno_py_log.jsonl"))
    if not os.path.exists(path):
        print("no log at", path)
        return
    labs, outs, decs = [], [], []
    with open(path, "r", encoding="utf-8") as f:
        for line in f:
            try:
                r = json.loads(line)
            except ValueError:
                continue
            {"lab": labs, "out": outs, "dec": decs}.get(r.get("k"), []).append(r)

    print("log: %s\n  %d labelled windows, %d decisions, %d attack outcomes\n" % (path, len(labs), len(decs), len(outs)))

    # ------------------------------------------------------------ predictors
    if labs:
        ne = len(labs[0]["d"])
        T = len(labs)
        mp = [0.0] * ne
        ll = [0.0] * ne
        top = [0] * ne
        for r in labs:
            y = r["y"]
            for i in range(ne):
                p = r["d"][i][y]
                mp[i] += p
                ll[i] += -math.log(max(p, 1e-6))
                if max(range(8), key=lambda k: r["d"][i][k]) == y:
                    top[i] += 1
        bl_mp = sum(r["bl"][r["y"]] for r in labs) / T
        bl_top = sum(1 for r in labs if max(range(8), key=lambda k: r["bl"][k]) == r["y"])

        # replay Hedge from scratch to check the guarantee on this data
        cum = [0.0] * ne
        bcum = 0.0
        for t, r in enumerate(labs):
            eta = math.sqrt(8.0 * math.log(ne) / (t + 1))
            lo = min(cum)
            w = [math.exp(-eta * (c - lo)) for c in cum]
            s = sum(w)
            w = [x / s for x in w]
            p = sum(w[i] * r["d"][i][r["y"]] for i in range(ne))
            bcum += 1.0 - p
            for i in range(ne):
                cum[i] += 1.0 - r["d"][i][r["y"]]
        bound = 2.0 * math.sqrt(T / 2.0 * math.log(ne)) + math.sqrt(math.log(ne) / 8.0)

        print("PREDICTORS (what will the player do in the next 0.7 s)")
        print("  %-16s %10s %8s %9s" % ("", "p(true)", "top-1", "log loss"))
        for i in range(ne):
            nm = EXPERTS[i] if i < len(EXPERTS) else "expert %d" % i
            t1 = "   ties" if i == 0 else "%7.1f%%" % (100.0 * top[i] / T)      # uniform has no top pick
            print("  %-16s %10.3f %s %9.3f" % (nm, mp[i] / T, t1, ll[i] / T))
        print("  %-16s %10.3f %7.1f%%   (as logged)" % ("HEDGE blend", bl_mp, 100.0 * bl_top / T))
        print("  uniform guess would score p(true) 0.125, top-1 12.5%")
        best = min(range(ne), key=lambda i: cum[i])
        print("  replayed regret vs best expert (%s): %+.2f   guaranteed bound: %.2f   -> %s\n" % (
            EXPERTS[best] if best < len(EXPERTS) else best, bcum - cum[best], bound,
            "inside the bound" if bcum - cum[best] <= bound else "OUTSIDE THE BOUND"))

        freq = [0] * 8
        for r in labs:
            freq[r["y"]] += 1
        print("  what the player actually did: " + ", ".join("%s %d%%" % (CLS[k], round(100.0 * freq[k] / T)) for k in range(8) if freq[k]))
        print()

    # ------------------------------------------------------------ attacks
    if outs:
        by_a = defaultdict(lambda: [0, 0])
        by_b = defaultdict(lambda: [0, 0])
        by_ab = defaultdict(lambda: [0, 0])
        by_s = defaultdict(lambda: [0, 0])
        for r in outs:
            for d, key in ((by_a, r["a"]), (by_b, r["b"]), (by_ab, (r["b"], r["a"])), (by_s, r["src"])):
                d[key][0] += r["hit"]
                d[key][1] += 1
        print("HIT RATE PER ATTACK")
        for a in sorted(by_a):
            print("  %-12s %s" % (ATK[a] if a < len(ATK) else a, pct(*by_a[a])))
        print("\nHIT RATE PER SITUATION")
        for b in sorted(by_b):
            print("  %-22s %s" % (bucket_name(b), pct(*by_b[b])))
        print("\nHIT RATE BY WHO PICKED  (thompson = bandit, base = designer weights inside the mix, cs = designer weights, Python off/F6)")
        for s in sorted(by_s):
            print("  %-10s %s" % (s, pct(*by_s[s])))
        print("\nBEST ATTACK PER SITUATION (>= 5 outcomes)")
        best = {}
        for (b, a), (h, n) in by_ab.items():
            if n >= 5 and (b not in best or h / n > best[b][1]):
                best[b] = (a, h / n, n)
        for b in sorted(best):
            a, rate, n = best[b]
            print("  %-22s %-12s %3.0f%% of %d" % (bucket_name(b), ATK[a], 100 * rate, n))
        tot_h = sum(v[0] for v in by_a.values())
        tot_n = sum(v[1] for v in by_a.values())
        print("\noverall: %s" % pct(tot_h, tot_n))
    elif decs:
        print("decisions were logged but no outcomes yet: play until attacks have landed or missed")


if __name__ == "__main__":
    main()
