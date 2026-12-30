"""Quick look without Premiere: contact sheets of timeline frames. python preview.py <out folder> <step seconds> [chapter ...]"""
import os, sys, multiprocessing as mp
from PIL import Image, ImageDraw, ImageFont
import draw, chapters
K = .5


def value(keys, t):
    if t <= keys[0][0]: return keys[0][1]
    for (a, x), (b, y) in zip(keys, keys[1:]):
        if t <= b:
            f = (t - a) / (b - a) if b > a else 1
            return [p + (q - p) * f for p, q in zip(x, y)] if isinstance(x, list) else x + (y - x) * f
    return keys[-1][1]


def load(f, cache={}):
    if f not in cache:
        p = os.path.join(draw.ROOT, "graphics", draw.THEMES["active"], f[9:]) if f.startswith("graphics/") else os.path.join(draw.ROOT, f)
        im = Image.open(p).convert("RGBA"); cache[f] = im.resize((max(1, round(im.width * K)), max(1, round(im.height * K))), Image.BILINEAR)
    return cache[f]


def frame(q, t):
    im = Image.new("RGBA", (960, 540), "black")
    for c in sorted((c for c in q["clips"] if not c.get("audio") and c["start"] <= t < c["end"]), key=lambda c: c["track"]):
        x, y = value(c.get("position", [[0, [.5, .5]]]), t); s = value(c.get("scale", [[0, 100]]), t) / 100; o = value(c.get("opacity", [[0, 100]]), t) / 100
        p = load(c["item"]); w, h = max(1, round(p.width * s)), max(1, round(p.height * s))
        if (w, h) != p.size: p = p.resize((w, h), Image.BILINEAR)
        if o < .995: p = p.copy(); p.putalpha(p.getchannel("A").point(lambda v: int(v * o)))
        L = Image.new("RGBA", im.size); L.paste(p, (round(x * 960 - w / 2), round(y * 540 - h / 2))); im.alpha_composite(L)
    return im.convert("RGB")


def sheet(a):
    n, out, step = a; c = chapters.CHAPTERS[n][1](); q, end = c.build(); f = ImageFont.truetype("C:/Windows/Fonts/segoeui.ttf", 17); ts = []; t = step / 2
    while t < end: ts.append(t); t += step
    cols = 4; rows = -(-len(ts) // cols); im = Image.new("RGB", (cols * 500, rows * 306), "white"); d = ImageDraw.Draw(im)
    for i, t in enumerate(ts):
        x, y = i % cols * 500, i // cols * 306; im.paste(frame(q, t).resize((494, 278), Image.LANCZOS), (x, y))
        said = next((k for k, s in c.audio if s <= t < s + chapters_clip(k)), ""); d.text((x + 4, y + 279), f"{t:.1f}  {said}", "black", f)
    im.save(os.path.join(out, f"p{n:02d}.png")); return n, len(ts)


def chapters_clip(k):
    from engine import CLIPS
    return CLIPS[k]["dur"]


if __name__ == "__main__":
    out, step = sys.argv[1], float(sys.argv[2]); todo = [int(x) for x in sys.argv[3:]] or sorted(chapters.CHAPTERS)
    with mp.Pool(6) as p:
        for r in p.imap_unordered(sheet, [(n, out, step) for n in todo]): print(*r)
