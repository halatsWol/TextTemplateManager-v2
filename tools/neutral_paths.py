"""Shows a neutral user name in the paths of the screenshots (the captures come from a test PC). Run after shots.py: python neutral_paths.py"""
import os, sys
import numpy as np
from PIL import Image, ImageDraw, ImageFont
S = os.path.join(os.path.dirname(os.path.dirname(os.path.abspath(__file__))), "shots"); OLD, NEW = "adskadmin", "Alex"
SIZE, OPSZ = 17.5, 12
FONT = ImageFont.truetype("C:/Windows/Fonts/SegUIVar.ttf", SIZE, layout_engine=1)
SYNC = (1068, 370, 1503, 402, r"C:\Users\{}\Documents\Shared\Team.ttmdata")
# window coordinates: the area the text may use
SPOTS = {**{n: SYNC for n in ("sync_row", "sync_save", "sync_prefix", "sync_sep", "sync_suffix")},
         "link_ask": (540, 472, 1000, 502, r"C:\Users\{}\Documents\Shared\Team.ttmdata"),
         "set_backups": (448, 256, 958, 288, r"C:\Users\{}\Documents\TextTemplateManager\Backups"), "set_backups2": (448, 78, 958, 110, r"C:\Users\{}\Documents\TextTemplateManager\Backups"),
         "link_file": (825, 258, 1220, 284, None)}


def text(size, bg, fg, s, x, y):
    k = 1; im = Image.new("L", size, 0); ImageDraw.Draw(im).text((x, y), s, 255, FONT, "ls")
    a = np.asarray(im)[..., None] / 255.; return bg * (1 - a) + fg * a


def fit(area, s):
    """Finds baseline and colour that reproduce the picture's own text; returns them with the remaining difference."""
    bg = np.median(area.reshape(-1, 3), 0); fg = area.reshape(-1, 3)[area.sum(2).argmin()]; best = None
    for y in np.arange(16, 25, 1.0):
        for x in np.arange(0, 13, .25):
            d = np.abs(text((area.shape[1], area.shape[0]), bg, fg, s, x, y) - area).mean()
            if best is None or d < best[0]: best = (d, x, y)
    return bg, fg, best


if __name__ == "__main__":
    FONT.set_variation_by_axes([400, OPSZ])
    for n, (l, t, r, b, s) in SPOTS.items():
        p = os.path.join(S, n + ".png"); im = Image.open(p).convert("RGB"); box = (l + 128, t + 60, r + 128, b + 60); a = np.asarray(im.crop(box)).astype(float)
        if s:
            bg, fg, (d, x, y) = fit(a, s.format(OLD)); blank = np.abs(a - bg).mean(); print(f"{n}: left over {d:.2f} of {blank:.2f} at {x},{y}")
            new = text((r - l, b - t), bg, fg, s.format(NEW), x, y)
        else:      # address bar: move the rest to the left
            bg = np.median(a.reshape(-1, 3), 0); fg = a.reshape(-1, 3)[a.sum(2).argmin()]; cut = 912 - l; shift = round(FONT.getlength(OLD) - FONT.getlength(NEW))
            new = np.tile(bg, (b - t, r - l, 1)); new[:, cut - shift:(r - l) - shift] = a[:, cut:]
            new = np.minimum(new, text((r - l, b - t), bg, fg, NEW, 3, 19))
        im.paste(Image.fromarray(new.round().clip(0, 255).astype(np.uint8)), box[:2])
        if "-try" in sys.argv: im.crop((box[0] - 20, box[1] - 4, box[0] + 560, box[3] + 4)).save(os.path.join(sys.argv[-1], "n_" + n + ".png"))
        else: im.save(p)
