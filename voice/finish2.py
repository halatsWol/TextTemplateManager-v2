"""Narrator finishing v2.

Splits the raw narration at the inserted digital-silence gaps, trims each paragraph's own leading and
trailing silence, re-spaces the paragraphs with pauses that follow the text, then: high-pass, gentle
"voice-over mic" EQ, de-esser, light saturation, 2:1 compression, optional small room, -16 LUFS, soft ceiling.
"""
import argparse
import re

import librosa
import numpy as np
import pyloudnorm as pyln
import soundfile as sf
from scipy.signal import butter, fftconvolve, lfilter, sosfilt

ap = argparse.ArgumentParser()
ap.add_argument("raw")
ap.add_argument("script")
ap.add_argument("out")
ap.add_argument("--chapters", default="1,2,3,4,5")
ap.add_argument("--room", choices=["on", "off"], default="on")
args = ap.parse_args()

SR = 48000
rng = np.random.default_rng(7)


def db(v):
    return 10 ** (v / 20)


def peaking(x, f0, gain_db, q):
    a = db(gain_db / 2)
    w = 2 * np.pi * f0 / SR
    alpha = np.sin(w) / (2 * q)
    b = [1 + alpha * a, -2 * np.cos(w), 1 - alpha * a]
    den = [1 + alpha / a, -2 * np.cos(w), 1 - alpha / a]
    return lfilter(np.array(b) / den[0], np.array(den) / den[0], x)


def follower(env, attack_s, release_s):
    a_att, a_rel = np.exp(-1 / (attack_s * SR)), np.exp(-1 / (release_s * SR))
    out = np.empty_like(env)
    prev = 0.0
    for i, v in enumerate(env):
        coef = a_att if v > prev else a_rel
        prev = coef * prev + (1 - coef) * v
        out[i] = prev
    return out


# --- paragraphs from the script, in render order
text = open(args.script, encoding="utf-8").read()
chapters = [int(c) for c in args.chapters.split(",")]
paras = []  # (chapter, text)
for m in re.finditer(r"^## (\d+)\..*?(?=^## |\Z)", text, re.S | re.M):
    if int(m.group(1)) in chapters:
        paras += [(int(m.group(1)), l[2:].strip()) for l in m.group(0).splitlines() if l.startswith("> ")]

# --- split the raw file at runs of exact zeros (the gaps the render inserted)
x, sr = sf.read(args.raw, dtype="float32")
x = librosa.resample(x, orig_sr=sr, target_sr=SR)
zero = np.abs(x) < 1e-7
segments, start, run = [], None, 0
min_gap = int(0.5 * SR)
for i, z in enumerate(zero):
    if z:
        run += 1
        if run == min_gap and start is not None:
            segments.append(x[start: i - min_gap + 1])
            start = None
    else:
        if start is None:
            start = i
        run = 0
if start is not None:
    segments.append(x[start:])
if len(segments) != len(paras):
    raise SystemExit(f"found {len(segments)} paragraphs in the audio, script has {len(paras)}")

# --- trim each paragraph's own silence (keep 60 ms), 10 ms fades against clicks
thr = db(-50) * np.max(np.abs(x))
pad, fade = int(0.06 * SR), int(0.01 * SR)
clips = []
for s in segments:
    loud = np.nonzero(np.abs(s) > thr)[0]
    s = s[max(loud[0] - pad, 0): loud[-1] + pad]
    s[:fade] *= np.linspace(0, 1, fade)
    s[-fade:] *= np.linspace(1, 0, fade)
    clips.append(s)


def gap_after(i):
    chap, t = paras[i]
    if i + 1 < len(paras) and paras[i + 1][0] != chap:
        g = 1.6                      # new chapter: a clear break
    elif t.endswith("?"):
        g = 1.0                      # let a question land
    elif len(t.split()) <= 12:
        g = 0.65                     # short step, keep moving
    else:
        g = 0.85
    return g + rng.uniform(-0.08, 0.08)


parts = []
for i, c in enumerate(clips):
    parts.append(c)
    if i + 1 < len(clips):
        parts.append(np.zeros(int(gap_after(i) * SR), dtype=np.float32))
x = np.concatenate(parts).astype(np.float64)

# --- tone
x = sosfilt(butter(2, 80, "highpass", fs=SR, output="sos"), x)
x = peaking(x, 200, 1.5, 0.8)      # a little body, like a close voice-over mic
x = peaking(x, 7000, -1.5, 1.0)    # soften digital harshness

# de-esser: reduce only the 5-10 kHz band when it gets loud relative to the voice
x /= np.max(np.abs(x))
band = sosfilt(butter(2, [5000, 10000], "bandpass", fs=SR, output="sos"), x)
benv = follower(np.abs(band), 0.002, 0.060)
benv_db = 20 * np.log10(np.maximum(benv, 1e-9))
red_db = np.clip((benv_db + 26) * (1 / 4 - 1), -6, 0)   # 4:1 above -26 dB, at most 6 dB
x = x - band + band * db(red_db)

# light saturation: soft tanh curve, mostly dry
drive = 1.8
x = 0.8 * x + 0.2 * np.tanh(drive * x) / np.tanh(drive)

# 2:1 compression above -24 dBFS
lvl = follower(np.abs(x), 0.010, 0.150)
lvl_db = 20 * np.log10(np.maximum(lvl, 1e-9))
x = x * db(np.where(lvl_db > -24, (lvl_db + 24) * (1 / 2 - 1), 0.0))

if args.room == "on":
    n = int(0.35 * SR)
    t = np.arange(n) / SR
    ir = rng.standard_normal(n) * np.exp(-6.9 * t / 0.3)
    ir = lfilter(*butter(1, 4000, "lowpass", fs=SR), ir)
    for delay_ms, g in [(7, 0.5), (13, 0.35), (21, 0.25), (29, 0.18)]:
        ir[int(delay_ms / 1000 * SR)] += g
    ir /= np.sqrt(np.sum(ir ** 2))
    wet = fftconvolve(x, ir)[: len(x)]
    wet *= np.sqrt(np.mean(x ** 2)) / max(np.sqrt(np.mean(wet ** 2)), 1e-9)
    x = x + db(-20) * wet

meter = pyln.Meter(SR)
x = pyln.normalize.loudness(x, meter.integrated_loudness(x), -16.0)
ceiling = db(-1.5)
k = ceiling * 0.8
x = np.where(np.abs(x) > k, np.sign(x) * (k + (ceiling - k) * np.tanh((np.abs(x) - k) / (ceiling - k))), x)

sf.write(args.out, x.astype(np.float32), SR, subtype="PCM_24")
print(f"{len(clips)} paragraphs, {len(x) / SR:.1f}s, {meter.integrated_loudness(x):.1f} LUFS, peak {20 * np.log10(np.max(np.abs(x))):.1f} dBFS")
