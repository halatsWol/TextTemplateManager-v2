import re
import sys
from pathlib import Path

import torch
import torchaudio
from chatterbox.tts import ChatterboxTTS

script, out, ref = Path(sys.argv[1]), Path(sys.argv[2]), sys.argv[3]
chapters = [int(c) for c in sys.argv[4].split(",")]
SETTINGS = dict(temperature=0.85, cfg_weight=0.4, exaggeration=0.55, min_p=0.05, top_p=0.95, repetition_penalty=1.2)
PARAGRAPH_GAP, CHAPTER_GAP = 0.9, 1.5

text = script.read_text(encoding="utf-8")
parts = {}
for m in re.finditer(r"^## (\d+)\..*?(?=^## |\Z)", text, re.S | re.M):
    parts[int(m.group(1))] = [l[2:].strip() for l in m.group(0).splitlines() if l.startswith("> ")]

model = ChatterboxTTS.from_pretrained(device="cuda")


class NoWatermark:
    def apply_watermark(self, wav, sample_rate):
        return wav


# generate() runs self.watermarker over every clip; stop if a new version moved that
if not hasattr(getattr(model, "watermarker", None), "apply_watermark"):
    raise SystemExit("chatterbox: watermarker not where expected, check the installed version")
model.watermarker = NoWatermark()
model.prepare_conditionals(ref, exaggeration=SETTINGS["exaggeration"])
sr = model.sr


def silence(s):
    return torch.zeros(1, int(sr * s))


torch.manual_seed(1)
audio = []
for ci, c in enumerate(chapters):
    if ci:
        audio.append(silence(CHAPTER_GAP - PARAGRAPH_GAP))
    for para in parts[c]:
        # quotes mark UI names for readers; spoken, they make the model set the word apart with pauses
        spoken = para.replace('"+"', "plus").replace('"', "")
        words = len(spoken.split())
        # a take far too fast or slow for its words usually dropped, rushed or repeated something: try again
        takes = []
        for attempt in range(3):
            wav = model.generate(spoken, **SETTINGS).cpu()
            rate = words / (wav.shape[1] / sr)
            takes.append((abs(rate - 2.6), rate, wav))
            if 1.8 <= rate <= 3.3:
                break
        _, rate, wav = min(takes, key=lambda t: t[0])
        flag = "  <-- check" if not 1.8 <= rate <= 3.3 else ""
        print(f"ch{c} {wav.shape[1] / sr:5.1f}s {rate:.2f} words/s, {len(takes)} take(s){flag}", flush=True)
        audio += [wav, silence(PARAGRAPH_GAP)]
data = torch.cat(audio, dim=1)
torchaudio.save(str(out), data, sr)
print(f"{out.name}  {data.shape[1] / sr:.1f}s", flush=True)
