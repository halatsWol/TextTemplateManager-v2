"""The script of the video: what is on screen while each sentence is spoken.

Rectangles are x, y, width, height in pixels of the captured window (shots.json holds where that window sits in the capture).
Run: python chapters.py   then: node build.mjs "..\\TextTemplateManager tutorial.prproj"
"""
import draw
from engine import Chapter, SHOTS_FILE, W, H, write

row = lambda i, n=1: (6, 206 + 40 * i, 364, 35 + 40 * (n - 1))          # row i of the template tree
nav = lambda i: (8, 151 + 50 * i, 398, 38)                              # Settings: General, Paste profiles, Integrations, Sync, ...
TREE, EDITOR = (1, 203, 374, 370), (424, 96, 1236, 672)
QP = (570, 260, 994, 713)
QP_SEARCH, QP_FILTER, QP_PREVIEW, QP_BAR = (584, 311, 256, 40), (844, 311, 40, 40), (934, 378, 616, 232), (915, 644, 648, 64)
qrow = lambda i, n=1: (922, 772 + 39 * i, 630, 36 + 39 * (n - 1))       # row i of Quick Paste's shortcut list
mid = lambda r: (r[0] + r[2] / 2, r[1] + r[3] / 2)
QPZ = (540, 240, 1054, 760)                                               # close-ups
TABS, PROFILES, SYNC, EXT = (424, 90, 1236, 380), (440, 380, 1190, 640), (430, 100, 1210, 340), (560, 80, 570, 680)
TRAYZ = (1180, 700, 500, 355)
TTM = (40, 290, 400, 62)
SAVE = (1533, 44, 84, 36)
CHAPTERS = {}


def chapter(n, title):
    def add(f): CHAPTERS[n] = (title, f); return f
    return add


def words(c, items, y=540, scale=80, end=None):
    """Large words in a row, each at its time."""
    sizes = [draw.chip(t)[1][0] * scale / 100 for t, _ in items]; x = (W - sum(sizes) - 30 * (len(items) - 1)) / 2
    for (t, at), w in zip(items, sizes):
        c.image(draw.chip(t)[0], at, end, x + w / 2, y, scale, group="chip", fade=.2); x += w + 30


@chapter(1, "Introduction")
def intro():
    c = Chapter(1, "01 Introduction", "", "", card=None)
    c.image(draw.app_icon()[0], 0, 3.2, W / 2, 380, 62, group="card", grow=66)
    c.image(draw.card("Tutorial", "TextTemplateManager", "Your text templates, one shortcut away")[0], .3, 3.2, W / 2, 780, 88, grow=91)
    c.wait(3.2)
    a = c.say("01_01_1")
    words(c, [("Replies", a.at("replies")), ("Signatures", a.at("signatures")), ("Snippets", a.at("snippets"))], 540, 110, a.end + .3)
    c.decor(0, a.end + .5); c.wait(.3)
    b = c.say("01_01_2", .1); c.shot("main_thanks", b.start - .2); c.title("All your templates in one place", "Sorted into folders, with formatting", b.start - .1)
    c.box(row(0, 9), b.at("one") - .2, b.end + .1)
    k = c.say("01_01_3"); c.title("Pasted with a single keystroke", "Into any app, formatting included", k.start)
    c.shot("mail_empty", k.start, .2); c.shot("qp_open", k.at("single") - .1, .2)
    c.keys(["T"], [k.at("keystroke") - .25], k.at("keystroke"), k.end - .6)
    c.shot("mail_thanks", k.at("pastes"), .2); c.box((14, 262, 780, 134), k.at("formatting") - .3, k.end + .3)
    d = c.say("01_01_4", .5); c.shot("main_thanks", d.start - .1); c.title("What you'll learn", "Everything you need for daily work", d.start)
    c.wait(.9); return c


@chapter(2, "Install and start")
def install():
    c = Chapter(2, "02 Install and start", "Install and start", "From the Microsoft Store to the first window")
    a = c.say("02_01_1"); c.shot("store", a.start - .2); c.title("Get it from the Microsoft Store", "Free, and installed for your account only", a.start - .1)
    b = c.say("02_01_2"); c.shot("store_search", b.start - .1); c.box((478, 143, 742, 52), b.at("store") - .1, b.at("click") - .05)
    c.shot("store", b.at("click") - .1, .2); g = (239, 479, 201, 38)
    c.box(g, b.at("click") + .15, b.end + 1.9, "Get", "bottom"); c.click(*mid(g), b.at("get") + .1)
    c.say("02_01_3"); c.wait(.3)
    s = c.say("02_02_1"); c.shot("start_ttm", s.start - .1, .25, (0, 60, 1000, 800)); c.title("Start it", "Open the Start menu and type ttm", s.start)
    c.keys(["T", "T", "M"], [s.at("t"), s.at("t", 2), s.at("m")], s.end, s.end + .4, combo=False)
    c.box(TTM, s.at("m") + .45, s.end + 1.2); c.keys(["Enter"], [s.end + .5], s.end + .75, s.end + 1.2); c.wait(1.3)
    f = c.say("02_03_1"); c.shot("first1", f.start - .1, .25, "home"); c.title("The first start", "Bring your templates along, or begin fresh", f.start)
    z = c.zoom((506, 349, 675, 395), f.start + .2, fill=.6)
    c.box((526, 462, 606, 64), f.at("offers") - .2, f.end + .1)
    g = c.say("02_03_2"); c.box((526, 531, 632, 36), g.at("restore") - .4, g.end + .1)
    h = c.say("02_03_3"); c.shot("first2", h.at("start") - .1, .15); c.box((526, 576, 150, 36), h.at("start") - .1, h.end); c.click(545, 594, h.at("fresh"), stay=.6)
    c.wait(.1); c.home(c.t); c.wait(.7)
    t = c.say("02_04_1", .1); c.shot("touroffer", t.start - .05); c.title("The guided tour", "Now, or any time later from the Help menu", t.start)
    c.box((545, 614, 192, 42), t.at("offers"), t.end + .2)
    u = c.say("02_04_2"); c.shot("help_empty", u.at("start") - .5); c.box((74, 129, 195, 35), u.at("any") - .2, u.end + .3, "Help > Start guided tour", "right")
    c.wait(.8); return c


