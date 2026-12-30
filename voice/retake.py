"""Re-render one paragraph of the script and splice it into a raw narration.

Renders several takes, measures the pitch over the last ~0.5 s of speech and keeps the take whose
ending falls most (a statement, not a question), among takes with a normal speaking rate.
"""
import argparse
import re

import librosa
import numpy as np
import soundfile as sf
import torch
from chatterbox.tts import ChatterboxTTS

ap = argparse.ArgumentParser()
ap.add_argument("script")
ap.add_argument("raw_in")
ap.add_argument("raw_out")
ap.add_argument("ref")
ap.add_argument("--chapter", type=int, required=True)
ap.add_argument("--para", type=int, required=True, help="1-based paragraph within the chapter")
ap.add_argument("--chapters", default="1,2,3,4,5,6,7,8,9,10,11,12")
ap.add_argument("--takes", type=int, default=6)
args = ap.parse_args()

SETTINGS = dict(temperature=0.85, cfg_weight=0.4, exaggeration=0.55, min_p=0.05, top_p=0.95, repetition_penalty=1.2)

text = open(args.script, encoding="utf-8").read()
order = []
for m in re.finditer(r"^## (\d+)\..*?(?=^## |\Z)", text, re.S | re.M):
    c = int(m.group(1))
    if c in [int(x) for x in args.chapters.split(",")]:
        order += [(c, l[2:].strip()) for l in m.group(0).splitlines() if l.startswith("> ")]
targets = [i for i, (c, _) in enumerate(order) if c == args.chapter]
index = targets[args.para - 1]
para = order[index][1]
spoken = para.replace('"+"', "plus").replace('"', "")
print(f"paragraph {index + 1}/{len(order)}: {spoken}")

model = ChatterboxTTS.from_pretrained(device="cuda")


class NoWatermark:
    def apply_watermark(self, wav, sample_rate):
        return wav


if not hasattr(getattr(model, "watermarker", None), "apply_watermark"):
    raise SystemExit("chatterbox: watermarker not where expected, check the installed version")
model.watermarker = NoWatermark()
model.prepare_conditionals(args.ref, exaggeration=SETTINGS["exaggeration"])
sr = model.sr


def ending_slope(wav):
    """Pitch change in semitones over the last 0.5 s of voiced speech (negative = falling)."""
    y = wav.squeeze().numpy()
    loud = np.nonzero(np.abs(y) > 0.02 * np.max(np.abs(y)))[0]
    y = y[: loud[-1]]
    tail = y[-int(0.7 * sr):]
    f0, voiced, _ = librosa.pyin(tail, fmin=80, fmax=400, sr=sr, frame_length=1024)
    f0 = f0[voiced]
    if len(f0) < 6:
        return 0.0
    st = 12 * np.log2(f0 / f0[0])
    k = max(len(st) // 3, 2)
    return float(np.median(st[-k:]) - np.median(st[:k]))


takes = []
for seed in range(args.takes):
    torch.manual_seed(100 + seed)
    wav = model.generate(spoken, **SETTINGS).cpu()
    rate = len(spoken.split()) / (wav.shape[1] / sr)
    slope = ending_slope(wav)
    ok = 1.8 <= rate <= 3.3
    print(f"take {seed + 1}: {wav.shape[1] / sr:.1f}s {rate:.2f} words/s, ending {slope:+.1f} semitones{'' if ok else ' (rate off)'}", flush=True)
    takes.append((not ok, slope, wav))
_, slope, best = min(takes, key=lambda t: (t[0], t[1]))
print(f"kept the take ending {slope:+.1f} semitones")

# splice: split the raw file at the render's inserted zero gaps, replace one segment, keep every gap as it was
x, xsr = sf.read(args.raw_in, dtype="float32")
assert xsr == sr
zero = np.abs(x) < 1e-7
pieces, start, run, min_gap = [], None, 0, int(0.5 * sr)
for i, z in enumerate(zero):
    if z:
        run += 1
        if run == min_gap and start is not None:
            pieces.append((start, i - min_gap + 1))
            start = None
    else:
        if start is None:
            start = i
        run = 0
if start is not None:
    pieces.append((start, len(x)))
if len(pieces) != len(order):
    raise SystemExit(f"found {len(pieces)} paragraphs in the audio, script has {len(order)}")
s, e = pieces[index]
y = np.concatenate([x[:s], best.squeeze().numpy().astype(np.float32), x[e:]])
sf.write(args.raw_out, y, sr)
print(f"replaced paragraph {index + 1}, {args.raw_out.split(chr(92))[-1]}")
