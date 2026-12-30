"""Cuts the finished narration into sentence files without changing a sample, and writes timings.json with word times.
cut_narration.py <finished.wav> <script.md> <audio folder>
A cut lies in the middle of the quietest stretch between two sentences, so a breath stays with the sentence it touches."""
import difflib, json, os, re, sys
import librosa, numpy as np, soundfile as sf
from transformers import pipeline

wav, script, out = sys.argv[1:4]
clean = lambda w: re.sub(r"[^a-z0-9]", "", w.lower())
y, sr = sf.read(wav, dtype="float32")
y = y if y.ndim == 1 else y.mean(1)
nz = np.flatnonzero(np.abs(y) > 1e-7)
cut = np.flatnonzero(np.diff(nz) > int(.5 * sr))
starts, ends = np.r_[nz[0], nz[cut + 1]], np.r_[nz[cut], nz[-1]] + 1
paras, c, p = [], 0, 0
for l in open(script, encoding="utf-8").read().splitlines():
    if m := re.match(r"## (\d+)\.", l): c, p = int(m[1]), 0
    if l.startswith("> "): p += 1; paras.append((c, p, l[2:]))
assert len(paras) == len(starts)
asr = pipeline("automatic-speech-recognition", "openai/whisper-small.en", device=0)
clips, joined = [], []
for (c, p, text), a, b in zip(paras, starts, ends):
    x = y[a:b]
    heard = [w for w in asr({"raw": librosa.resample(x, orig_sr=sr, target_sr=16000), "sampling_rate": 16000}, return_timestamps="word")["chunks"] if clean(w["text"])]
    words = text.replace('"+"', "plus").split()
    times = [None] * len(words)
    for op, i1, i2, j1, j2 in difflib.SequenceMatcher(None, [clean(w["text"]) for w in heard], [clean(w) for w in words], False).get_opcodes():
        for j in range(j1, j2):
            if i2 > i1: times[j] = heard[min(i1 + (j - j1) * (i2 - i1) // (j2 - j1), i2 - 1)]["timestamp"][0]
    known = [i for i, t in enumerate(times) if t is not None]
    times = list(np.interp(range(len(words)), known, [times[i] for i in known]))
    h = int(.01 * sr)
    r = np.array([np.sqrt(np.mean(x[k:k + h] ** 2)) for k in range(0, len(x) - h, h)])
    db = 20 * np.log10(r / np.abs(x).max() + 1e-9)
    def runs(level, least):
        e = np.flatnonzero(np.diff(np.r_[0, (db < level).astype(int), 0]))
        return [(i / 100, j / 100) for i, j in zip(e[::2], e[1::2]) if j - i >= least]
    quiet, faint = runs(-62, 10), runs(-56, 6)
    cuts, first, n = [(0.0, 0)], 0, 1
    for i, w in enumerate(words[:-1]):
        if not re.search(r'[.?!]"?$', w) or re.fullmatch(r"[A-Z]\.", w): continue
        near = lambda qs: [q for q in qs if q[1] > times[i] + .05 and q[0] < times[i + 1] + .45 and q[0] > cuts[-1][0] + .5]
        gap = near(quiet) or near(faint)
        if not gap: joined.append(f"{c}:{p} after '{' '.join(words[max(0, i - 2):i + 1])}'"); continue
        q = max(gap, key=lambda g: g[1] - g[0]); cuts.append(((q[0] + q[1]) / 2, i + 1))
    cuts.append((len(x) / sr, len(words)))
    pieces = []
    for n, ((t0, w0), (t1, w1)) in enumerate(zip(cuts, cuts[1:]), 1):
        s0, s1 = int(round(t0 * sr)), int(round(t1 * sr)) if w1 < len(words) else len(x)
        name = f"{c:02d}_{p:02d}_{n}.wav"
        sf.write(os.path.join(out, name), x[s0:s1], sr, subtype="PCM_24"); pieces.append(x[s0:s1])
        clips.append(dict(id=name[:-4], chapter=c, para=p, dur=round((s1 - s0) / sr, 3), text=" ".join(words[w0:w1]),
                          words=[[words[k], round(max(0.0, times[k] - t0), 2)] for k in range(w0, w1)]))
    assert np.array_equal(np.concatenate(pieces), x)
# "faint": the cut goes through a breath, so the clip has to follow the one before it without a pause
level = lambda x: 20 * np.log10(np.sqrt(np.mean(x ** 2)) + 1e-9)
for a, b in zip(clips, clips[1:]):
    if (a["chapter"], a["para"]) == (b["chapter"], b["para"]):
        u, v = (sf.read(os.path.join(out, k["id"] + ".wav"))[0] for k in (a, b))
        if max(level(u[-960:]), level(v[:960])) > -64: b["faint"] = True
json.dump(clips, open(os.path.join(out, "timings.json"), "w", encoding="utf-8"), indent=0, ensure_ascii=False)
print(len(clips), "clips; not split:", joined)