@chapter(3, "The main window")
def main_window():
    c = Chapter(3, "03 The main window", "The main window", "Folders on the left, the editor on the right")
    a = c.say("03_01_1"); c.shot("main_thanks", a.start - .2); c.title("Your templates", "Sorted into folders", a.start - .1)
    c.box(row(0, 9), a.at("templates") - .3, a.end + .2)
    b = c.say("03_01_2"); c.box((14, 155, 350, 40), b.at("search") - .2, b.at("small") - .1, "Search", "right")
    c.box((12, 107, 157, 38), b.at("small"), b.end + .2, "Add, delete", "right")
    d = c.say("03_02_1"); c.title("The editor", "It shows the template you selected", d.start); c.box(EDITOR, d.at("editor") - .2, d.end + .3)
    e = c.say("03_03_1"); c.title("Drag and drop", "Move templates and folders like files", e.start)
    src, dst = (100, 543), (150, 426); t0, t1 = e.at("moves"), e.at("moves") + 1.3
    c.box(row(8), e.start + .1, t0 - .1); c.pointer([src, src, dst], [e.start + .6, t0, t1], t1 + .5, click=False)
    g, _ = draw.ghost("Meeting notes"); f0, f1 = c.to_frame(*src, t0), c.to_frame(*dst, t1)
    c.image(g, t0, t1 + .1, f0[0] + 60, f0[1] + 6, 50, (f1[0] + 60, f1[1] + 6), .12, "pointer")
    c.shot("drag_after", t1 + .1, .2); c.box(row(6), t1 + .6, e.end + .8); c.wait(1.0); return c


@chapter(4, "Create a template")
def create():
    c = Chapter(4, "04 Create a template", "Create a template", "Write it once, with formatting")
    a = c.say("04_01_1"); c.shot("new_0", a.start - .2); c.title("Add a template", "Pick a folder, then Add template", a.start - .1)
    b = c.say("04_01_2"); c.shot("new_folder", b.at("customer") + .15, .15); c.click(*mid(row(0)), b.at("customer") + .1); c.box(row(0), b.at("customer") + .2, b.at("click") - .1)
    bt = (14, 109, 48, 34); c.box(bt, b.at("click"), b.end + .1, "Add template", "right"); c.click(*mid(bt), b.at("add") + .3); c.shot("new_added", b.end + .15, .2)
    c.wait(.5)
    d = c.say("04_02_1"); c.title("Give it a name", "Short and clear works best", d.start); c.box((424, 150, 1229, 52), d.start + .1, d.end + .3)
    c.shot("new_title1", d.at("thanks") - .1, .1); c.shot("new_title2", d.at("for"), .1); c.shot("new_title", d.at("message"), .1)
    e = c.say("04_03_1"); c.title("Write the text", "Works like a word processor", e.start)
    c.shot("new_text1", e.at("type"), .12); c.shot("new_text2", e.at("text"), .12); c.shot("new_text3", e.end, .12); c.shot("new_plain", e.end + .3, .12); c.wait(.8)
    f = c.say("04_03_2"); c.zoom((424, 217, 1226, 330), f.start - .4, .8, .86, 1.5)
    tb = lambda x, w=44, y=290: (x - w / 2, y - 19, w, 38)
    c.box((430, 270, 1214, 80), f.at("with") - .2, f.at("bold") - .25)
    c.shot("new_sel", f.at("common"), .12); c.shot("new_bold", f.at("bold") + .15, .12); c.shot("new_text", f.at("colors"), .15)
    c.box(tb(616), f.at("bold") - .1, f.at("colors") - .05, "Bold", "bottom"); c.box(tb(1040, 104), f.at("colors"), f.at("lists") - .02)
    c.box(tb(935, 88), f.at("lists"), f.at("tables") - .02); c.box(tb(1140, 52), f.at("tables"), max(f.at("headings") - .1, f.at("tables") + .5)); c.box(tb(556, 56), f.at("headings"), f.end + .3)
    c.wait(.15)
    g = c.say("04_04_1"); c.shot("new_link", g.at("links") - .05, .15); c.box((1186, 316, 300, 146), g.at("links"), g.at("symbols") - .05)
    c.shot("new_symbols", g.at("symbols"), .15); c.box((1326, 313, 323, 100), g.at("symbols") + .05, g.at("code") - .05)
    c.shot("new_text", g.at("code"), .15); c.box(tb(1305), g.at("code") + .05, g.at("colored") - .05, "Code block", "bottom")
    c.shot("new_panel", g.at("colored"), .15); c.box((1371, 316, 142, 202), g.at("colored") + .1, g.end + .3); c.wait(.4)
    c.home(c.t); c.wait(.7)
    h = c.say("04_05_1", .1); c.shot("notes_1", h.start - .05); c.title("Today's date", "Filled in every time you paste", h.start); c.zoom((424, 217, 900, 430), h.start + 1.0, .7, .86, 1.7)
    i = c.say("04_05_2"); c.box((430, 314, 48, 34), i.at("date") - .2, i.end); c.click(453, 331, i.at("button"))
    c.shot("notes_menu", i.at("button") + .15, .15); c.wait(.3)
    j = c.say("04_05_3"); c.shot("notes_date", j.start + .2, .15); c.box((434, 428, 250, 34), j.start + .5, j.at("fills") - .35)
    c.shot("mail_notes", j.at("fills") - .3, .2, "home"); c.box((22, 358, 200, 36), j.at("fills") + .1, j.end + .6); c.wait(.7)
    k = c.say("04_06_1"); c.shot("spell1", k.start - .1); c.title("Spelling", "Right-click a marked word", k.start); c.zoom((424, 267, 900, 420), k.start + .15, .7, .8, 1.5)
    c.box((586, 406, 74, 32), k.start + .9, k.end + .1)
    l = c.say("04_06_2"); c.shot("spell2", l.at("one") + .1, .15); c.box((603, 434, 337, 40), l.at("suggestions") - .2, l.end + .5); c.wait(.55)
    c.home(c.t); c.wait(.7)
    m = c.say("04_07_1", .1); c.shot("spell3", m.start - .05); c.title("Save your changes", "With the button, or Ctrl+S", m.start); c.box(SAVE, m.at("save") - .2, m.end + .1, "Save", "left")
    n = c.say("04_07_2"); c.click(*mid(SAVE), n.at("click") + .5); c.keys(["Ctrl", "S"], [n.at("control"), n.at("s")], n.at("s") + .1, n.end + .7)
    c.shot("saved_now", n.at("s") + .2, .15); c.box((1566, 48, 56, 30), n.at("s") + .5, n.end + .8); c.wait(.9)
    o = c.say("04_08_1"); c.shot("set_autosave", o.at("turn") - .4, .2); c.zoom((440, 170, 1190, 380), o.at("turn") + .1, .8, .9); c.title("Autosave", "File > Settings > General", o.start); c.box((440, 228, 1130, 114), max(o.at("autosave"), o.at("turn") + .95), o.end + .5)
    c.wait(.9); return c


