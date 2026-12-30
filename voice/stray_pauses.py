"""List pauses that fall where the script has no punctuation.
stray_pauses.py raw <raw.wav> <script.md> [min seconds]   every paragraph of a raw narration
stray_pauses.py takes <kept/all.json> [min seconds]        takes rendered by rebuild.py"""
import difflib, json, re, sys
import librosa, numpy as np, soundfile as sf
from transformers import pipeline

clean = lambda w: re.sub(r"[^a-z0-9']", "", w.lower())
items = []
if sys.argv[1] == "raw":
    y, sr = sf.read(sys.argv[2], dtype="float32")
    nz = np.flatnonzero(y)
    cut = np.flatnonzero(np.diff(nz) > int(.2 * sr))
    starts, ends = np.r_[nz[0], nz[cut + 1]], np.r_[nz[cut], nz[-1]]
    paras, c, p = [], 0, 0
    for l in open(sys.argv[3], encoding="utf-8").read().splitlines():
        if l.startswith("## "): c, p = c + 1 if l[3].isdigit() else c, 0
        if l.startswith("> "): p += 1; paras.append((f"{c}:{p}", l[2:].replace('"+"', "plus").replace('"', "")))
    if len(paras) != len(starts): raise SystemExit(f"{len(starts)} segments, {len(paras)} paragraphs")
    items = [(n, t, y[a:b + 1], sr) for (n, t), a, b in zip(paras, starts, ends)]
    least = float(sys.argv[4]) if len(sys.argv) > 4 else .2
else:
    for it in json.load(open(sys.argv[2], encoding="utf-8")):
        y, sr = sf.read(it["path"], dtype="float32")
        items.append((f"{it['chapter']}:{it['para']} take {it['take']}", it["text"], y, sr))
    least = float(sys.argv[3]) if len(sys.argv) > 3 else .2

asr = pipeline("automatic-speech-recognition", "openai/whisper-small.en", device=0)
for name, text, y, sr in items:
    y16 = librosa.resample(y, orig_sr=sr, target_sr=16000)
    words = [w for w in asr({"raw": y16, "sampling_rate": 16000}, return_timestamps="word")["chunks"] if clean(w["text"])]
    script = [w for w in text.split() if clean(w)]
    pairs = {}
    for op, a1, a2, b1, b2 in difflib.SequenceMatcher(None, [clean(w["text"]) for w in words], [clean(w) for w in script], False).get_opcodes():
        if op == "equal" or a2 - a1 == b2 - b1:
            pairs.update(zip(range(a1, a2), range(b1, b2)))
    quiet = librosa.feature.rms(y=y16, frame_length=320, hop_length=160)[0] < .03 * abs(y16).max()
    edges = np.flatnonzero(np.diff(np.r_[0, quiet.astype(int), 0]))
    found = []
    for a, b in zip(edges[::2] / 100, edges[1::2] / 100):
        if b - a < least or a < .1 or b > len(y16) / 16000 - .1: continue
        nxt = next((i for i, w in enumerate(words) if (w["timestamp"][1] or 1e9) > b), None)
        j = pairs.get(nxt)
        if j is None: found.append(f"{b - a:.2f}s near '{words[nxt]['text'].strip() if nxt is not None else '?'}' (unmatched)")
        elif j and script[j - 1][-1] not in ",.?!:" and (script[j][-1] not in ",.?!:" or b - a < .3 and j > 1): found.append(f"{b - a:.2f}s: {' '.join(script[max(0, j - 2):j])} | {' '.join(script[j:j + 2])}")
    if found or len(items) < 13: print(name, "->", "; ".join(found) or "clean", flush=True)
