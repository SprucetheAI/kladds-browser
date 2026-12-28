"""Pulls a tab out of the window and puts it back, with a real mouse. cursor-ok: runs only on GitHub's machines, never on a person's PC.
Chromium follows the real pointer while a tab is carried, so a simulated one proves nothing here.
    python chromium/drag.py <folder for the pictures>"""
import ctypes, importlib, os, sys
from pathlib import Path
if os.environ.get("GITHUB_ACTIONS") != "true": sys.exit("This moves the real mouse. It runs on GitHub only.")
os.environ["KB_HEADED"] = "1"; sys.path.insert(0, str(Path(__file__).resolve().parent)); T = importlib.import_module("try")
from PIL import ImageGrab
U32 = ctypes.windll.user32; U32.SetProcessDPIAware(); OUT = Path(sys.argv[1]); bad = []; n = 0


def must(what, ok, more=""):
    global n
    n += 1; print("ok  " if ok else "FAIL", what, "" if ok else more, flush=True); ok or bad.append(what)
def picture(name): ImageGrab.grab().save(OUT / name)
def glide(web, a, b, steps=24):
    for k in range(1, steps + 1): U32.SetCursorPos(int(a[0] + (b[0] - a[0]) * k / steps), int(a[1] + (b[1] - a[1]) * k / steps)); U32.mouse_event(1, 0, 0, 0, 0); web.wait(25)
def press(down): U32.mouse_event(2 if down else 4, 0, 0, 0, 0)
def windows(web): return web.h.evaluate("chrome.windows.getAll({populate:true}).then(l=>l.map(w=>({id:w.id,left:w.left,top:w.top,width:w.width,tabs:w.tabs.map(t=>t.url)})))")
def spot(w, i, dx=60): return w.ui(f"(()=>{{const r=strip.querySelectorAll('.tab')[{i}].getBoundingClientRect(),k=devicePixelRatio;return [(screenX+(outerWidth-innerWidth)/2+r.x+{dx})*k,(screenY+(outerHeight-innerHeight)+r.y+r.height/2)*k]}})()")


web = T.Web(size="900,560"); w = web.wins[0]
try:
    print(web.h.evaluate("navigator.userAgent"), windows(web)); w.ui("act('new',{url:'https://example.com/'})"); web.wait(2000); w.ui("act('new',{url:'https://news.ycombinator.com/',quiet:true})"); web.wait(2500)
    a = spot(w, 1); print("tab at", a, "of", w.ui("[screenX,screenY,outerWidth,innerWidth,outerHeight,innerHeight,devicePixelRatio]")); U32.SetCursorPos(int(a[0]), int(a[1])); web.wait(200); picture("1-before.png")
    # inside the row: the order changes, no window appears
    press(True); glide(web, a, (a[0] + 230, a[1] + 2)); picture("2-in-the-row.png"); press(False); web.wait(900); must("a tab changes its place in the row", w.ui("S.tabs.map(t=>t.host).join()") == "en.wikipedia.org,news.ycombinator.com,example.com", w.ui("S.tabs.map(t=>t.host).join()")); must("and no window appeared", len(windows(web)) == 1)
    # out of the row
    a = spot(w, 2); U32.SetCursorPos(int(a[0]), int(a[1])); web.wait(200); press(True); glide(web, a, (a[0] - 60, a[1] + 260)); web.wait(700); picture("3-pulled-out.png"); must("pulled out, it is a window while still held", len(windows(web)) == 2, str(windows(web)))
    glide(web, (a[0] - 60, a[1] + 260), (a[0] - 160, a[1] + 330)); press(False); web.wait(1500); l = windows(web); must("let go, it stays a window with that tab", len(l) == 2 and l[-1]["tabs"] == ["https://example.com/"] and len(l[0]["tabs"]) == 2, str(l)); web.look(); web.wait(1200); picture("4-two-windows.png")
    if len(web.wins) == 2:
        o = web.wins[1]; must("the new window wears our interface", o.ui("S.tabs.length===1&&S.tabs[0].host==='example.com'") is True, str(o.ui("S.tabs")))
        # and home again: dropped on the first window's row
        a = spot(o, 0); b = spot(w, 1, 90); U32.SetCursorPos(int(a[0]), int(a[1])); web.wait(300); press(True); glide(web, a, (a[0] + 20, a[1] + 60), 10); glide(web, (a[0] + 20, a[1] + 60), b, 40); web.wait(600); picture("5-over-the-first.png"); press(False); web.wait(1500); l = windows(web); must("dropped on the first window, it is a tab there again", len(l) == 1 and len(l[0]["tabs"]) == 3, str(l)); web.wait(500); picture("6-home-again.png"); print(w.ui("S.tabs.map(t=>t.host).join()"), w.ui("self.kbTrouble||'no trouble'"))
finally:
    press(False)
    try: web.end()
    except Exception as e: print("end:", e)
print("PASS" if not bad else "FAIL", f"drag: {n - len(bad)} of {n}"); sys.exit(bool(bad))