@chapter(5, "Shortcuts and tags")
def shortcuts():
    c = Chapter(5, "05 Shortcuts and tags", "Shortcuts and tags", "The fastest way to a template")
    a = c.say("05_01_1"); c.shot("saved", a.start - .2); c.title("Give it shortcuts", "Below the editor", a.start - .1)
    c.box((424, 786, 1230, 150), a.at("give") - .3, a.end); c.wait(.15); c.zoom((424, 780, 900, 270), c.t, .7, .74, 1.7); c.wait(.7)
    single, multi, tags = (424, 805, 84, 42), (516, 805, 316, 42), (424, 895, 1000, 42)
    b = c.say("05_02_1", .05); c.box(single, b.start + .1, b.end + 2.4, "Single key", "bottom")
    d = c.say("05_02_2"); c.shot("key_single", d.at("t") - .05, .1); c.wait(.35)
    e = c.say("05_03_1"); c.box(multi, e.start + .1, e.end + 2.6, "Multi key", "right")
    f = c.say("05_03_2"); c.shot("key_multi1", f.at("t") - .05, .1); c.shot("key_multi2", f.at("h"), .1); c.shot("key_multi", f.at("x"), .1); c.wait(.55)
    g = c.say("05_04_1"); c.box(tags, g.start + .1, g.end + 2.6)
    h = c.say("05_04_2"); c.shot("key_tags1", h.at("support"), .1); c.shot("key_tags", h.at("reply"), .1); c.wait(.55); c.home(c.t); c.wait(.7)
    i = c.say("05_05_1", .1); c.shot("key_saved", i.start - .05); c.title("Ready to use", "One template, three ways to find it", i.start); c.box((424, 786, 1230, 150), i.at("shortcuts") - .4, i.end + .3)
    c.wait(.8); return c


