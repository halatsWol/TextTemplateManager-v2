"""Turns the chapter scripts (chapters.py) into the timeline Premiere builds: every time follows from the narration."""
import json, math, os, re, sys
import draw
from draw import ROOT, W, H

FPS = 30
SCALE, TOP = 0.76, 226           # where a window sits when the camera is at home
MARGIN = 80                      # shadow margin of draw.window
fr = lambda t: round(t * FPS) / FPS
CLIPS = {c["id"]: c for c in json.load(open(os.path.join(ROOT, "audio", "timings.json"), encoding="utf-8"))}
SHOTS = json.load(open(os.path.join(ROOT, "shots", "shots.json"), encoding="utf-8"))   # name -> crop rectangle
norm = lambda x, y: [round(x / W, 6), round(y / H, 6)]


class Said:
    def __init__(self, clip, start): self.clip, self.start, self.end = clip, start, start + clip["dur"]
    def at(self, word, n=1, plus=0.0):
        """When a word starts (the n-th match)."""
        want = re.sub(r"[^a-z0-9]", "", word.lower()); k = 0
        for w, t in self.clip["words"]:
            if re.sub(r"[^a-z0-9]", "", w.lower()) == want:
                k += 1
                if k == n: return self.start + t + plus
        raise ValueError(f"'{word}' not in {self.clip['id']}: {self.clip['text']}")


