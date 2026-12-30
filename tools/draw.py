"""Draws the titles, keys, boxes and cards of the video, one folder per colour scheme (theme.json)."""
import hashlib, json, os, random
import numpy as np
from PIL import Image, ImageDraw, ImageFilter, ImageFont

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(HERE)
THEMES = json.load(open(os.path.join(HERE, "theme.json"), encoding="utf-8"))
SCHEMES = [k for k in THEMES if k != "active"]
W, H = 1920, 1080
_fonts = {}


def font(name, size):
    if (name, size) not in _fonts: _fonts[name, size] = ImageFont.truetype(f"C:/Windows/Fonts/{name}.ttf", size)
    return _fonts[name, size]


rgb = lambda h: tuple(int(h[i:i + 2], 16) for i in (1, 3, 5))
used = {}          # file name -> size, everything the current build needs


def draw(name, painter):
    """Runs painter(theme) for every scheme and saves graphics/<scheme>/<name>.png unless it is there already."""
    path = lambda s: os.path.join(ROOT, "graphics", s, name + ".png")
    if name not in used:
        for s in SCHEMES:
            if not os.path.exists(path(s)):
                os.makedirs(os.path.dirname(path(s)), exist_ok=True)
                painter(THEMES[s]).save(path(s))
        used[name] = Image.open(path(SCHEMES[0])).size
    return f"graphics/{name}.png", used[name]


def tag(*parts): return hashlib.sha1("|".join(map(str, parts)).encode()).hexdigest()[:6]
def slug(t): return "".join(ch if ch.isalnum() else "_" for ch in t.lower())[:34].strip("_")


def background():
    def p(T):
        y, x = np.mgrid[0:H, 0:W]
        t = np.clip(((x / W + y / H * .75) / 1.75 - .15) / .75, 0, 1)[..., None]
        a, b = (np.array(rgb(c), float) for c in T["bg"])
        noise = np.random.default_rng(1).uniform(-.5, .5, t.shape)
        return Image.fromarray(np.clip(a + (b - a) * t + noise, 0, 255).round().astype(np.uint8))
    return draw("background", p)


def title(head, sub):
    def p(T):
        im = Image.new("RGBA", (W, 200)); d = ImageDraw.Draw(im)
        d.text((W / 2, 66), head, T["title"], font("seguisb", 54), "mm")
        d.rounded_rectangle((W / 2 - 45, 110, W / 2 + 45, 116), 3, T["line"])
        d.text((W / 2, 158), sub, T["sub"], font("segoeui", 29), "mm")
        return im
    return draw(f"title_{slug(head)}_{tag(head, sub)}", p)


def key(label, on):
    def p(T):
        s = 2; f = font("seguisb", 40 * s)
        w = max(96 * s, int(f.getlength(label)) + 56 * s); m, h = 24 * s, 96 * s
        im = Image.new("RGBA", (w + 2 * m, h + 2 * m)); sh = Image.new("RGBA", im.size)
        ImageDraw.Draw(sh).rounded_rectangle((m, m + 8 * s, m + w, m + h + 6 * s), 20 * s, (10, 12, 30, 130))
        im.alpha_composite(sh.filter(ImageFilter.GaussianBlur(8 * s))); d = ImageDraw.Draw(im)
        d.rounded_rectangle((m, m, m + w, m + h), 20 * s, T["key_on"] if on else T["key_rim"])
        d.rounded_rectangle((m + 7 * s, m + 5 * s, m + w - 7 * s, m + h - 11 * s), 14 * s, T["key_face"])
        d.text((m + w / 2, m + h / 2 - 4 * s), label, T["key_text"], f, "mm")
        return im
    name = {"+": "plus", "-": "minus", "←": "left", "→": "right", "↓": "down", "↑": "up"}.get(label, slug(label))
    return draw(f"key_{name}{'_on' if on else ''}", p)


