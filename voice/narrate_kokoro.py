import re
import sys
from pathlib import Path

import numpy as np
import soundfile as sf
from kokoro_onnx import Kokoro

root, script, outdir = Path(sys.argv[1]), Path(sys.argv[2]), Path(sys.argv[3])
chapters = [int(c) for c in sys.argv[4].split(",")]
voices = sys.argv[5:]
SENTENCE_GAP, PARAGRAPH_GAP, CHAPTER_GAP = 0.6, 0.9, 1.5
STRIP_QUOTES = bool(__import__("os").environ.get("STRIP_QUOTES"))
BY_PARAGRAPH = bool(__import__("os").environ.get("BY_PARAGRAPH"))
if BY_PARAGRAPH:
    # pauses inside a paragraph come from the voice; this is the gap after a paragraph
    SENTENCE_GAP = PARAGRAPH_GAP

# chapter number -> list of paragraphs (the "> " lines)
text = script.read_text(encoding="utf-8")
parts = {}
for m in re.finditer(r"^## (\d+)\..*?(?=^## |\Z)", text, re.S | re.M):
    paras = [l[2:].strip() for l in m.group(0).splitlines() if l.startswith("> ")]
    parts[int(m.group(1))] = paras

kokoro = Kokoro(str(root / "model" / "kokoro-v1.0.onnx"), str(root / "model" / "voices-v1.0.bin"))
outdir.mkdir(parents=True, exist_ok=True)
rate = 24000


def silence(seconds):
    return np.zeros(int(rate * seconds), dtype=np.float32)


for entry in voices:
    name, _, speed = entry.partition("@")
    speed = float(speed or 0.9)
    mix = [p.partition("*") for p in name.split("+")]
    if len(mix) > 1:
        voice = sum((float(w) if w else 1 / len(mix)) * kokoro.get_voice_style(v) for v, _, w in mix)
    else:
        voice = name
    audio = []
    for ci, c in enumerate(chapters):
        if ci:
            audio.append(silence(CHAPTER_GAP - SENTENCE_GAP))
        for pi, para in enumerate(parts[c]):
            if pi:
                audio.append(silence(PARAGRAPH_GAP - SENTENCE_GAP))
            for s in [para] if BY_PARAGRAPH else re.split(r"(?<=[.!?\"])\s+(?=[A-Z\"])", para):
                if STRIP_QUOTES:
                    s = s.replace('"', "")
                samples, rate = kokoro.create(s, voice=voice, speed=speed, lang="en-us")
                audio += [samples.astype(np.float32), silence(SENTENCE_GAP)]
    data = np.concatenate(audio)
    label = name.replace("+", "_x_").replace("*0.", "")
    out = outdir / f"ch{'-'.join(map(str, chapters))}_{label}_speed{int(speed * 100)}{'_noquotes' if STRIP_QUOTES else '_quotes'}{'_para' if BY_PARAGRAPH else ''}.wav"
    sf.write(out, data, rate)
    print(f"{out.name}  {len(data) / rate:.1f}s")