class Chapter:
    def __init__(self, n, name, head, sub, small=None, card=4.0):
        self.n, self.name, self.t = n, name, 0.0
        self.shots, self.moves, self.titles, self.over, self.audio = [], [], [], [], []
        self.para, self.waited, self.until, self.stay = None, False, None, False
        self.later = []
        self.fixed = []          # (start, end, what): overlays that belong to a spot of the picture
        if card: self.card(small or f"Chapter {n}", head, sub, card)

    # --- time
    def wait(self, s): self.t += s; self.waited = True; return self.t
    def say(self, cid, gap=None):
        c = CLIPS[cid]; p = (c["chapter"], c["para"])
        if gap is None: gap = 0 if self.para is None else (.18 if p == self.para else .75)
        if c.get("faint") and not self.waited: gap = 0
        self.para = p; self.waited = False; self.t = math.ceil((self.t + gap) * FPS - .01) / FPS
        s = Said(c, self.t); self.audio.append((cid, self.t)); self.t = s.end
        return s

    # --- pictures
    def shot(self, name, at=None, fade=.25, view=None):
        """Next picture; view = "home" or a rectangle: the new picture dissolves in already seen from there."""
        if view: self.moves.append((fr(self.t if at is None else at), 0, (1.0, W / 2, H / 2) if view == "home" else self.aim(name, view, .92, 2.0))); self.moves.sort(key=lambda m: m[0])
        self.shots.append(dict(name=name, t=fr(self.t if at is None else at), fade=fade)); self.shots.sort(key=lambda s: s["t"]); return self
    def clear(self, at, fade=.3):
        """No window from here on (closing card)."""
        self.until = fr(at)
    def place(self, name):
        l, t, r, b = SHOTS[name]; w, h = r - l, b - t
        s = min(SCALE, 1560 / w, 806 / h); return w, h, s, (W - w * s) / 2, TOP + (802 - h * s) / 2
    def shot_at(self, t):
        cur = None
        for s in self.shots:
            if s["t"] <= t + .02: cur = s["name"]
        return cur or self.shots[0]["name"]

    # --- camera: (zoom, x, y) = the frame point (x, y at home) that sits in the middle
    def zoom(self, rect, at=None, dur=.8, fill=.72, most=2.0):
        """Moves the camera onto a rectangle of the current shot."""
        t = fr(self.t if at is None else at); self.moves.append((t, fr(dur), self.aim(self.shot_at(t + dur), rect, fill, most))); self.moves.sort(key=lambda m: m[0]); return t + dur
    def aim(self, name, rect, fill, most):
        w, h, s, left, top = self.place(name); x, y, rw, rh = rect
        z = min(fill * W / (rw * s), fill * H / (rh * s), most); z = max(z, 1.0)
        cx, cy = left + (x + rw / 2) * s, top + (y + rh / 2) * s
        # stay on the window: no more than 70 px beyond its edge where it is larger than the frame
        for size, lo, hi, axis in ((W, left, left + w * s, 0), (H, top, top + h * s, 1)):
            half = size / 2 / z; a, b = lo - 70 / z + half, hi + 70 / z - half; v = (cx, cy)[axis]
            v = min(max(v, a), b) if a <= b else (lo + hi) / 2
            if axis: cy = v
            else: cx = v
        return z, cx, cy
    def home(self, at=None, dur=.7):
        t = fr(self.t if at is None else at); self.moves.append((t, fr(dur), (1.0, W / 2, H / 2))); self.moves.sort(key=lambda m: m[0]); return t + dur
    def cam(self, t):
        cur = (1.0, W / 2, H / 2)
        for a, d, c in self.moves:
            if t >= a + d - .01: cur = c
            elif t > a + .01: raise ValueError(f"{self.name}: something starts at {t:.2f} during the camera move {a:.2f}-{a + d:.2f}")
        return cur
    def cuts(self, t): return any(not d and abs(m - t) < .02 for m, d, _c in self.moves)
    def to_frame(self, x, y, t, shot=None):
        w, h, s, left, top = self.place(shot or self.shot_at(t)); z, cx, cy = self.cam(t)
        return W / 2 + (left + x * s - cx) * z, H / 2 + (top + y * s - cy) * z, s * z

    # --- things on top; placed when the chapter is built, so the camera moves are all known by then
    def box(self, *a, **k): self.later.append((self.put_box, a, k)); return self
    def chip(self, *a, **k): self.later.append((self.put_chip, a, k)); return self
    def pointer(self, *a, **k): self.later.append((self.put_pointer, a, k)); return self
    def ring(self, *a, **k): self.later.append((self.put_ring, a, k)); return self
    def title(self, head, sub, at=None): self.titles.append((fr(self.t if at is None else at), head, sub)); return self
    def put_box(self, rect, start, end, label=None, side="top"):
        start, end = fr(start), fr(end); x, y, w, h = rect; self.fixed.append((start, end, f"box {rect}"))
        fx, fy, k = self.to_frame(x + w / 2, y + h / 2, start)
        f, _ = draw.box(w * k, h * k)
        self.over.append(dict(group="box", item=f, start=start, end=end, position=[[start, norm(fx, fy)]],
                              scale=[[start, 56], [start + .2, 50]], opacity=[[start, 0], [start + .15, 100], [end - .2, 100], [end, 0]]))
        if label: self.put_chip(label, rect, start + .1, end, side)
        return self
    def put_chip(self, text, rect, start, end, side="top"):
        start, end = fr(start), fr(end); x, y, w, h = rect
        f, (cw, ch) = draw.chip(text); fx, fy, k = self.to_frame(x + w / 2, y + h / 2, start); cw, ch = cw / 2, ch / 2
        dx, dy = dict(top=(0, -h * k / 2 - 40), bottom=(0, h * k / 2 + 42), left=(-w * k / 2 - cw / 2 - 2, 0), right=(w * k / 2 + cw / 2 + 2, 0), middle=(0, 0))[side]
        px, py = min(max(fx + dx, cw / 2 + 8), W - cw / 2 - 8), min(max(fy + dy, 44), H - 44)
        self.over.append(dict(group="chip", item=f, start=start, end=end, position=[[start, norm(px, py)]], scale=[[start, 50]],
                              opacity=[[start, 0], [start + .2, 100], [end - .2, 100], [end, 0]]))
    def put_pointer(self, points, times, end, click=True):
        """The mouse pointer along points (shot coordinates), reaching them at the given times; a click ring at the last."""
        f, _ = draw.pointer(); ts = [fr(t) for t in times]; end = fr(end)
        keys = []
        for (x, y), t in zip(points, ts):
            fx, fy, _ = self.to_frame(x, y, ts[0]); self.cam(t); keys.append([t, norm(fx, fy)])
        self.fixed.append((ts[0], end, f"pointer {points[-1]}"))
        self.over.append(dict(group="pointer", item=f, start=ts[0], end=end, position=keys, scale=[[ts[0], 50]],
                              opacity=[[ts[0], 0], [ts[0] + .15, 100], [end - .15, 100], [end, 0]]))
        if click: self.put_ring(points[-1], ts[-1])
        return self
    def click(self, x, y, at, start=None, stay=.45):
        """Pointer comes from lower right and clicks at `at`."""
        s = at - .75 if start is None else start
        return self.pointer([(x + 150, y + 120), (x, y)], [s, at - .1], at + stay)
    def put_ring(self, p, t):
        f, _ = draw.ring(); t = fr(t + .1); fx, fy, _ = self.to_frame(*p, t)
        self.over.append(dict(group="ring", item=f, start=t, end=t + .4, position=[[t, norm(fx, fy)]], scale=[[t, 12], [t + .4, 46]], opacity=[[t, 100], [t + .4, 0]]))
    def keys(self, labels, times, press, off, y=905, x=W / 2, combo=True):
        """Key caps, each with its word; all light up at `press` (combo) or one after the other as they come."""
        press, off = fr(press), fr(off); gap = 72 if combo else 26
        widths = [draw.key(l, False)[1][0] / 2 - 48 for l in labels]; total = sum(widths) + gap * (len(labels) - 1); cx = x - total / 2
        for i, (l, w, t) in enumerate(zip(labels, widths, times)):
            t = fr(t); pos = [[t, norm(cx + w / 2, y)]]; on = press if combo else fr(t + .2)
            if on - t < .1: on = fr(t + .1)
            self.over.append(dict(group="key", item=draw.key(l, False)[0], start=t, end=on, position=pos, scale=[[t, 62], [fr(min(t + .2, on)), 50]], opacity=[[t, 0], [fr(min(t + .12, on)), 100]]))
            pos = [[on, pos[0][1]]]
            self.over.append(dict(group="key", item=draw.key(l, True)[0], start=on, end=off, position=pos, scale=[[on, 50], [on + .1, 45], [on + .27, 50]], opacity=[[on, 100], [max(off - .2, on + .1), 100], [off, 0]]))
            if combo and i:
                pt = max(fr(t - .15), fr(times[0]))
                self.over.append(dict(group="key", item=draw.plus()[0], start=pt, end=off, position=[[pt, norm(cx - gap / 2, y)]], scale=[[pt, 50]], opacity=[[pt, 0], [pt + .12, 100], [off - .2, 100], [off, 0]]))
            cx += w + gap
        return self
    def image(self, item, start, end, x, y, scale=50, to=None, fade=.35, group="card", grow=None):
        start, end = fr(start), fr(end); p = [[start, norm(x, y)]] + ([[end, norm(*to)]] if to else [])
        s = [[start, scale]] + ([[end, grow]] if grow else [])
        self.over.append(dict(group=group, item=item, start=start, end=end, position=p, scale=s, opacity=[[start, 0], [start + fade, 100], [end - fade, 100], [end, 0]]))
    def decor(self, start, end, key=(640, 880)):
        spots = [("sheet", 240, 260, 22), ("sheet", 1690, 240, -18), ("sheet", 330, 850, -20), ("sheet", 1600, 860, 24), ("cap", *key, 16), ("cap", 1290, 200, -16), ("cap", 130, 560, -14), ("cap", 1800, 590, 14)]
        for i, (k, x, y, d) in enumerate(spots):
            self.image(draw.decor(k)[0], start, end, x, y, 50 if i % 3 else 60, (x + d * .6, y - abs(d)), group="decor")
    def card(self, small, head, sub, dur):
        s = self.t; e = s + dur; self.decor(s, e); self.image(draw.card(small, head, sub)[0], s, e, W / 2, 520, 97, group="card", grow=100); self.t = e

    # --- result
    def build(self):
        end = fr(self.t); clips = []; add = clips.append
        if self.stay:                    # the closing card stays to the last frame
            for c in self.over:
                if c["group"] in ("card", "decor", "chip") and c["end"] >= end - .01: c["opacity"] = c["opacity"][:2]
        for f, a, k in self.later: f(*a, **k)
        self.later = []
        for a, b, what in self.fixed:
            for m, d, _c in self.moves:
                if m < b - .2 and m + d > a + .02: raise ValueError(f"{self.name}: {what} {a:.2f}-{b:.2f} is on screen during the camera move {m:.2f}-{m + d:.2f}")
            if b > end + .01 or b - a < .4: raise ValueError(f"{self.name}: {what} {a:.2f}-{b:.2f}, chapter ends at {end:.2f}")
        add(dict(item=draw.background()[0], group="background", start=0, end=end))
        lanes = [0, 0]; lane = 0
        for i, s in enumerate(self.shots):
            nxt = self.shots[i + 1] if i + 1 < len(self.shots) and not self.shots[i + 1].get("cut") else None
            stop = (self.until or end) if nxt is None else fr(nxt["t"] + nxt["fade"])
            w, h, k, left, top = self.place(s["name"]); f, _ = draw.window(os.path.join(ROOT, "shots", SHOTS_FILE.get(s["name"], s["name"]) + ".png"), SHOTS[s["name"]], s["name"])
            a = s["t"]; ts = [a]
            for m, d, _c in self.moves:
                if d and m + d > a + .01 and m < stop - .01:
                    if m < a - .01 or m + d > stop + .01: raise ValueError(f"{self.name}: shot {s['name']} changes at {a:.2f}/{stop:.2f} during the camera move {m:.2f}-{m + d:.2f}")
                    ts += [m, m + d]
            pos, sc = [], []
            for t in sorted({fr(t) for t in ts}):
                z, cx, cy = self.cam(min(t, fr(nxt["t"]) - .04) if nxt is not None and self.cuts(nxt["t"]) else t); pos.append([t, norm(W / 2 + (left + w * k / 2 - cx) * z, H / 2 + (top + h * k / 2 - cy) * z)]); sc.append([t, round(k * z * 100, 3)])
            up = i % 2 == 1                         # every other shot lies on the upper lane
            op = []
            first, last = i == 0, nxt is None
            if first or up: op += [[a, 0], [fr(a + s["fade"]), 100]]
            if last: op += [[stop - .35, 100], [stop, 0]]
            elif up: op += [[fr(nxt["t"]), 100], [stop, 0]]
            clips.append(dict(item=f, group="window2" if up else "window1", start=a, end=stop, position=pos, scale=sc, **(dict(opacity=op) if op else {})))
        for i, (t, head, sub) in enumerate(self.titles):
            if not head: continue          # "" ends the last title
            until = self.titles[i + 1][0] if i + 1 < len(self.titles) else end; parts = [[t, until]]; away = None
            for a, d, c in sorted(self.moves):
                if c[0] > 1.001 and away is None: away = a
                elif c[0] <= 1.001 and away is not None: parts = cutout(parts, away, a + d - .15); away = None
            if away is not None: parts = cutout(parts, away, end + 9)
            for a, b in parts:
                if b - a < .7: continue
                a, b = fr(a), fr(b); f, _ = draw.title(head, sub)
                add(dict(item=f, group="title", start=a, end=b, position=[[a, norm(W / 2, 112)]], opacity=[[a, 0], [a + .3, 100], [b - .25, 100], [b, 0]]))
        clips += self.over
        order = ["background", "decor", "window1", "window2", "box", "ring", "pointer", "chip", "title", "key", "card"]; tracks = []
        for g in order:
            mine = []
            for c in sorted((c for c in clips if c["group"] == g), key=lambda c: c["start"]):
                c["start"], c["end"] = fr(c["start"]), fr(min(c["end"], end))
                for lane in mine:
                    if lane[-1]["end"] <= c["start"] + .001: lane.append(c); break
                else: mine.append([c])
            for k, lane in enumerate(mine):
                for c in lane: c["track"] = len(tracks)
                tracks.append(g + (f" {k + 1}" if len(mine) > 1 else ""))
        for c in clips: c.pop("group", None)
        for cid, t in self.audio: clips.append(dict(item=f"audio/{CLIPS[cid].get('file', cid)}.wav", audio=True, track=0, start=fr(t)))
        return dict(name=self.name, bin="Chapters", tracks=tracks, clips=clips), end


