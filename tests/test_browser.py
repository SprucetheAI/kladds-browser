#!/usr/bin/env python
"""Drives the real browser on a trial copy with its own data, against small pages served from this file. No page outside this PC is opened.
python tests/test_browser.py [folder of the build] [only: words of check names]     needs playwright
The window opens on the second screen (KLADDS_BROWSER_SIZE), never takes the focus, and nothing uses the real mouse or keyboard."""
import atexit, http.server, json, os, shutil, subprocess, sys, tempfile, threading, time, traceback, urllib.request
from pathlib import Path
from playwright.sync_api import sync_playwright
HERE = Path(__file__).resolve().parent
EXE = Path(sys.argv[1] if len(sys.argv) > 1 else HERE.parent / "out") / "Kladds Browser.exe"
ONLY = sys.argv[2:]; PORT = 9381; WEB = 47811
PAGES = {
    "/": "<title>One</title><h1>One</h1><a id=two href=/two>two</a><p>apple banana apple</p><div style='height:4000px'></div>",
    "/two": "<title>Two</title><h1>Two</h1><a id=blank href=/three target=_blank>three</a><button id=pop onclick=\"setTimeout(()=>window.open('/ad'),1500)\">p</button>",
    "/three": "<title>Three</title><h1>Three</h1>",
    "/ad": "<title>Ad</title>",
    "/pushy": "<title>Pushy</title><script>setTimeout(()=>window.open('/ad'),500)</script>",
    "/login": "<title>Login</title><form method=post action=/in><input id=u name=user autocomplete=username><input id=p name=pass type=password autocomplete=current-password><button id=go>Sign in</button></form>",
    "/form": "<title>Form</title><textarea id=t></textarea>",
    "/ask": "<title>Ask</title><button id=g onclick=\"navigator.geolocation.getCurrentPosition(()=>document.title='where',e=>document.title='no'+e.code)\">g</button><button id=n onclick=1>n</button><script>Notification.requestPermission().then(r=>document.body.dataset.n=r)</script>",
    "/shop": "<title>Shop</title><h1>Boots</h1><p>Brown boots, 40 euro.</p><button id=b onclick=\"document.title='bought'\">Buy now</button><a href=/two>More</a>",
}
class Quiet(http.server.ThreadingHTTPServer):
    def handle_error(self, *a): pass
class Web(http.server.BaseHTTPRequestHandler):
    def log_message(self, *a): pass
    def send(self, b, kind="text/html; charset=utf-8", **more):
        self.send_response(200); self.send_header("Content-Type", kind); self.send_header("Content-Length", str(len(b)))
        for k, v in more.items(): self.send_header(k.replace("_", "-"), v)
        self.end_headers(); self.wfile.write(b)
    def do_GET(self):
        p = self.path.split("?")[0]
        if p == "/file": return self.send(b"x" * 70000, "application/octet-stream", Content_Disposition="attachment; filename=small.bin")
        if p == "/cookie": return self.send(("<title>C</title>" + (self.headers.get("Cookie") or "none")).encode(), Set_Cookie="who=me; Max-Age=9999")
        if p in PAGES: return self.send(PAGES[p].encode())
        self.send_response(404); self.end_headers()
    def do_POST(self): self.rfile.read(int(self.headers.get("Content-Length") or 0)); self.send(b"<title>Inside</title><h1>Welcome</h1>")