def plus():
    def p(T):
        im = Image.new("RGBA", (80, 80)); d = ImageDraw.Draw(im)
        for b in ((12, 34, 68, 46), (34, 12, 46, 68)): d.rounded_rectangle(b, 6, T["key_rim"])
        return im
    return draw("sign_plus", p)


def box(w, h):
    """A transparent box with a border around a w x h area (screen pixels), 6 px of air."""
    w, h = round(w), round(h)
    def p(T):
        im = Image.new("RGBA", ((w + 32) * 2, (h + 32) * 2)); sh = Image.new("RGBA", im.size)
        r = (16, 16, (w + 24) * 2, (h + 24) * 2)
        ImageDraw.Draw(sh).rounded_rectangle(r, 20, None, (20, 20, 45, 110), 10)
        im.alpha_composite(sh.filter(ImageFilter.GaussianBlur(5)))
        ImageDraw.Draw(im).rounded_rectangle(r, 20, None, T["highlight"], 9)
        return im
    return draw(f"box_{w}x{h}", p)


def chip(text):
    def p(T):
        s = 2; f = font("seguisb", 27 * s); w = int(f.getlength(text)) + 48 * s; h = 52 * s; m = 16 * s
        im = Image.new("RGBA", (w + 2 * m, h + 2 * m)); sh = Image.new("RGBA", im.size)
        ImageDraw.Draw(sh).rounded_rectangle((m, m + 5 * s, m + w, m + h + 5 * s), 14 * s, (10, 12, 30, 120))
        im.alpha_composite(sh.filter(ImageFilter.GaussianBlur(6 * s))); d = ImageDraw.Draw(im)
        d.rounded_rectangle((m, m, m + w, m + h), 14 * s, T["key_face"], T["highlight"], 3 * s)
        d.text((m + w / 2, m + h / 2 - s), text, T["key_text"], f, "mm")
        return im
    return draw(f"chip_{slug(text)}_{tag(text)}", p)


def pointer():
    def p(T):
        s = 4; im = Image.new("RGBA", (40 * s, 48 * s)); sh = Image.new("RGBA", im.size)
        pts = [(20, 24), (20, 43), (24.6, 39), (27.6, 45.6), (31, 44), (28, 37.6), (34, 37.2)]
        pts = [((x - 0) * s, (y - 0) * s) for x, y in pts]
        ImageDraw.Draw(sh).polygon([(x + 3, y + 6) for x, y in pts], (0, 0, 0, 130)); im.alpha_composite(sh.filter(ImageFilter.GaussianBlur(5)))
        d = ImageDraw.Draw(im); d.polygon(pts, "#ffffff"); d.line(pts + [pts[0], pts[1]], "#14182c", 6, "curve")
        return im
    return draw("pointer", p)      # the tip is the picture's centre


def ring():
    def p(T):
        im = Image.new("RGBA", (200, 200)); ImageDraw.Draw(im).ellipse((14, 14, 186, 186), rgb(T["highlight"]) + (50,), T["highlight"], 12)
        return im
    return draw("click_ring", p)


def card(small, head, sub):
    def p(T):
        im = Image.new("RGBA", (W, 420)); d = ImageDraw.Draw(im)
        d.text((W / 2, 62), small.upper(), T["line"], font("seguisb", 30), "mm")
        size = 88
        while font("seguisb", size).getlength(head) > 1600: size -= 4
        d.text((W / 2, 160), head, T["title"], font("seguisb", size), "mm")
        d.rounded_rectangle((W / 2 - 70, 236, W / 2 + 70, 244), 4, T["line"])
        d.text((W / 2, 306), sub, T["sub"], font("segoeui", 38), "mm")
        return im
    return draw(f"card_{slug(head)}_{tag(small, head, sub)}", p)