@chapter(6, "Quick Paste")
def quick_paste():
    c = Chapter(6, "06 Quick Paste", "Quick Paste", "Your templates in every app")
    a = c.say("06_01_1"); c.shot("mail_empty", a.start - .2); c.title("Paste into any app", "An e-mail, a chat, a document, a web page", a.start - .1)
    b = c.say("06_01_2"); c.box((20, 258, 1000, 40), b.at("cursor") - .3, b.end + .1); c.click(60, 278, b.at("text"))
    d = c.say("06_02_1"); c.title("Open Quick Paste", "Shift+Alt+Y", d.start); c.keys(["Shift", "Alt", "Y"], [d.at("shift"), d.at("alt"), d.at("y")], d.at("y") + .1, d.end - .7)
    c.shot("qp_open", d.at("y") + .3, .15); c.box(QP, d.at("quick"), d.end + .3); c.wait(.2)
    e = c.say("06_03_1"); c.title("With the single key", "Pasted at once", e.start); c.box(qrow(2), e.at("single") - .2, e.end - .02); c.keys(["T"], [e.at("t") - .2], e.at("t"), e.end + .7)
    f = c.say("06_03_2"); c.shot("mail_thanks", f.start - .1, .15); c.box((14, 262, 780, 134), f.at("pasted"), f.end + .4); c.wait(.2)
    i = c.say("06_05_1"); c.shot("qp_open", i.start - .1, .2); c.zoom(QPZ, i.start + .75, .6, .95); c.title("With the multi key", "Hold Alt, type, let go", i.start)
    c.shot("qp_alt", i.at("alt") + .1, .12); c.keys(["Alt"], [i.at("hold")], i.at("alt"), i.end + 3.6, y=965, x=300)
    c.shot("qp_alt_t", i.at("typing"), .12); c.keys(["T"], [i.at("typing") - .15], 0, i.end + 3.6, y=965, x=420, combo=False)
    j = c.say("06_05_2"); c.shot("qp_alt_th", j.at("shorter") - .2, .12); c.keys(["H"], [j.at("shorter") - .35], 0, i.end + 3.6, y=965, x=530, combo=False)
    c.shot("qp_alt_thx", j.at("letter"), .12); c.keys(["X"], [j.at("letter") - .15], 0, i.end + 3.6, y=965, x=640, combo=False); c.box(QP_BAR, i.end + .1, j.end + .1)
    k = c.say("06_05_3"); c.box(qrow(0), k.start + .1, k.at("pasted") - .3); c.shot("mail_multi", k.at("pasted") - .2, .2, "home"); c.wait(.3)
    l = c.say("06_06_1"); c.shot("qp_open", l.start - .1, .2); c.title("With the search", "By name or tag", l.start); c.zoom(QPZ, l.start + .9, .7, .95)
    m = c.say("06_06_2"); c.keys(["Tab"], [m.at("tab") - .1], m.at("tab") + .1, m.at("control") - .1); c.keys(["Ctrl", "F"], [m.at("control"), m.at("f")], m.at("f") + .1, m.end + .1)
    c.shot("qp_tab", m.at("tab") + .3, .15); c.box(QP_SEARCH, m.at("jump") - .1, m.end + 2.4)
    n = c.say("06_06_3"); c.shot("qp_search1", n.at("part"), .12); c.shot("qp_search", n.at("name"), .12)
    o = c.say("06_06_4"); c.keys(["↓", "↑"], [o.at("arrow") - .1, o.at("arrow") + .1], 0, o.at("press") - .15, combo=False); c.shot("qp_down1", o.at("arrow") + .2, .12); c.shot("qp_down2", o.at("pick") - .1, .12)
    c.box((582, 414, 316, 46), o.at("pick"), o.at("press")); c.keys(["Enter"], [o.at("press") + .1], o.at("enter"), o.end + .5); c.shot("mail_office", o.at("enter") + .3, .2, "home"); c.wait(.5)
    p = c.say("06_07_1"); c.shot("qp_filter", p.start - .1, .2, QPZ); c.title("Search inside the text", "The filter button next to the search box", p.start); c.box(QP_FILTER, p.at("filter") - .2, p.at("lets") - .1, "Filter", "right")
    c.box((582, 358, 552, 46), p.at("lets"), p.end + .1)
    q = c.say("06_08_1"); c.shot("qp_tree", q.start - .1, .2); c.title("The preview", "See a template before you paste it", q.start); c.box(QP_PREVIEW, q.at("preview") - .1, q.end + .05)
    s = c.say("06_08_2"); tr = (582, 582, 316, 40); c.click(690, 602, s.at("doubleclick") + .35, stay=.9); c.ring((690, 602), s.at("doubleclick") + .55); c.shot("mail_multi", s.end + .3, .2, "home"); c.wait(.5)
    t = c.say("06_09_1"); c.shot("qp_open", t.start - .1, .2); c.title("Close it", "Escape, nothing is pasted", t.start); c.keys(["Esc"], [t.start], t.at("escape") + .2, t.end + .2); c.shot("mail_empty", t.at("closes") + .1, .2)
    u = c.say("06_09_2", .35); c.shot("qp_search", u.start - .1, .2); c.keys(["Esc", "Esc"], [u.at("press"), u.at("twice")], 0, u.end + .6, combo=False); c.box(QP_SEARCH, u.start + .15, u.at("twice")); c.shot("mail_empty", u.end + .1, .2); c.wait(.6)
    v = c.say("06_10_1"); c.shot("set_general", v.start - .1, .2); c.title("Change the hotkey", "File > Settings > General", v.start); c.zoom((440, 300, 1000, 380), v.start + .95, .8, .86, 1.8); c.box((440, 453, 420, 108), v.at("in") - .05, v.end + .5); c.wait(.9)
    return c


@chapter(7, "Paste modes and profiles")
def modes():
    c = Chapter(7, "07 Paste modes", "Paste modes and profiles", "The right format for every app")
    item = lambda i, n=1: (430, 709 + 46 * i, 1216, 42 + 46 * (n - 1))
    a = c.say("07_01_1"); c.shot("main_ready", a.start - .2); c.title("The default paste mode", "Below the editor", a.start - .1); c.box((424, 958, 1230, 72), a.at("default") - .2, a.end + 1.6)
    c.say("07_01_2"); b = c.say("07_02_1"); c.shot("modes_after", b.start - .1, .2); c.title("Auto", "Picks the best format for the app", b.start); c.box(item(0), b.at("auto") - .02, b.end + 2.9); c.say("07_02_2")
    d = c.say("07_03_1"); c.title("One exact format", "HTML, RTF, Markdown or plain text", d.start); c.zoom((424, 690, 1230, 340), d.start, .8, .8, 1.4)
    for i, w, nx in ((3, "html", "r"), (4, "r", "markdown"), (5, "markdown", "plain"), (6, "plain", None)): c.box(item(i), d.at(w) - .05, d.at(nx) - .08 if nx else d.end + .1)
    c.wait(.15); c.home(c.t); c.wait(.7)
    e = c.say("07_04_1", .1); c.title("Paste profiles", "For apps that need a format of their own", e.start); c.shot("set_profiles3", e.start - .05); c.zoom((440, 500, 1190, 380), e.start + 1.1, .8, .9); c.say("07_04_2")
    f = c.say("07_04_3"); c.box((458, 766, 1160, 74), f.at("html") - .1, f.at("html", 2) - .15, "For Jira", "middle"); c.box((458, 846, 1160, 74), f.at("html", 2), f.end + .1, "For Xurrent", "middle")
    g = c.say("07_05_1"); c.title("Get a profile", "File > Settings > Paste profiles", g.start); c.shot("set_profiles", g.start - .1, .2, "home"); c.box(nav(1), g.at("paste") - .1, g.at("the", 2)); c.zoom(PROFILES, g.at("settings") - .05, .75, .9)
    h = c.say("07_05_2"); c.shot("set_profiles2", h.at("now") + .35, .2); chk = (450, 408, 116, 38); c.box(chk, h.at("click") - .02, h.at("now") + .3); c.click(*mid(chk), h.at("now"))
    dl = (1507, 936, 110, 38); c.box((452, 906, 1172, 96), h.at("download") - .1, h.end + .2); c.click(*mid(dl), h.at("one"))
    c.wait(.1)
    i = c.say("07_05_3"); c.shot("modes_after", i.at("same") - .4, .2, "home"); c.box(item(1, 2), i.at("same"), i.end + .3); c.wait(.2)
    j = c.say("07_06_1"); c.shot("set_profiles5", j.start - .1, .2, PROFILES); c.title("Your own profiles", "Import one, or duplicate one", j.start); c.box((450, 966, 98, 40), j.at("import") - .1, j.at("duplicate") - .15, "Import", "right"); c.box((1397, 474, 120, 290), j.at("duplicate") - .05, j.end + .2)
    k = c.say("07_07_1"); c.shot("qp_open", k.start - .1, .2, "home"); c.title("Without formatting, just this once", "Shift and the minus key", k.start); c.zoom(QPZ, k.start + 1.6, .8, .95); c.keys(["Shift", "-"], [k.at("shift"), k.at("minus")], k.at("minus") + .1, k.end + .1)
    c.shot("qp_plain", k.at("minus") + .3, .15)
    l = c.say("07_07_2"); c.box((1258, 658, 106, 34), l.start + .1, l.end + .1, "Plain text", "top")
    m = c.say("07_07_3"); c.keys(["T"], [m.at("press")], m.at("shortcut"), m.end + .5); c.shot("mail_plain", m.at("shortcut") + .3, .2, "home"); c.wait(.7)
    n = c.say("07_08_1"); c.shot("qp_ctx", n.start + .2, .2, QPZ); c.title("Paste As", "Any other format, from the right-click menu", n.start); c.shot("qp_pasteas", n.at("paste"), .15); c.box((761, 663, 173, 35), n.at("paste") - .25, n.at("choose") - .05); c.box((937, 662, 152, 284), n.at("choose") + .05, n.end + .3); c.wait(.3)
    o = c.say("07_09_1"); c.shot("main_ready", o.start - .1, .2, "home"); c.title("Copy without Quick Paste", "In the main window", o.start); c.zoom((0, 190, 1000, 640), o.start + 1.7, .8, .9)
    p = c.say("07_09_2"); c.box(row(5), p.at("select") - .02, p.at("press") - .1); c.keys(["Ctrl", "C"], [p.at("control"), p.at("c")], p.at("c") + .1, p.at("or") - .02)
    c.shot("ctx_main", p.at("rightclick") + .3, .15); c.click(126, 424, p.at("rightclick") + .25); c.shot("copy_as", p.at("copy") + .1, .15); c.box((132, 509, 171, 35), p.at("copy") - .2, p.at("another") - .2); c.box((305, 507, 158, 292), p.at("another") - .1, p.end + .5); c.wait(.9)
    return c