class Browser:
    def __init__(self, data): self.data = data; self.p = None
    def env(self): return {**os.environ, "KLADDS_BROWSER_TRIAL": str(self.data), "KLADDS_BROWSER_FLAGS": f"--remote-debugging-port={PORT}", "KLADDS_BROWSER_SIZE": os.environ.get("KLADDS_BROWSER_SIZE", "1920,-489,1080,1000"), "KLADDS_BROWSER_HELLO": "yes"}
    def start(self, pw):
        import socket
        for _ in range(40):
            with socket.socket() as k:
                if k.connect_ex(("127.0.0.1", PORT)): break
            time.sleep(.25)
        else: raise SystemExit(f"port {PORT} is taken: a browser of an earlier run is still there")
        self.p = subprocess.Popen([str(EXE)], env=self.env()); t = time.time(); atexit.register(self.end)
        while True:
            try:
                if any(x["url"].endswith("/shell.html") for x in json.load(urllib.request.urlopen(f"http://127.0.0.1:{PORT}/json", timeout=2))): break
            except OSError: pass
            if time.time() - t > 20: raise SystemExit("the browser did not start")
            time.sleep(.1)
        self.b = pw.chromium.connect_over_cdp(f"http://127.0.0.1:{PORT}"); self.s = self.page("/shell.html"); self.s.on("pageerror", lambda e: errors.append(str(e))); self.until("typeof S!=='undefined'&&S.tabs.length>0")
    def page(self, end, secs=10):
        t = time.time()
        while time.time() - t < secs:
            for c in self.b.contexts:
                for p in c.pages:
                    if p.url.endswith(end): return p
            self.wait(.1)
        raise AssertionError("no page " + end)
    def wait(self, s): self.b.contexts[0].pages[0].wait_for_timeout(s * 1000)
    def js(self, code, arg=None): return self.s.evaluate(code, arg)
    def until(self, code, secs=10):
        t = time.time()
        while time.time() - t < secs:
            if self.js(code): return True
            self.wait(.1)
        raise AssertionError("never came true: " + code)
    def open(self, path, **more): i = self.js("d=>act('new',d)", {"url": f"http://localhost:{WEB}{path}", **more}); self.until(f"!!tabOf('{i}')"); return i, self.page(f":{WEB}{path}")
    def pop(self, word): self.until(f"(Pop.docs.menu?.body.innerText||'').includes({json.dumps(word)})")
    def press(self, word): self.js("w=>{const b=[...Pop.docs.menu.querySelectorAll('button')].find(b=>(b.innerText||b.ariaLabel||'').split('\\n').some(l=>l.trim().startsWith(w))||b.ariaLabel===w);if(!b)throw new Error('no button '+w);b.click()}", word)
    def end(self):
        subprocess.run(["taskkill", "/PID", str(self.p.pid), "/T", "/F"], capture_output=True)
    def quit(self): self.js("tell('win',{to:'close',sure:true})"); self.p.wait(15)

errors, checks = [], []
def check(f): checks.append(f); return f

@check
def opens_goes_back_and_forward(b):
    i, p = b.open("/"); b.until("page().url.endsWith(':47811/')"); p.click("#two"); b.until("nowTab().title==='Two'"); b.until("page().back"); b.js("act('back')"); b.until("nowTab().title==='One'"); b.js("act('forward')"); b.until("nowTab().title==='Two'")
@check
def a_tab_is_one_page(b):
    i, p = b.open("/three?once"); b.wait(1); n = [x for x in json.load(urllib.request.urlopen(f"http://127.0.0.1:{PORT}/json")) if x["url"].endswith("/three?once")]; assert len(n) == 1, len(n)
@check
def link_in_a_new_tab_stands_beside_its_parent(b):
    i, p = b.open("/two?link"); n = b.js("S.tabs.length"); p.click("#blank"); b.until(f"S.tabs.length==={n + 1}"); b.until(f"S.tabs[S.tabs.findIndex(t=>t.id==='{i}')+1]?.title==='Three'")
@check
def windows_nobody_asked_for_stay_shut(b):
    i, p = b.open("/pushy"); b.wait(1.5); assert not b.js("S.tabs.some(t=>t.url.endsWith('/ad'))"); b.until("page().popups>0"); b.js("popups(bShield)"); b.pop("Allow on this page"); b.js("Pop.hide()")
@check
def closes_and_reopens(b):
    i, p = b.open("/three?r"); b.js("i=>act('close',{id:i})", i); b.until(f"!tabOf('{i}')"); b.js("act('reopen')"); b.until("S.tabs.some(t=>t.url.endsWith('/three?r'))")