def decor(kind):
    """The floating template cards and keys of the Store artwork."""
    def p(T):
        dark = T["title"].lower() == "#ffffff"
        face, rim, line = ("#474f7a", "#6f77a5", "#7d86b4") if dark else ("#fff3d9", "#d99a45", "#e3bd7e")
        s = 2
        size = (190, 150) if kind == "sheet" else (84, 84)
        im = Image.new("RGBA", ((size[0] + 60) * s, (size[1] + 60) * s)); sh = Image.new("RGBA", im.size)
        r = (30 * s, 30 * s, (30 + size[0]) * s, (30 + size[1]) * s)
        ImageDraw.Draw(sh).rounded_rectangle((r[0], r[1] + 8 * s, r[2], r[3] + 8 * s), 14 * s, (10, 12, 30, 110))
        im.alpha_composite(sh.filter(ImageFilter.GaussianBlur(8 * s))); d = ImageDraw.Draw(im)
        if kind == "sheet":
            d.rounded_rectangle(r, 14 * s, face); x, y = r[0] + 20 * s, r[1] + 22 * s
            d.rounded_rectangle((x, y, x + 84 * s, y + 9 * s), 4 * s, T["line"])
            for i, w in enumerate((118, 104, 122, 78)): d.rounded_rectangle((x, y + (24 + 20 * i) * s, x + w * s, y + (31 + 20 * i) * s), 3 * s, line)
        else:
            d.rounded_rectangle(r, 18 * s, rim); d.rounded_rectangle((r[0] + 6 * s, r[1] + 5 * s, r[2] - 6 * s, r[3] - 11 * s), 13 * s, T["key_face"] if dark else face)
        return im
    return draw(f"decor_{kind}", p)


def ghost(text):
    """A tree row being dragged."""
    def p(T):
        s = 2; f = font("segoeui", 19 * s); w = int(f.getlength(text)) + 60 * s; h = 40 * s; m = 14 * s
        im = Image.new("RGBA", (w + 2 * m, h + 2 * m)); sh = Image.new("RGBA", im.size)
        ImageDraw.Draw(sh).rounded_rectangle((m, m + 4 * s, m + w, m + h + 4 * s), 8 * s, (10, 12, 30, 120))
        im.alpha_composite(sh.filter(ImageFilter.GaussianBlur(5 * s))); d = ImageDraw.Draw(im)
        d.rounded_rectangle((m, m, m + w, m + h), 8 * s, "#ffffff", T["highlight"], 2 * s)
        x, y = m + 18 * s, m + 11 * s; d.rounded_rectangle((x, y, x + 13 * s, y + 18 * s), 2 * s, None, "#333333", 2 * s)
        d.text((m + 42 * s, m + h / 2 - s), text, "#222222", f, "lm")
        return im
    return draw(f"ghost_{slug(text)}", p)


def app_icon(size=420):
    src = os.path.join(HERE, "app_icon.png")
    def p(T):
        ic = Image.open(src).convert("RGBA").resize((size, size), Image.LANCZOS); im = Image.new("RGBA", (size + 120, size + 120)); sh = Image.new("RGBA", im.size)
        sh.paste((5, 8, 25, 140), (60, 76), ic.getchannel("A")); im.alpha_composite(sh.filter(ImageFilter.GaussianBlur(20))); im.alpha_composite(ic, (60, 60))
        return im
    return draw("app_icon", p)


def window(src, crop, name):
    """A captured window with the soft shadow of the Store images; the same for every scheme."""
    m = 80; path = os.path.join(ROOT, "windows", name + ".png")
    if not os.path.exists(path) or os.path.getmtime(path) < os.path.getmtime(src):
        os.makedirs(os.path.dirname(path), exist_ok=True)
        im = Image.open(src).convert("RGB").crop(crop); sh = Image.new("RGBA", (im.width + 2 * m, im.height + 2 * m))
        ImageDraw.Draw(sh).rectangle((m, m + 14, m + im.width, m + 14 + im.height), (0, 0, 15, 150))
        sh = sh.filter(ImageFilter.GaussianBlur(28)); sh.paste(im, (m, m)); sh.save(path)
    return f"windows/{name}.png", (crop[2] - crop[0], crop[3] - crop[1])