@chapter(8, "Several languages")
def languages():
    c = Chapter(8, "08 Several languages", "Several languages", "One template, a tab for each language")
    a = c.say("08_01_1"); c.shot("lang_de0", a.start - .2); c.title("One template, several languages", "Each has its own tab", a.start - .1); c.zoom(TABS, a.start + 1.9, .8, .9)
    b = c.say("08_01_2"); c.box((432, 224, 230, 44), b.at("tab") - .4, b.end + .1); c.shot("lang_de1", b.at("tab") + .1, .15)
    d = c.say("08_01_3"); c.shot("main_ready", d.start - .1, .15); c.title("Add a language", "Click the plus, then choose the language", d.start); pl = (512, 228, 38, 30); c.box(pl, d.at("plus") - .2, d.end + .1); c.click(531, 242, d.at("button")); c.shot("lang_new", d.end + .1, .15); c.wait(.3)
    e = c.say("08_02_1"); c.shot("lang_ctx", e.at("new") - .05, .15); c.click(620, 248, e.at("rightclick") + .4); c.box((1532, 312, 48, 38), e.at("wrench") - .1, e.end + .1, "Same menu", "bottom")
    e = c.say("08_02_2"); c.box((578, 293, 214, 38), e.at("change") - .05, e.at("pick") - .4); c.shot("lang_change", e.at("pick") - .35, .2, (560, 220, 580, 700))
    c.shot("lang_german", e.at("language", 2) - .2, .15); c.box((618, 477, 458, 44), e.at("language", 2) - .1, e.end + .1)
    f = c.say("08_02_3"); c.shot("new_text", f.start - .1, .2, TABS); c.box((432, 224, 118, 44), f.at("one") - .1, f.end + .1, "Can be pasted", "bottom")
    f = c.say("08_02_4"); c.shot("lang_new", f.start - .05, .2); c.box((534, 225, 154, 44), f.at("more") - .1, f.at("those") - .15, "Not offered yet", "right"); c.box((432, 224, 98, 44), f.at("those") - .1, f.end + .3, "Offered", "bottom"); c.wait(.2)
    g = c.say("08_03_1"); c.shot("lang_de0", g.start - .1, .2, "home"); c.title("The default language", "The first tab, with a star", g.start); c.box((432, 224, 108, 44), g.at("first") - .1, g.end + 1.6, "Default", "bottom"); c.say("08_03_2"); c.wait(.2)
    h = c.say("08_04_1"); c.shot("qp_lang0", h.start - .7, .2); c.title("Pick a language in Quick Paste", "Left and right arrow keys", h.start - .7); c.zoom(QPZ, h.start + .35, .8, .95); c.keys(["←", "→"], [h.at("left"), h.at("right")], 0, h.at("choose") + .5, x=300, combo=False)
    c.shot("qp_lang1", h.at("choose"), .12); c.box((1408, 926, 92, 38), h.at("left"), h.at("choose") - .05); c.box((1408, 926, 92, 38), h.at("choose") + .1, h.end + .3); c.box(QP_PREVIEW, h.at("another"), h.end + .3); c.wait(.3)
    i = c.say("08_05_1"); c.shot("main_ready", i.start - .1, .2, "home"); c.title("Translate", "Let the app write the other language", i.start); tb = (1588, 312, 52, 38); c.box(tb, i.at("translate") - .1, i.start + 1.3); c.click(1612, 331, i.at("button") + .1); c.zoom((1180, 280, 480, 360), i.start + 1.35, .8, .8)
    c.shot("translate_menu", i.at("button") + .3, .15)
    j = c.say("08_05_2"); c.box((1328, 563, 304, 38), j.at("add") - .1, j.at("goes") - .15); c.click(1423, 582, j.at("language") + .1, stay=.3); c.shot("translated", j.at("goes") - .05, .2, "home"); c.box((534, 224, 90, 44), j.at("tab") - .5, j.end + .3); c.wait(.2)
    k = c.say("08_06_1"); c.shot("set_translation", k.start - .7, .2); c.title("Private: it runs on your PC", "File > Settings > Translation", k.start - .7); c.zoom((440, 170, 1200, 700), k.start + .4, .7, .92); c.box((446, 306, 1186, 80), k.at("your") - .3, k.end + .1)
    l = c.say("08_06_2"); c.box((1306, 648, 116, 212), l.at("download") - .02, l.at("on") - .1); c.home(l.at("on") - .05, .6); c.box(nav(5), l.at("translation"), l.end + .1)
    m = c.say("08_07_1"); c.title("Experimental", "Always read a translation before you use it", m.start); c.box((446, 188, 1188, 116), m.at("experimental") - .3, m.end + .3); c.wait(.8)
    return c