@check
def address_row_finds_and_goes(b):
    b.js("act('new')"); b.until("page().url==='kladds://home'"); b.js("edit('')"); b.s.keyboard.type("localhost:47811/thr"); b.until("Pop.now?.key==='guess'"); b.s.keyboard.type("ee?typed"); b.wait(.2); b.s.keyboard.press("Enter"); b.until("nowTab().url.endsWith('/three?typed')"); b.until("!pill.classList.contains('edit')")
@check
def home_field_finds_and_goes(b):
    b.js("act('new')"); b.until("page().url==='kladds://home'&&!!document.querySelector('.home .find input')"); b.js("done()"); b.s.click(".home .find input"); b.s.keyboard.type("localhost:47811/two?home"); b.s.keyboard.press("Enter"); b.until("nowTab().url.endsWith('/two?home')")
@check
def two_pages_side_by_side(b):
    i, p = b.open("/?left"); j, q = b.open("/three?right"); b.js("i=>act('split',{id:i})", i); b.until("!!S.split&&!$('#paneB').hidden"); b.wait(.6); w = [p.evaluate("innerWidth"), q.evaluate("innerWidth")]; assert all(300 < x < 700 for x in w), w; b.js("act('split',{})"); b.until("!S.split")
@check
def sleeping_tab_frees_its_process_and_comes_back_where_it_was(b):
    i, p = b.open("/?sleep"); p.evaluate("scrollTo(0,1500)"); b.open("/three?other"); b.wait(.5); b.js("i=>act('tab',{id:i,to:'sleep'})", i); b.until(f"!tabOf('{i}').on"); assert not any(x.url.endswith("/?sleep") for c in b.b.contexts for x in c.pages); b.js("i=>act('select',{id:i})", i); q = b.page("/?sleep"); b.wait(1.2); y = q.evaluate("scrollY"); assert abs(y - 1500) < 60, y
@check
def typed_words_keep_a_tab_awake(b):
    i, p = b.open("/form"); p.click("#t"); p.keyboard.type("hello"); b.wait(.4); b.open("/three?x"); b.wait(.3); b.js("act('sleepall')"); b.wait(.8); assert b.js(f"tabOf('{i}').on"), "it was put to sleep with unsent words"; b.js("i=>act('close',{id:i})", i)
@check
def modes_have_their_own_logins(b):
    b.open("/cookie"); b.open("/cookie?again"); b.until("S.tabs.some(t=>t.url.endsWith('/cookie?again'))"); assert "who=me" in b.page("/cookie?again").content(); b.js("act('mode',{id:'personal'})"); b.until("S.mode==='personal'"); i, p = b.open("/cookie?personal"); assert "none" in p.content(), p.content(); j = b.js("act('new',{url:'http://localhost:47811/cookie?lent',login:'work'})"); assert "who=me" in b.page("/cookie?lent").content(); b.js("act('mode',{id:'work'})"); b.until("S.mode==='work'")
@check
def a_mode_survives_its_first_tab_closed_at_once(b):
    b.js("(async()=>{for(const m of S.modes.filter(m=>!['work','personal'].includes(m.id)).slice(0,1)){await act('mode',{id:m.id});const i=await act('new',{url:'http://localhost:47811/three?gone'});setTimeout(()=>act('close',{id:i}),60)}})()"); b.wait(1); t = time.time(); b.js("act('new',{url:'http://localhost:47811/three?after'})"); b.page("/three?after", 15); b.until("nowTab().on&&nowTab().state==='live'"); b.js("act('mode',{id:'work'})"); b.until("S.mode==='work'")
