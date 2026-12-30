"""Compares two timelines and writes only the changes, for apply_edits.mjs: python edits.py <old.json> <new.json> <edits.json>"""
import json, sys
old, new = (json.load(open(f, encoding="utf-8")) for f in sys.argv[1:3]); fr = lambda t: round(round(t * 30) / 30, 4)
out = []


def named(q):
    seen, r = {}, {}
    for c in sorted(q["clips"], key=lambda c: c["start"]):
        k = (c.get("audio", False), c["track"], c["item"]); seen[k] = seen.get(k, 0) + 1; r[k + (seen[k],)] = c
    return r


def pair(a, b):
    """Same clips under the same key. Where a repeated clip comes more or less often than before, the ones that fit the shift of the narration belong together."""
    A, B = named(a), named(b); say = lambda q: {c["item"]: c["start"] for c in q["clips"] if c.get("audio")}
    x, y = say(a), say(b); marks = sorted((x[i], y[i] - x[i]) for i in x.keys() & y.keys())
    shift = lambda t: next((d for s, d in reversed(marks) if s <= t + .5), 0)
    for k in {k[:3] for k in A.keys() | B.keys()}:
        o, n = ([q.pop(i) for i in sorted(i for i in q if i[:3] == k)] for q in (A, B)); used = set(); m = 0
        if len(o) == len(n): links = list(zip(range(len(o)), range(len(n))))
        else:
            links = []
            for _, i, j in sorted((abs(c["start"] + shift(c["start"]) - e["start"]), i, j) for i, c in enumerate(o) for j, e in enumerate(n)):
                if ("o", i) not in used and ("n", j) not in used: used |= {("o", i), ("n", j)}; links.append((i, j))
        for i, j in links: A[k + (m,)], B[k + (m,)] = o[i], n[j]; m += 1
        for i in set(range(len(o))) - {i for i, _ in links}: A[k + (m,)] = o[i]; m += 1
        for j in set(range(len(n))) - {j for _, j in links}: B[k + (m,)] = n[j]; m += 1
    return A, B


def rel(c, p): return [[fr(t) - fr(c["start"]), v] for t, v in c.get(p, [])]


for a, b in zip(old["sequences"] + [old["main"]], new["sequences"] + [new["main"]]):
    assert a["name"] == b["name"] and a["tracks"] == b["tracks"], (a["name"], a["tracks"], b["tracks"]); A, B = pair(a, b); e = []
    if a is old["main"]:
        for q, l in ((a, old), (b, new)):
            for c, s in zip(q["clips"], l["sequences"]): c["end"] = c["start"] + s["length"]
    for k in A.keys() - B.keys(): e.append(dict(do="remove", audio=k[0], track=k[1], item=k[2], start=fr(A[k]["start"])))
    for k in B.keys() - A.keys(): e.append(dict(do="add", audio=k[0], track=k[1], item=k[2], start=fr(B[k]["start"]), clip=B[k]))
    for k in A.keys() & B.keys():
        x, y = A[k], B[k]; d = dict(do="change", audio=k[0], track=k[1], item=k[2], start=fr(x["start"]), by=fr(fr(y["start"]) - fr(x["start"])))
        if "end" in y and abs(fr(y["end"]) - fr(x["end"]) - d["by"]) > .001: d["end"] = fr(y["end"])
        for p in ("position", "scale", "opacity"):
            r, s = rel(x, p), rel(y, p)
            if len(r) != len(s) or any(abs(i[0] - j[0]) > .035 or i[1] != j[1] for i, j in zip(r, s)): d[p] = y.get(p, [])
        if len(d) > 6 or d["by"]: e.append(d)
    out.append(dict(name=a["name"], edits=e, length=b["length"]))
    print(a["name"], {w: sum(x["do"] == w for x in e) for w in ("remove", "add")}, "moved", sum(bool(x.get("by")) for x in e), "retimed", [(x["item"].split("/")[1][:28], [p for p in ("end", "position", "scale", "opacity") if p in x]) for x in e if x["do"] == "change" and len(x) > 6][:14 if a["name"][:2] in ("02", "12") else 0], [(x["do"], x["item"], x["start"]) for x in e if x["do"] != "change"])
json.dump(dict(sequences=out), open(sys.argv[3], "w"))
