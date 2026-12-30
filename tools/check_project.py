"""Compares the open project with the plan, start and length of every clip: node run_in_premiere.mjs dump_project.jsx 60 > dump.txt; python check_project.py dump.txt"""
import json, math, os, sys, wave
from draw import ROOT
fr = lambda t: round(t * 30) / 30
have, ok = {}, True
for l in open(sys.argv[1], encoding="utf-8").read().splitlines()[1:]:
    q, tr, name, a, b, _ = l.split("\t"); have.setdefault(q, []).append((tr, name, float(a), float(b)))
for q in json.load(open(os.path.join(ROOT, "tools", "timeline.json"), encoding="utf-8"))["sequences"]:
    left, bad = list(have.get(q["name"], [])), []
    for c in q["clips"]:
        name = c["item"].split("/")[1]; tr = "VA"[bool(c.get("audio"))] + str(c["track"] + 1); a = fr(c["start"])
        if c.get("audio"):
            w = wave.open(os.path.join(ROOT, *c["item"].split("/"))); b = a + math.floor(w.getnframes() / w.getframerate() * 30 + .01) / 30
        else: b = fr(c["end"])
        m = next((x for x in left if x[:2] == (tr, name) and abs(x[2] - a) < .02 and abs(x[3] - b) < .05), None)
        if m: left.remove(m)
        else: bad.append((tr, name, round(a, 3), round(b, 3)))
    ok = ok and not bad and not left
    print(q["name"], len(q["clips"]), "clips;", "ok" if not bad and not left else f"planned: {bad[:5]} project: {left[:5]}")
sys.exit(not ok)