@check
def private_leaves_nothing(b):
    b.js("act('mode',{id:'secret'})"); b.until("S.secret"); i, p = b.open("/three?secret"); assert "secret" not in json.dumps(b.js("ask('history',{q:'secret',from:0})")); b.js("act('closemany',{ids:S.tabs.map(t=>t.id)})"); b.js("act('mode',{id:'work'})"); b.until("!S.secret"); b.wait(.5); s = (b.data / "state.json"); assert not s.exists() or "?secret" not in s.read_text(encoding="utf-8")
@check
def bookmarks_history_and_find(b):
    i, p = b.open("/?find"); k = b.js("act('mark',{url:page().url,title:'My mark',in:'bar'})"); b.until("document.querySelector('#marks .mark')?.innerText.includes('My mark')"); b.until("!!page().mark"); b.js("k=>act('markset',{id:k,drop:true})", k); b.until("!page().mark"); r = b.js("ask('find',{q:'apple'})"); assert r["all"] == 2, r; b.js("tell('find',{q:''})"); assert any(x["url"].endswith("/?find") for x in b.js("ask('history',{q:'47811',from:0})"))
@check
def small_download_lands_in_the_list(b):
    b.open("/two?d"); b.js("act('new',{url:'http://localhost:47811/file'})"); b.until("downs.some(d=>d.name.startsWith('small')&&d.state==='done')", 15); b.js("downloads()"); b.pop("small"); b.js("Pop.hide()")
@check
def permission_is_asked_in_the_shell_and_bell_is_quiet(b):
    i, p = b.open("/ask"); b.until("!!bells[S.active]"); p.click("#g"); b.pop("know where you are"); b.press("Never"); b.wait(.5); assert p.title() == "no1", p.title()
@check
def password_is_offered_kept_and_filled(b):
    i, p = b.open("/login"); b.wait(.5); p.click("#u"); p.keyboard.type("ada"); p.click("#p"); p.keyboard.type("pass-1815"); p.click("#go"); b.pop("Keep the password"); b.press("Keep"); b.wait(.6); b.wait(1.5); assert "pass-1815" not in "".join(f.read_text(errors="ignore") for f in b.data.glob("*.json")), "the password lies open in a file"
    j, q = b.open("/login?again"); b.wait(.5); r = q.locator("#u").bounding_box(); b.wait(.5); q.mouse.click(r["x"] + r["width"] - 5 - min(28, max(16, r["height"] - 6)) / 2, r["y"] + r["height"] / 2); b.pop("ada"); b.press("ada"); b.wait(.8); assert q.evaluate("document.querySelector('#p').value") == "pass-1815", "not filled"
@check
def right_click_menu(b):
    i, p = b.open("/two?menu"); p.click("#blank", button="right"); b.pop("Open beside"); b.press("Open beside"); b.until("!!S.split"); b.js("act('split',{})"); b.until("!S.split")
@check
def pages_cannot_reach_the_shell(b):
    i, p = b.open("/three?spy"); r = p.evaluate("fetch('https://kladds.browser/shell.js').then(r=>'got '+r.status,e=>'no')"); assert r == "no", r; assert p.evaluate("typeof chrome.webview==='undefined'||!chrome.webview.hostObjects||typeof ask") in (True, "undefined"); before = b.js("S.tabs.length"); p.evaluate("try{chrome.webview.postMessage({what:'closemany',d:{ids:[]}})}catch(e){}"); p.evaluate("location.href='kladds://settings'"); b.wait(.6); assert b.js("S.tabs.length") == before and p.url.endswith("/three?spy")
@check
def page_that_is_not_there_says_so_plainly(b):
    b.js("act('new',{url:'http://localhost:47899/'})"); b.until("document.querySelector('#paneA .lost')?.innerText.match(/cannot be reached|broke off/)", 15)
@check
def zoom_is_kept_per_site(b):
    i, p = b.open("/three?zoom"); b.js("act('zoom',{by:1.5})"); b.until("Math.abs(page().zoom-1.5)<.01"); b.js("act('zoom',{})"); b.until("Math.abs(page().zoom-1)<.01")
