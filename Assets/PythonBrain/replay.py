#!/usr/bin/env python3
"""
Offline check for the Radames Python brain. Reads radames_py_log.jsonl (written by the server next to the
PlayerTelemetry files) and reports, without launching the game:

  * how well every expert and the Hedge blend predicted the player (mean probability given to the true move,
    top-1 accuracy), and Hedge regret against the bound -- with any learning-rate rule you want to try
  * hit rate per attack and per situation, and Thompson-picked vs designer-weighted vs old C# attacks

    python replay.py ../PlayerTelemetry/radames_py_log.jsonl
    python replay.py log.jsonl --eta 0.5          # fixed learning rate instead of sqrt(8 ln N / t)
"""
import argparse
import json
import math
from collections import defaultdict

ATK = ["-", "Slam", "Wide swing", "Low sweep", "Spikes", "Rocks", "Charge", "Claw", "Pillars", "Orbs"]
NAMES = ["uniform", "mode", "short 20", "long 200", "habit atk|last", "net (C#)", "ngram (C#)"]
DIST = ("close", "mid", "far")


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("log")
    ap.add_argument("--eta", type=float, default=0.0, help="fixed eta; 0 = sqrt(8 ln N / t)")
    a = ap.parse_args()

    labs, outs = [], []
    with open(a.log, encoding="utf-8") as f:
        for line in f:
            try:
                r = json.loads(line)
            except ValueError:
                continue
            if r.get("k") == "lab":
                labs.append(r)
            elif r.get("k") == "out":
                outs.append(r)

    n = len(NAMES)
    cum, top1, blend_cum, blend_top, t = [0.0] * n, [0] * n, 0.0, 0, 0
    for r in labs:
        y, d = r["y"], r["d"]
        eta = a.eta if a.eta > 0 else math.sqrt(8 * math.log(n) / (t + 1))
        lo = min(cum)
        w = [math.exp(-eta * (c - lo)) for c in cum]
        s = sum(w)
        w = [x / s for x in w]
        bl = [sum(w[i] * d[i][k] for i in range(n)) for k in range(8)]
        blend_cum += 1 - bl[y]
        blend_top += bl.index(max(bl)) == y
        for i in range(n):
            cum[i] += 1 - d[i][y]
            top1[i] += d[i].index(max(d[i])) == y
        t += 1

    if t:
        bound = 2 * math.sqrt(t / 2 * math.log(n)) + math.sqrt(math.log(n) / 8)
        print("== predicting the player (%d labelled windows) ==" % t)
        print("%-16s %10s %8s" % ("expert", "avg p(true)", "top-1"))
        for i in range(n):
            print("%-16s %10.3f %7.1f%%" % (NAMES[i], 1 - cum[i] / t, 100.0 * top1[i] / t))
        print("%-16s %10.3f %7.1f%%" % ("HEDGE BLEND", 1 - blend_cum / t, 100.0 * blend_top / t))
        print("regret vs best expert: %+.2f   guaranteed bound: %.2f   vs uniform: %+.2f"
              % (blend_cum - min(cum), bound, blend_cum - cum[0]))
    else:
        print("no labelled windows in the log yet")

    if outs:
        print("\n== attacks (%d outcomes) ==" % len(outs))
        by_atk, by_src, by_ctx = defaultdict(lambda: [0, 0]), defaultdict(lambda: [0, 0]), defaultdict(lambda: [0, 0])
        for o in outs:
            for tab, key in ((by_atk, o["a"]), (by_src, o["src"]), (by_ctx, (o["b"], o["a"]))):
                tab[key][0] += o["hit"]
                tab[key][1] += 1
        print("hit rate by who chose the attack:")
        for k, (h, c) in sorted(by_src.items()):
            print("  %-10s %5.1f%%  (%d/%d)" % ({"cs": "old C#"}.get(k, k), 100.0 * h / c, h, c))
        print("hit rate by attack:")
        for k, (h, c) in sorted(by_atk.items()):
            print("  %-12s %5.1f%%  (%d/%d)" % (ATK[k], 100.0 * h / c, h, c))
        print("best attack per situation (>=3 outcomes):")
        best = {}
        for (b, at), (h, c) in by_ctx.items():
            if c >= 3 and (b not in best or h / c > best[b][1]):
                best[b] = (at, h / c, c)
        for b in sorted(best):
            at, rate, c = best[b]
            print("  %-5s %-9s %-9s -> %-11s %4.0f%% (n=%d)" % (DIST[b // 4], "grounded" if b & 2 else "airborne",
                  "dash" if b & 1 else "no dash", ATK[at], 100 * rate, c))


if __name__ == "__main__":
    main()
