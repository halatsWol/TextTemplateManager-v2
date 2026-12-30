"""Show the sounds actually spoken in takes: sounds.py <takes.json> ... [--tail seconds]"""
import argparse, glob, json, os
import librosa, soundfile as sf, torch
from transformers import Wav2Vec2ForCTC
ap = argparse.ArgumentParser()
ap.add_argument("lists", nargs="+")
ap.add_argument("--tail", type=float, default=0)
args = ap.parse_args()
path = glob.glob(os.path.join(os.environ["HF_HOME"], "hub/models--facebook--wav2vec2-lv-60-espeak-cv-ft/snapshots/*"))[0]
vocab = {v: k for k, v in json.load(open(os.path.join(path, "vocab.json"), encoding="utf-8")).items()}
model = Wav2Vec2ForCTC.from_pretrained(path).eval().cuda()
for name in args.lists:
    for it in json.load(open(name, encoding="utf-8")):
        y, sr = sf.read(it["path"], dtype="float32")
        y = librosa.resample(y, orig_sr=sr, target_sr=16000)
        if args.tail: y = y[-int(args.tail * 16000):]
        x = torch.from_numpy((y - y.mean()) / (y.std() + 1e-7)).cuda()[None]
        with torch.no_grad(): ids = model(x).logits[0].argmax(-1).tolist()
        out = [vocab[i] for k, i in enumerate(ids) if (k == 0 or ids[k - 1] != i) and not vocab[i].startswith("<")]
        print(os.path.basename(name), "take", it["take"], " ".join(out), flush=True)
