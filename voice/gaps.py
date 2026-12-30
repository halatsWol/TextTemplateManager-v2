"""Show the silence before each word around a phrase: gaps.py "copy as for" take.wav ..."""
import re, sys
import librosa, soundfile as sf
from transformers import pipeline
asr = pipeline("automatic-speech-recognition", "openai/whisper-small.en", device=0)
phrase = sys.argv[1].split()
for path in sys.argv[2:]:
    y, sr = sf.read(path, dtype="float32")
    y16 = librosa.resample(y, orig_sr=sr, target_sr=16000)
    words = asr({"raw": y16, "sampling_rate": 16000}, return_timestamps="word")["chunks"]
    norm = [re.sub(r"[^a-z0-9']", "", w["text"].lower()) for w in words]
    at = [i for i in range(len(norm)) if norm[i:i + len(phrase)] == phrase]
    if not at:
        print(path[-6:], "phrase not heard:", " ".join(norm[-12:]))
        continue
    i = at[-1]
    start, end = words[i]["timestamp"][0], words[i + len(phrase) - 1]["timestamp"][1]
    seg = y16[int(max(0, start - .1) * 16000):int((end + .1) * 16000)]
    rms = librosa.feature.rms(y=seg, frame_length=320, hop_length=160)[0]
    quiet, runs, s = rms < 0.03 * abs(y16).max(), [], None
    for k, q in enumerate(list(quiet) + [False]):
        if q and s is None: s = k
        if not q and s is not None:
            if k - s >= 6: runs.append(f"{start - .1 + s / 100:.2f}-{start - .1 + k / 100:.2f}")
            s = None
    print(path[-6:], " ".join(f"{norm[j]}@{words[j]['timestamp'][0]:.2f}-{words[j]['timestamp'][1]:.2f}" for j in range(i, i + len(phrase))), "| silences", runs)
