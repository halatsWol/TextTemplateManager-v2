"""Facts about each cached take of a text: length, sounds, silences with word times, ending."""
import glob,hashlib,json,os,re,sys
import librosa,numpy as np,soundfile as sf,torch
from transformers import Wav2Vec2ForCTC,pipeline
path=glob.glob("hf/hub/models--facebook--wav2vec2-lv-60-espeak-cv-ft/snapshots/*")[0]
vocab={v:k for k,v in json.load(open(path+"/vocab.json",encoding="utf-8")).items()}
m=Wav2Vec2ForCTC.from_pretrained(path).eval().cuda(); asr=pipeline("automatic-speech-recognition","openai/whisper-small.en",device=0)
for text in sys.argv[1:]:
    print("\n##",text); h=hashlib.sha1(text.encode()).hexdigest()[:12]
    for f in sorted(glob.glob(f"takes/{h}_*.wav")):
        y,sr=sf.read(f,dtype="float32"); y=librosa.resample(y,orig_sr=sr,target_sr=16000)
        w=asr({"raw":y.copy(),"sampling_rate":16000},return_timestamps="word")["chunks"]
        x=torch.from_numpy((y-y.mean())/(y.std()+1e-7)).cuda()[None]
        with torch.no_grad(): ids=m(x).logits[0].argmax(-1).tolist()
        ph=[vocab[i] for k,i in enumerate(ids) if (k==0 or ids[k-1]!=i) and not vocab[i].startswith("<")]
        r=librosa.feature.rms(y=y,frame_length=320,hop_length=160)[0]; q=r<.03*abs(y).max(); runs=[];s=None
        for k,v in enumerate(list(q)+[False]):
            if v and s is None:s=k
            if not v and s is not None:
                if k-s>=7:runs.append(f"{s/100:.2f}-{k/100:.2f}")
                s=None
        print(f[-6:-4],f"{len(y)/16000:.1f}s"," ".join(f"{c['text'].strip()}@{c['timestamp'][0]:.2f}" for c in w)); print("    silences",runs); print("    "," ".join(ph))
