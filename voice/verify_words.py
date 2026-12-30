"""Transcribe the takes kept by rebuild.py and show words that differ from the script."""
import difflib, json, re, sys
import librosa, soundfile as sf
from transformers import pipeline
asr = pipeline("automatic-speech-recognition", "openai/whisper-small.en", device=0)
norm = lambda t: re.findall(r"[a-z0-9']+", t.lower())
items = json.load(open(sys.argv[1], encoding="utf-8"))
bad = 0
for it in items:
    y, sr = sf.read(it["path"], dtype="float32")
    heard = asr({"raw": librosa.resample(y, orig_sr=sr, target_sr=16000), "sampling_rate": 16000})["text"]
    a, b = norm(it["text"]), norm(heard)
    diff = [f"{' '.join(a[i1:i2])!r} -> {' '.join(b[j1:j2])!r}" for op, i1, i2, j1, j2 in difflib.SequenceMatcher(None, a, b, False).get_opcodes() if op != "equal"]
    if diff:
        bad += 1
        print(f"{it['chapter']}:{it['para']} take {it['take']}: " + "; ".join(diff), flush=True)
print(f"{len(items)} checked, {bad} with differences")
