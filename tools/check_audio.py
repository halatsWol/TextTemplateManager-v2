"""Finds every narration sentence in an exported video and reports how far it sits from its planned time. python check_audio.py <video>"""
import os, subprocess, sys, wave
import numpy as np
import chapters, engine
from check import FF
from draw import ROOT
R = 12000


def load(f): return np.frombuffer(subprocess.run([FF, "-v", "error", "-i", f, "-ac", "1", "-ar", str(R), "-f", "s16le", "-"], capture_output=True).stdout, np.int16).astype(float)


if __name__ == "__main__":
    a = load(sys.argv[1]); t = 0; worst = 0; low = []; n = 0; mask = np.zeros(len(a), bool)
    for k in sorted(chapters.CHAPTERS):
        c = chapters.CHAPTERS[k][1]()
        for cid, s in c.audio:
            w = load(os.path.join(ROOT, "audio", engine.CLIPS[cid].get("file", cid) + ".wav")); i = round((t + s) * R); m = R // 5; seg = a[max(i - m, 0):i + len(w) + m]
            size = 1 << (len(seg) + len(w)).bit_length(); x = np.fft.irfft(np.fft.rfft(seg, size) * np.conj(np.fft.rfft(w, size)))[:max(len(seg) - len(w) + 1, 1)]
            j = x.argmax(); part = seg[j:j + len(w)]; r = (part @ w[:len(part)]) / np.sqrt((part @ part) * (w @ w) + 1e-9); off = (j - min(m, i)) / R; n += 1; worst = max(worst, abs(off)); mask[i:i + len(w)] = True
            if r < .97 or abs(off) > .03: low.append((cid, round(r, 3), round(off, 3)))
        t += c.build()[1]
    print(f"{n} sentences, largest offset {worst * 1000:.0f} ms, problems: {low or 'none'}; peak {np.abs(a).max() / 32768:.2f}; loudest between sentences {np.abs(a[~mask]).max() / 32768:.4f}; length {len(a) / R:.2f} s of {t:.2f}")