@chapter(9, "Share templates")
def share():
    c = Chapter(9, "09 Share templates", "Share templates", "With your team, or between your own computers")
    a = c.say("09_01_1"); c.shot("team_tree", a.start - .2); c.title("A shared folder", "One file, used by everyone", a.start - .1); c.box(row(0, 3), a.at("team") - .2, a.end + .1)
    b = c.say("09_02_1"); c.shot("menu_file", b.at("file") + .1, .15); c.title("Set it up", "File > Settings > Sync", b.start); c.box((12, 173, 131, 36), b.at("settings") - .2, b.at("go") - .05); c.shot("set_sync", b.at("go"), .15); c.box(nav(3), b.at("sync") - .2, b.end + .2)
    d = c.say("09_03_1"); cr, ad = (1549, 268, 84, 40), (1480, 268, 64, 40); c.box(cr, d.at("create") - .2, d.at("make") + .2); c.click(*mid(cr), d.at("create") + .4); c.shot("sync_create", d.at("make") + .3, .25, (0, 50, 1300, 640))
    c.box((162, 597, 1108, 38), d.at("shared"), d.at("example") - .1, "The shared file", "top"); c.box((210, 95, 720, 38), d.at("onedrive") - .3, d.end + .1, "In a folder everyone can reach", "bottom")
    e = c.say("09_03_2"); c.shot("sync_row", e.start - .1, .2, "home"); c.box(ad, e.at("click") - .1, e.end + .2, "Add", "left")
    f = c.say("09_04_1"); c.title("Read-only, or with saving", "The Save check box", f.start); sv = (512, 366, 44, 42); c.box((440, 366, 1190, 42), f.at("shared"), f.at("at")); c.zoom(SYNC, f.at("at") + .05, .8, .9)
    g = c.say("09_04_2"); c.box(sv, g.at("tick") - .02, g.end + 2.5, "Save", "bottom"); c.click(533, 387, g.at("save") + .1); c.shot("sync_save", g.at("save") + .2, .12)
    h = c.say("09_04_3"); c.shot("sync_row", h.at("off") - .1, .15); c.wait(.1)
    i = c.say("09_05_1"); c.shot("link_file", i.start - .1, .2, "home"); c.zoom((540, 180, 1180, 640), i.start + .95, .8, .9); c.title("Join with a double-click", "On the shared file in File Explorer", i.start)
    j = c.say("09_05_2"); c.box((560, 399, 780, 36), j.at("shared") - .4, j.at("confirm") - .5); c.click(620, 417, j.at("doubleclick") + .2); c.ring((620, 417), j.at("doubleclick") + .4); c.shot("link_ask", j.at("confirm") - .4, .2, (400, 330, 880, 420)); c.box((542, 628, 296, 42), j.at("confirm") + .1, j.end + .2); c.click(690, 649, j.at("link") + .1, stay=.4); c.wait(.3)
    k = c.say("09_06_1"); c.shot("team_tree", k.start - .1, .2, "home"); c.title("The shared folder", "At the top of your tree", k.start); c.box(row(0), k.at("folder") - .2, k.end + .1, "Shared", "right")
    l = c.say("09_06_2"); c.shot("team_rel", l.start - .1, .2); c.shot("team_change", l.at("appear"), .2); c.box(row(3), l.at("appear") + .15, l.end + .3, "Added by a colleague", "right"); c.wait(.2)
    m = c.say("09_07_1"); c.shot("sync_prefix", m.at("prefix"), .15); c.shot("sync_save", m.start - .7, .2); c.title("A prefix for the folder", "Keeps the team's shortcuts apart", m.start - .7); c.zoom(SYNC, m.start + .1, .7, .9); pf = (735, 364, 116, 46); c.box(pf, m.at("prefix") - .1, m.end + 1.4, "TEAM", "bottom")
    n = c.say("09_07_2"); c.shot("qp_team", n.at("r") - .1, .2, QPZ); c.box((922, 774, 96, 34), n.at("r") + .1, n.end + .1, "TEAM-REL", "left")
    o = c.say("09_07_3"); c.box(QP_BAR, o.at("typing"), o.at("shows") - .05); c.box(qrow(0, 2), o.at("shows"), o.end + .2)
    p = c.say("09_08_1"); c.shot("sync_prefix", p.start - .6, .2, "home"); c.title("Separator and suffix", "At the top of the Sync page", p.start - .6); c.zoom(SYNC, p.start + .5, .7, .9); c.box((438, 148, 352, 40), p.at("choose") - .1, p.at("dash") - .4); c.shot("sync_sep", p.at("dash") - .3, .15); c.box((661, 138, 126, 152), p.at("dash") - .1, p.end + .1)
    q = c.say("09_08_2"); c.shot("sync_prefix", q.start - .05, .12); sx = (438, 203, 340, 42); c.box(sx, q.at("suffix") - .5, q.end + .2); c.click(688, 224, q.at("prefix") + .1); c.shot("sync_suffix", q.at("prefix") + .25, .12)
    s = c.say("09_08_3"); c.shot("qp_suffix", s.start + .15, .2, QPZ); c.box((922, 774, 96, 34), s.at("end") - .1, s.end + .4, "REL-TEAM", "left"); c.wait(.9)
    return c


