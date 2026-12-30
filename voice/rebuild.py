"""Rebuild a raw narration after script changes: keep the audio of unchanged paragraphs, render the rest.

Paragraphs are matched by their text against the script the old raw file was rendered from. Changed and
new paragraphs, and any listed with --redo, are rendered in several takes; the kept take has a normal
speaking rate, no long pause inside, and the most falling ending.

Takes are kept in --cache. --shard 1/2 and 2/2 only render, so two runs can share the work; a run without
--shard renders what is still missing and writes the file. --pick chapter:para:take chooses a take by hand.
"""
import argparse
import hashlib
import json
import os
import re

import librosa
import numpy as np
import soundfile as sf
import torch
from chatterbox.tts import ChatterboxTTS

ap = argparse.ArgumentParser()
ap.add_argument("old_script")
ap.add_argument("old_raw")
ap.add_argument("new_script")
ap.add_argument("raw_out")
ap.add_argument("ref")
ap.add_argument("--chapters", default="1,2,3,4,5,6,7,8,9,10,11,12")
ap.add_argument("--redo", default="", help="chapter:para pairs (1-based) to render again, comma-separated")
ap.add_argument("--takes", type=int, default=6)
ap.add_argument("--cache", default="takes")
ap.add_argument("--shard", default="")
ap.add_argument("--pick", default="")
ap.add_argument("--say", default="", help="JSON file: narration text -> spelling for the voice only")
args = ap.parse_args()

SETTINGS = dict(temperature=0.85, cfg_weight=0.4, exaggeration=0.55, min_p=0.05, top_p=0.95, repetition_penalty=1.2)
PARAGRAPH_GAP, CHAPTER_GAP = 0.9, 1.5
chapters = [int(x) for x in args.chapters.split(",")]


def paragraphs(path):
    text = open(path, encoding="utf-8").read()
    order = []
    for m in re.finditer(r"^## (\d+)\..*?(?=^## |\Z)", text, re.S | re.M):
        c = int(m.group(1))
        if c in chapters:
            order += [(c, l[2:].strip()) for l in m.group(0).splitlines() if l.startswith("> ")]
    return order


def split_raw(path, count):
    x, xsr = sf.read(path, dtype="float32")
    zero = np.abs(x) < 1e-7
    pieces, start, run, min_gap = [], None, 0, int(0.5 * xsr)
    for i, z in enumerate(zero):
        if z:
            run += 1
            if run == min_gap and start is not None:
                pieces.append(x[start:i - min_gap + 1])
                start = None
        else:
            if start is None:
                start = i
            run = 0
    if start is not None:
        pieces.append(x[start:])
    if len(pieces) != count:
        raise SystemExit(f"found {len(pieces)} paragraphs in {path}, its script has {count}")
    return pieces, xsr


old = paragraphs(args.old_script)
new = paragraphs(args.new_script)
old_audio, sr = split_raw(args.old_raw, len(old))
reuse = {}
for (_, t), a in zip(old, old_audio):
    reuse.setdefault(t, a)

redo = set()
for pair in filter(None, args.redo.split(",")):
    c, p = (int(v) for v in pair.split(":"))
    redo.add([i for i, (ch, _) in enumerate(new) if ch == c][p - 1])

todo = [i for i, (_, t) in enumerate(new) if t not in reuse or i in redo]
print(f"{len(new)} paragraphs, {len(new) - len(todo)} kept, {len(todo)} to render", flush=True)

os.makedirs(args.cache, exist_ok=True)


say = json.load(open(args.say, encoding="utf-8")) if args.say else {}


def spoken_text(para):
    text = para.replace('"+"', "plus").replace('"', "")
    return say.get(text, text)


def take_path(para, n):
    return os.path.join(args.cache, f"{hashlib.sha1(spoken_text(para).encode()).hexdigest()[:12]}_{n}.wav")


mine = todo
if args.shard:
    k, n = (int(v) for v in args.shard.split("/"))
    mine = sorted(todo, key=lambda i: -len(new[i][1]))[k - 1::n]
missing = [(i, n) for i in mine for n in range(1, args.takes + 1) if not os.path.exists(take_path(new[i][1], n))]