SHOTS_FILE = dict(help_menu="help_empty", modes_before="modes_after")      # shot name -> file name, when several crops share a picture


def cutout(parts, a, b):
    out = []
    for x, y in parts:
        if y <= a or x >= b: out.append([x, y]); continue
        if x < a: out.append([x, a + .25])
        if y > b: out.append([b, y])
    return out


def on_screen(text):
    for a, b in (("Text Template Manager", "TextTemplateManager"), ("T T M", "ttm"), ("T H X", "THX"), ("R T F", "RTF"), ("R E L", "REL"), ("TEAM dash REL", "TEAM-REL"), ("REL dash TEAM", "REL-TEAM"),
                 ("Shift, plus Alt, plus Y", "Shift+Alt+Y"), ("Control, plus S", "Ctrl+S"), ("Control, plus C", "Ctrl+C"), ("Control, plus F", "Ctrl+F"), ("HTML Atlassian", "HTML/Atlassian"), ("HTML Xurrent", "HTML/Xurrent")): text = text.replace(a, b)
    return text


def write(chapters, names):
    seqs, starts, t, srt = [], [], 0.0, []
    for c in chapters:
        q, end = c.build(); q["length"] = end; starts.append((t, c)); seqs.append(q)
        for cid, a in c.audio:
            k = CLIPS[cid]; srt.append((t + a, t + a + k["dur"], on_screen(k["text"])))
        t = fr(t + end)
    main = dict(name="TTM Tutorial", bin="Main", tracks=["chapters"], length=t, clips=[dict(item="sequence/" + c.name, track=0, start=a) for a, c in starts])
    files = sorted({c["item"] for q in seqs for c in q["clips"]})
    json.dump(dict(scheme=draw.THEMES["active"], files=files, sequences=seqs, main=main), open(os.path.join(ROOT, "tools", "timeline.json"), "w", encoding="utf-8"))
    ts = lambda s: f"{int(s // 3600):02d}:{int(s % 3600 // 60):02d}:{int(s % 60):02d},{int(round(s % 1 * 1000)) % 1000:03d}"
    with open(os.path.join(ROOT, "out", "TextTemplateManager tutorial.srt"), "w", encoding="utf-8") as f:
        for i, (a, b, x) in enumerate(srt, 1): f.write(f"{i}\n{ts(a)} --> {ts(b)}\n{x}\n\n")
    with open(os.path.join(ROOT, "out", "chapters.txt"), "w", encoding="utf-8") as f:
        for a, c in starts: f.write(f"{int(a // 60)}:{int(a % 60):02d} {names[c.n]}\n")
    print(f"{len(chapters)} chapters, {sum(len(q['clips']) for q in seqs)} clips, {len(files)} files, {int(t // 60)}:{t % 60:04.1f}")