@chapter(10, "Backups, export and import")
def backups():
    c = Chapter(10, "10 Backups", "Backups, export and import", "Nothing gets lost")
    a = c.say("10_01_1"); c.shot("set_backups", a.start - .2); c.title("Automatic backups", "File > Settings > Backups", a.start - .1); c.zoom((440, 90, 1200, 780), a.start + 2.0, .8, .92)
    b = c.say("10_01_2"); c.box((446, 502, 1186, 356), b.at("backups") + .1, b.end + .1)
    d = c.say("10_02_1"); c.box((446, 252, 724, 42), d.at("documents") - .4, d.end + .2, "In your Documents folder", "bottom")
    c.home(d.end + .25, .6); c.wait(.1); e = c.say("10_03_1"); c.title("Go back to an earlier state", "Pick a backup, then what to restore", e.start); c.box(nav(4), e.at("backups") - .2, e.at("select") - .1); c.shot("set_backups2", e.at("select") - .1, .2, (440, 90, 1200, 930))
    c.box((450, 372, 1178, 54), e.at("select") + .1, e.at("choose") - .1, None); c.box((446, 690, 640, 256), e.at("choose"), e.at("click") - .1); rs = (450, 964, 106, 42); c.box(rs, e.at("click"), e.end + .3); c.click(*mid(rs), e.at("restore", 2) + .1); c.wait(.2)
    c.home(e.end + .4, .55); f = c.say("10_04_1"); c.title("Move to a new PC", "One file with everything", f.start)
    g = c.say("10_04_2"); c.box((448, 120, 158, 42), g.at("export") - .1, g.at("restore") - .3, "On the old PC", "right"); c.box((566, 964, 178, 42), g.at("restore") - .1, g.end + .3, "On the new PC", "right"); c.wait(.2)
    h = c.say("10_05_1"); c.shot("multi_sel", h.start - .1, .2); c.title("Pass on a few templates", "File > Export", h.start); c.box(row(1, 5), h.at("select") - .4, h.at("use") - .05, "Hold Ctrl to pick several", "right"); c.shot("menu_file2", h.at("file") - .02, .15); c.box((12, 129, 131, 36), h.at("export") - .25, h.end + .15)
    i = c.say("10_05_2"); c.title("Add a file to your templates", "File > Import", i.start); c.box((12, 89, 131, 36), i.at("import") - .3, i.at("added") - .1); c.shot("main_ready", i.at("added"), .2); c.box(row(0, 9), i.at("added") + .2, i.end + .3); c.wait(.8)
    return c


@chapter(11, "In the browser")
def browser():
    c = Chapter(11, "11 In the browser", "In the browser", "The TTM Connect extension")
    a = c.say("11_01_1"); c.shot("web0", a.start - .2); c.title("TTM Connect", "For Chrome, Edge and Firefox", a.start - .1)
    b = c.say("11_01_2"); c.shot("integ_on", b.at("available") - .1, .2); c.box((598, 429, 218, 36), b.at("chrome") - .2, b.end + .1, "Get the extension here", "bottom")
    d = c.say("11_02_1"); c.shot("set_integrations", d.start - .1, .15); c.title("Connect it once", "File > Settings > Integrations", d.start); c.box(nav(2), d.at("integrations") - .2, d.at("page") + .05); c.zoom((440, 100, 1000, 360), d.at("page") + .1, .6, .9); tg = (440, 236, 340, 72); c.box(tg, d.at("turn"), d.end + .1); c.click(475, 286, d.at("enable") + .3); c.shot("integ_on", d.at("browser") + .1, .15)
    e = c.say("11_02_2"); c.box((444, 370, 646, 46), e.at("copy") - .02, e.at("paste") - .2); c.click(913, 393, e.at("token")); c.shot("ext_token", e.at("paste") - .1, .2, EXT); c.box((586, 374, 513, 49), e.at("paste") + .15, e.end + .2)
    f = c.say("11_02_3"); ts = (676, 629, 163, 49); c.box(ts, f.at("click"), f.at("check") - .02); c.click(757, 653, f.at("connection")); c.shot("ext_test", f.at("check"), .15); c.box((812, 628, 276, 80), f.at("check") + .1, f.at("save") - .45); c.box((586, 641, 78, 49), f.at("save") - .3, f.end + .15); c.click(625, 665, f.at("save") + .15, f.at("save") - .3, .3); c.shot("ext_saved", f.end + .2, .15); c.wait(.8)
    g = c.say("11_03_1"); c.shot("web0", g.start - .1, .2, "home"); c.title("Paste from the right-click menu", "Straight into the text field", g.start)
    h = c.say("11_03_2"); c.shot("web_menu0", h.at("adds") + .1, .15); c.click(421, 434, h.at("adds")); c.shot("web_menu1", h.at("browsers") - .2, .2, (240, 380, 1380, 760)); c.box((421, 885, 415, 40), h.at("browsers") - .1, h.at("so") - .1); c.shot("web_menu2", h.at("so"), .15); c.box((1078, 880, 334, 212), h.at("so") + .1, h.at("text") - .5); c.shot("web_pasted", h.at("text") - .4, .2, "home"); c.box((238, 428, 1209, 238), h.at("text") - .2, h.end + .1)
    i = c.say("11_03_3"); c.title("When the cursor gets lost", "The menu keeps the text field", i.start); c.box((238, 428, 1209, 238), i.at("text") - .3, i.end + .1)
    j = c.say("11_04_1"); c.shot("web_menu3", j.start - .05, .2); c.title("Pick the language", "Right in the menu", j.start); c.box((1396, 1043, 176, 86), j.at("pick") - .3, j.end + .3); c.box((1080, 1043, 324, 44), j.at("template") - .1, j.start + 1.15); c.zoom((240, 380, 1380, 760), j.start + 1.2, .7, .92)
    k = c.say("11_05_1"); c.shot("web_save", k.at("select") + .1, .2, "home"); c.title("Save text from a page", "As a new template, or as another language", k.start); c.zoom((240, 380, 1380, 760), k.start + 1.6, .8, .92); c.box((1121, 1074, 342, 42), k.at("save") - .1, k.at("or") - .05); c.box((1121, 1114, 342, 42), k.at("or") + .05, k.at("template", 2) - .7); c.shot("ext_lang", k.at("template", 2) - .6, .2, EXT); c.box((586, 350, 513, 308), k.at("template", 2) - .3, k.end + .5); c.wait(.9)
    return c