model = None
if missing:
    model = ChatterboxTTS.from_pretrained(device="cuda")

    class NoWatermark:
        def apply_watermark(self, wav, sample_rate):
            return wav

    if not hasattr(getattr(model, "watermarker", None), "apply_watermark"):
        raise SystemExit("chatterbox: watermarker not where expected, check the installed version")
    model.watermarker = NoWatermark()
    model.prepare_conditionals(args.ref, exaggeration=SETTINGS["exaggeration"])
    assert model.sr == sr

for done, (i, n) in enumerate(missing, 1):
    torch.manual_seed(99 + n)
    y = model.generate(spoken_text(new[i][1]), **SETTINGS).cpu().squeeze().numpy().astype(np.float32)
    path = take_path(new[i][1], n)
    sf.write(path + ".part", y, sr, format="WAV", subtype="FLOAT")
    os.replace(path + ".part", path)
    print(f"rendered {done}/{len(missing)}", flush=True)
if args.shard:
    raise SystemExit(0)


def ending_slope(y):
    loud = np.nonzero(np.abs(y) > 0.02 * np.max(np.abs(y)))[0]
    y = y[: loud[-1]]
    f0, voiced, _ = librosa.pyin(y[-int(0.7 * sr):], fmin=80, fmax=400, sr=sr, frame_length=1024)
    f0 = f0[voiced]
    if len(f0) < 6:
        return 0.0
    st = 12 * np.log2(f0 / f0[0])
    k = max(len(st) // 3, 2)
    return float(np.median(st[-k:]) - np.median(st[:k]))


def longest_pause(y):
    """Longest stretch inside the speech quieter than -40 dB below the peak, in seconds."""
    hop = int(0.02 * sr)
    rms = np.sqrt(np.convolve(y ** 2, np.ones(hop) / hop, mode="valid")[::hop])
    quiet = rms < np.max(rms) * 10 ** (-40 / 20)
    voiced = np.nonzero(~quiet)[0]
    quiet = quiet[voiced[0]:voiced[-1]]
    best = run = 0
    for q in quiet:
        run = run + 1 if q else 0
        best = max(best, run)
    return best * hop / sr


picks = {}
for item in filter(None, args.pick.split(",")):
    c, p, n = (int(v) for v in item.split(":"))
    picks[[i for i, (ch, _) in enumerate(new) if ch == c][p - 1]] = n

audio, report = {}, []
for i in todo:
    c, para = new[i]
    p = sum(1 for ch, _ in new[:i] if ch == c) + 1
    spoken = spoken_text(para)
    print(f"\n{c}:{p} {spoken}", flush=True)
    takes = []
    for n in range(1, args.takes + 1):
        y, _ = sf.read(take_path(para, n), dtype="float32")
        rate = len(spoken.split()) / (len(y) / sr)
        slope, pause = ending_slope(y), longest_pause(y)
        ok = 1.8 <= rate <= 3.3
        score = slope + 10 * max(0.0, pause - 0.45)
        print(f"  take {n}: {len(y) / sr:.1f}s {rate:.2f} words/s, ending {slope:+.1f} st, longest pause {pause:.2f}s{'' if ok else ' (rate off)'}", flush=True)
        takes.append((not ok, score, n, y))
    best = min(takes, key=lambda t: (t[0], t[1]))
    if i in picks:
        best = takes[picks[i] - 1]
    audio[i] = best[3]
    print(f"  kept take {best[2]}", flush=True)
    report.append(dict(chapter=c, para=p, text=spoken, take=best[2], path=take_path(para, best[2])))
json.dump(report, open(os.path.join(args.cache, "kept.json"), "w", encoding="utf-8"), indent=1)

out = []
for i, (c, t) in enumerate(new):
    if out:
        gap = CHAPTER_GAP if c != new[i - 1][0] else PARAGRAPH_GAP
        out.append(np.zeros(int(gap * sr), np.float32))
    out.append(audio[i] if i in audio else reuse[t])
sf.write(args.raw_out, np.concatenate(out), sr)
print(f"\nwrote {args.raw_out}")
