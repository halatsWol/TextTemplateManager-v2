import sys

import librosa
import perth

detector = perth.PerthImplicitWatermarker()
for path in sys.argv[1:]:
    wav, sr = librosa.load(path, sr=None)
    print(f"{detector.get_watermark(wav, sample_rate=sr):.3f}  {path.split(chr(92))[-1]}")