@chapter(12, "Good to know")
def good_to_know():
    c = Chapter(12, "12 Good to know", "Good to know", "Tray, updates, language and help")
    a = c.say("12_01_1"); c.shot("main_ready", a.start - .2); c.title("Always ready", "Closing the window doesn't quit the app", a.start - .1); c.click(1656, 19, a.at("window") + .1)
    b = c.say("12_01_2"); c.shot("tray_icon", b.start - .1, .2); c.zoom(TRAYZ, b.start + .15, .7, .92); ic = (1354, 928, 46, 44); c.box(ic, b.at("system") - .2, b.end + .1, "TextTemplateManager", "top")
    d = c.say("12_01_3"); c.shot("menu_file", d.start - .05, .2, "home"); c.box((12, 217, 131, 36), d.at("exit") - .5, d.at("or") - .1, "File > Exit", "right"); c.shot("tray_menu", d.at("or") - .05, .2, TRAYZ); c.box((1376, 918, 172, 28), d.at("or") + .15, d.end + .2, "Exit App", "left")
    c.wait(.1)
    e = c.say("12_02_1"); c.shot("tray_icon", e.start - .1, .15); c.click(1377, 949, e.at("doubleclick") + .2); c.ring((1377, 949), e.at("doubleclick") + .4); c.wait(.3)
    f = c.say("12_03_1", .1); c.shot("set_general", f.start - .05, .2, "home"); c.zoom((440, 640, 1000, 410), f.start + 1.6, .8, .9); c.title("Starts with Windows", "File > Settings > General", f.start); c.box((440, 850, 520, 190), f.at("so") - .1, f.end + .2)
    g = c.say("12_04_1"); c.shot("store", g.start - .1, .2, "home"); c.title("Updates", "From the Microsoft Store, on their own", g.start)
    h = c.say("12_04_2"); c.shot("upd_ready", h.start - .1, .2); c.zoom((560, 0, 1124, 500), h.start + .1, .7, .92); c.box(UPDATE, h.at("click") - .3, h.end + .3); c.click(*mid(UPDATE), h.at("restart") + .2); c.wait(.2)
    i = c.say("12_05_1"); c.shot("set_general", i.start - .1, .2, "home"); c.title("Six languages", "File > Settings > General", i.start); j = c.say("12_05_2"); c.zoom((440, 90, 900, 520), j.start - .7, .8, .92); c.shot("set_langs", j.start + .2, .2); c.box((453, 219, 306, 332), j.start + .5, j.end + .2)
    k = c.say("12_06_1"); c.shot("main_ready", k.start - .1, .2, "home"); c.title("Quick help", "The question mark button", k.start); q = (1622, 45, 48, 36); c.box(q, k.at("question") - .3, k.end); c.click(1646, 63, k.at("button")); c.shot("help_main", k.at("button") + .2, .15)
    l = c.say("12_06_2"); c.zoom((1100, 70, 580, 670), l.start + .05, .7, .92); c.box((1260, 92, 400, 630), l.start + .85, l.at("quick") - .5); c.shot("help_qp", l.at("quick") - .4, .2, QPZ); c.box((1490, 311, 54, 40), l.at("quick") - .1, l.end + .3); c.wait(.2)
    m = c.say("12_07_1"); c.shot("help_empty", m.start - .1, .2, "home"); c.title("The Help menu", "Manual, guided tour, website", m.start); c.zoom((0, 30, 620, 330), m.start + .9, .7, .9)
    n = c.say("12_07_2"); it = lambda i: (74, 89 + 40 * i, 195, 35); c.box(it(0), n.at("opens") + .1, n.at("starts") - .05, "Manual", "right"); c.box(it(1), n.at("starts"), n.at("takes") - .05, "Guided tour", "right"); c.box(it(2), n.at("takes") + .05, n.end + .1, "Website", "right")
    o = c.say("12_08_1"); c.shot("set_support", o.start - .1, .2, "home"); c.title("If something doesn't work", "File > Settings > Support", o.start); c.box(nav(6), o.at("support") - .2, o.at("the", 2) - .05); c.zoom((440, 180, 1200, 640), o.at("the", 2), .8, .92)
    p = c.say("12_08_2"); c.box((446, 520, 1190, 126), p.at("report") - .2, p.at("export") - .1); c.box((448, 392, 134, 40), p.at("export"), p.end + .4, "Export logs", "right"); c.wait(.9)
    s = c.t; c.clear(s + .3); c.title("", "", s); c.decor(s, s + 7.2, key=(630, 190)); c.image(draw.app_icon()[0], s, s + 7.2, W / 2, 330, 52, group="card", grow=55)
    c.image(draw.card("That's it", "Happy pasting!", "TextTemplateManager in the Microsoft Store")[0], s + .1, s + 7.2, W / 2, 680, 88, grow=91)
    words(c, [("software.kmarflow.com/TextTemplateManager-v2", s + 1.4)], 930, 60, s + 7.2)
    c.say("12_09_1", .3); c.say("12_09_2"); c.t = s + 7.2; c.stay = True
    return c


UPDATE = (1088, 98, 166, 44)

if __name__ == "__main__":
    import sys
    write([CHAPTERS[n][1]() for n in sorted(CHAPTERS)], {n: t for n, (t, _) in CHAPTERS.items()})