@check
def ai_reads_and_asks_before_it_buys(b):
    b.js("act('set.aiLocal',{to:true})"); b.js("act('set.ai',{to:true})"); b.wait(.5); m = subprocess.Popen([str(EXE), "--mcp"], env=b.env(), stdin=subprocess.PIPE, stdout=subprocess.PIPE, text=True, encoding="utf-8"); out = []; threading.Thread(target=lambda: [out.append(json.loads(l)) for l in m.stdout if l.strip()], daemon=True).start(); n = [0]
    def call(method, params, wait=True):
        n[0] += 1; k = n[0]; m.stdin.write(json.dumps({"jsonrpc": "2.0", "id": k, "method": method, "params": params}) + "\n"); m.stdin.flush(); t = time.time()
        while wait and time.time() - t < 20:
            r = next((x for x in out if x.get("id") == k), None)
            if r: return json.dumps(r)
            b.wait(.05)
        assert not wait, "no answer to " + method; return k
    try:
        call("initialize", {"protocolVersion": "2025-06-18", "capabilities": {}, "clientInfo": {"name": "test", "version": "1"}}); r = call("tools/call", {"name": "open", "arguments": {"url": "http://localhost:47811/shop"}}); assert "Boots" in r or "Boots" in call("tools/call", {"name": "read", "arguments": {}}), r; b.until("!bAi.hidden"); f = call("tools/call", {"name": "find", "arguments": {"text": "Buy"}}); import re; print(f[:300]); ref = re.search(r"\[(e\d+)\b", json.loads(f)["result"]["content"][0]["text"]).group(1); k = call("tools/call", {"name": "click", "arguments": {"ref": ref}}, False); b.pop("Buy now"); b.press("No"); b.wait(1); r = next(x for x in out if x.get("id") == k); assert "said no" in json.dumps(r), r; assert b.js("ai.tabs[0].title") == "Shop"
    finally: m.kill(); b.js("act('set.ai',{to:false})")
@check
def everything_is_there_after_a_restart(b, pw=None):
    i, p = b.open("/three?stay"); b.wait(.5); n = b.js("S.tabs.filter(t=>!t.url.startsWith('kladds')).length"); b.quit(); b.start(PW[0]); assert b.js("S.tabs.filter(t=>!t.url.startsWith('kladds')).length") == n; assert b.js("S.tabs.filter(t=>t.on).length") <= 2, "all tabs woke up at the start"; b.until("page().url.endsWith('/three?stay')")

PW = []
def main():
    web = Quiet(("127.0.0.1", WEB), Web); threading.Thread(target=web.serve_forever, daemon=True).start(); data = Path(tempfile.mkdtemp(prefix="kladds-browser-test-")); bad = 0; done = 0; t0 = time.time()
    with sync_playwright() as pw:
        PW.append(pw); b = Browser(data)
        try:
            b.start(pw)
            for f in checks:
                if ONLY and not any(o in f.__name__ for o in ONLY): continue
                t = time.time(); done += 1
                try: f(b); print(f"ok    {f.__name__}  {time.time() - t:.1f}s", flush=True)
                except Exception as x: bad += 1; print(f"FAIL  {f.__name__}: {(str(x) or traceback.format_exc().split('assert')[-1][:90]).splitlines()[0][:300]} | {b.js('JSON.stringify([S.active,S.split,S.focus,S.tabs.length,nowTab(),S.page])')[:900]}", flush=True); b.js("Pop.hide()")
        finally: b.end(); time.sleep(.6)
    log = data / "log.txt"
    if errors: print("page errors:", *errors[:8], sep="\n  ")
    if bad and log.exists(): print(log.read_text(encoding="utf-8")[-1500:])
    shutil.rmtree(data, ignore_errors=True); print(f"{'PASS' if not bad and not errors else 'FAIL'} browser: {done - bad} of {done} in {time.time() - t0:.0f} s"); return bool(bad or errors)
if __name__ == "__main__": sys.exit(main())
