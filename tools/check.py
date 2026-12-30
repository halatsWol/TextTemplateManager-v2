"""Compares an exported video with the timeline: python check.py <video> <sheet folder> [step] [chapter ...]   (chapters that are in the video, default all)"""
import os, subprocess, sys
import numpy as np
from PIL import Image, ImageDraw, ImageFont
import chapters, preview
FF = r"C:\Program Files\Topaz Labs LLC\Topaz Video AI\ffmpeg.exe"


def one(a):
    n, start, video, out, step = a; c = chapters.CHAPTERS[n][1](); q, end = c.build(); ts = np.arange(step / 2, end, step)
    raw = subprocess.run([FF, "-v", "error", "-ss", f"{start:.3f}", "-t", f"{end:.3f}", "-i", video, "-vf", f"fps=30,select='not(mod(n-{round(step * 15)}\\,{round(step * 30)}))',scale=960:540:flags=area", "-vsync", "0", "-f", "rawvideo", "-pix_fmt", "rgb24", "-"], capture_output=True).stdout
    real = np.frombuffer(raw, np.uint8).reshape(-1, 540, 960, 3); f = ImageFont.truetype("C:/Windows/Fonts/segoeui.ttf", 17); bad = []
    k = min(len(real), len(ts)); im = Image.new("RGB", (4 * 500, -(-k // 4) * 306), "white"); d = ImageDraw.Draw(im)
    for i in range(k):
        t = round(step * 15) / 30 + i * step; p = np.asarray(preview.frame(q, t)).astype(int); mean = lambda a: a.reshape(27, 20, 48, 20, 3).mean((1, 3))
        blocks = np.abs(mean(p) - mean(real[i].astype(int))).mean(2).max(); moving = any(m - .1 < t < m + e + .3 for m, e, _ in c.moves)
        x, y = i % 4 * 500, i // 4 * 306; im.paste(Image.fromarray(real[i]).resize((494, 278), Image.LANCZOS), (x, y)); d.text((x + 4, y + 279), f"{t:.1f}  max diff {blocks:.0f}{'  moving' if moving else ''}", "red" if blocks > 16 and not moving else "black", f)
        if blocks > 16 and not moving: bad.append(f"{t:.1f}s:{blocks:.0f}")
    im.save(os.path.join(out, f"c{n:02d}.png")); return n, k, len(ts), bad


if __name__ == "__main__":
    import multiprocessing as mp
    video, out = sys.argv[1:3]; step = float(sys.argv[3]) if len(sys.argv) > 3 else 1.0; todo = [int(x) for x in sys.argv[4:]] or sorted(chapters.CHAPTERS); t = 0; jobs = []
    for n in todo: jobs.append((n, t, video, out, step)); t += chapters.CHAPTERS[n][1]().build()[1]
    with mp.Pool(6) as p:
        for n, k, w, bad in p.imap(one, jobs): print(f"chapter {n}: {k}/{w} frames, differing: {bad or 'none'}")
