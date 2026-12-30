"""Copies the captures the video uses into shots/ and writes shots.json (where the window sits in each picture)."""
import json, os, re, shutil, sys
HERE = os.path.dirname(os.path.abspath(__file__)); OUT = os.path.join(os.path.dirname(HERE), "shots"); SRC = sys.argv[1]
WINDOW, LOWER, TALL, TRAY, START = [128, 60, 1812, 1115], [128, 310, 1812, 1365], [128, 60, 1812, 1302], [876, 385, 2560, 1440], [0, 385, 1684, 1440]
CROPS = {"modes_after": LOWER, "modes_before": LOWER, "tray_icon": TRAY, "tray_menu": TRAY, "start_ttm": START, "set_autosave": WINDOW}
text = open(os.path.join(HERE, "chapters.py"), encoding="utf-8").read()
names = sorted(set(re.findall(r'shot\("(\w+)"', text))); os.makedirs(OUT, exist_ok=True); rects = {}
for n in names:
    src = os.path.join(SRC, n + ".png")
    if not os.path.exists(src): print("missing:", n); continue
    dst = os.path.join(OUT, n + ".png")
    if not os.path.exists(dst) or os.path.getmtime(dst) < os.path.getmtime(src): shutil.copy2(src, dst)
    rects[n] = CROPS.get(n, TALL if n.startswith("web") else WINDOW)
json.dump(rects, open(os.path.join(OUT, "shots.json"), "w"), indent=1); print(len(rects), "shots")
