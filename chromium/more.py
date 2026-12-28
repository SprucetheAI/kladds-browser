"""The second list: downloads, private window, sleep, clearing, bookmarks manager, extensions. Everything happens in an empty profile against a small server of our own.
    python chromium/more.py [folder for the pictures]
Downloads are only tried on GitHub's machines: on a person's PC a download manager (IDM) takes them from Chrome and opens its own windows on their screen."""
import http.server, importlib, json, os, shutil, sys, tempfile, threading, time
from pathlib import Path
sys.path.insert(0, str(Path(__file__).resolve().parent)); T = importlib.import_module("try"); BIG = 6_000_000


class Here(http.server.BaseHTTPRequestHandler):
    def log_message(s, *a): pass
    def do_GET(s):
        if s.path.startswith("/file"):
            a = int((s.headers.get("Range") or "bytes=0-").split("=")[1].split("-")[0]); s.send_response(206 if a else 200)
            for k, v in {"Content-Type": "application/octet-stream", "Content-Disposition": "attachment; filename=kladds-test.bin", "Accept-Ranges": "bytes", "ETag": '"1"', "Content-Length": BIG - a, **({"Content-Range": f"bytes {a}-{BIG - 1}/{BIG}"} if a else {})}.items(): s.send_header(k, str(v))
            s.end_headers()
            try:
                while a < BIG: k = min(60_000, BIG - a); s.wfile.write(b"k" * k); a += k; time.sleep(.03)
            except OSError: pass
            return
        body = f"<title>Test {s.path}</title><h1>{s.path}</h1>".encode(); s.send_response(200); s.send_header("Content-Type", "text/html"); s.send_header("Content-Length", str(len(body)))
        if s.path == "/cookie": s.send_header("Set-Cookie", "taste=chocolate; Max-Age=9999"); s.send_header("Set-Cookie", "size=big")
        s.end_headers(); s.wfile.write(body)


srv = http.server.ThreadingHTTPServer(("127.0.0.1", 0), Here); srv.daemon_threads = True; threading.Thread(target=srv.serve_forever, daemon=True).start(); AT = f"http://127.0.0.1:{srv.server_port}"
DOWN = tempfile.mkdtemp(prefix="kladds-chromium-down-"); X = Path(tempfile.mkdtemp(prefix="kladds-chromium-ext-")); (X / "manifest.json").write_text(json.dumps({"manifest_version": 3, "name": "A small extension", "version": "1"}))
web = T.Web(url=AT + "/one"); w = web.wins[0]; bad = []; n = 0; U = w.ui; H = lambda c: web.h.evaluate(c)
def must(what, code, wait=8, here=True):
    """true at once or within a few seconds; here = asked in our interface, else in Chrome itself"""
    global n
    n += 1; t = time.time(); r = None
    while time.time() - t < wait:
        r = U(code) if here else H(code)
        if r is True: print("ok  ", what, flush=True); return
        web.wait(150)
    print("FAIL", what, "|", str(r)[:300], flush=True); bad.append(what)


DL = "chrome.downloads.search({orderBy:['-startTime'],limit:1}).then(([d])=>!!d&&(%s))"
try:
    cdp = web.c.browser.new_browser_cdp_session(); cdp.send("Extensions.loadUnpacked", {"path": str(X)}); cdp.send("Browser.setDownloadBehavior", {"behavior": "allow", "downloadPath": str(DOWN)})  # playwright catches downloads otherwise
    if os.environ.get("GITHUB_ACTIONS") == "true":
        U(f"act('getdown',{{url:'{AT}/file'}})"); must("a download starts", DL % "d.state==='in_progress'&&d.bytesReceived>0", here=False); ID = H("chrome.downloads.search({orderBy:['-startTime'],limit:1}).then(l=>l[0].id)")
        U(f"act('downloads',{{id:{ID},to:'pause'}})"); must("it pauses", DL % "d.paused", here=False); U("downloads()"); web.wait(500); w.shot("downloads.png"); U("Pop.hide()")
        U(f"act('downloads',{{id:{ID},to:'go'}})"); must("goes on", DL % "!d.paused", here=False); must("and arrives whole", DL % f"d.state==='complete'&&d.fileSize==={BIG}", 20, here=False)
        U(f"act('getdown',{{url:'{AT}/file2'}})"); must("a second one", DL % f"d.id!=={ID}&&d.state==='in_progress'", here=False); I2 = H("chrome.downloads.search({orderBy:['-startTime'],limit:1}).then(l=>l[0].id)"); U(f"act('downloads',{{id:{I2},to:'stop'}})"); must("is stopped", DL % "d.state==='interrupted'", here=False)
        U("act('getdown',{url:'https://codeload.github.com/SprucetheAI/kladds-browser/zip/refs/heads/claude/KBROWSER-1228'})"); must("a real one from the internet, with its own name", DL % "d.state==='complete'&&d.filename.endsWith('.zip')&&d.fileSize>1e5", 15, here=False)
        U("act('downloads',{to:'clear'})"); must("the list is emptied", "chrome.downloads.search({}).then(l=>l.length===0)", here=False)
    else: print("--   downloads: left out, they are tried on GitHub")
    U(f"act('read',{{text:'{AT}/cookie'}})"); must("the site leaves two cookies", "ask('cookies',{}).then(l=>l.length===2)"); U("act('cookies',{drop:'size'})"); must("one is taken away", "ask('cookies',{}).then(l=>l.length===1&&l[0].name==='taste')")
    U(f"act('read',{{text:'{AT}/two'}})"); must("another page", "page().url.endsWith('/two')"); U("act('forgetsite')"); must("the site is forgotten", "ask('cookies',{}).then(l=>l.length===0)")
    must("history has the site", "ask('history',{q:'127.0.0.1',from:0}).then(l=>l.length>=2)"); U(f"act('forget',{{url:'{AT}/two'}})"); must("one page is forgotten", "ask('history',{q:'127.0.0.1',from:0}).then(l=>l.length>0&&!l.some(x=>x.url.endsWith('/two')))")
    U("act('clear',{kinds:['history','cookies','cache'],since:0})"); must("everything is cleared", "ask('history',{q:'',from:0}).then(l=>l.length===0)", 15)
    U(f"act('new',{{url:'{AT}/three'}})"); must("a new tab", "S.tabs.length===2&&page().url.endsWith('/three')"); U("(async()=>{act('select',{id:S.tabs[0].id});await new Promise(r=>setTimeout(r,60));await act('sleepall').catch(()=>0)})()")  # at once: the tab just chosen must not go to sleep
    must("the first is in front", "S.tabs[0].on"); must("the page in front stays awake", "S.tabs[0].on&&S.tabs[0].state==='live'"); must("the other tab sleeps", "chrome.tabs.query({discarded:true}).then(l=>l.length===1)", here=False); must("and our row knows it", "S.tabs.some(t=>t.state==='asleep'||t.state==='sleep')"); print("     states:", U("S.tabs.map(t=>t.state).join()"))
    U("act('select',{id:S.tabs.find(t=>!t.on).id})"); must("a click wakes it", "chrome.tabs.query({discarded:true}).then(l=>l.length===0)", here=False)
    U("ask('markset',{in:'bar',title:'Work things'}).then(id=>self.F=id)"); must("a folder on the bar", "marks.bar.some(m=>m.title==='Work things')"); U(f"act('mark',{{url:'{AT}/three',title:'Three',in:F}})"); must("a bookmark in it", "JSON.stringify(marks.bar.find(m=>m.title==='Work things')).includes('/three')")
    U("act('markset',{id:F,title:'Work'})"); must("the folder gets another name", "marks.bar.some(m=>m.title==='Work')"); U("ownPage('bookmarks')"); must("the bookmarks page opens", "page().url==='kladds://bookmarks'"); web.wait(700); w.shot("bookmarks.png"); U("act('markset',{id:F,drop:true})"); must("the folder is removed", "marks.bar.length===0")
    must("extensions are listed", "ask('ext',{to:'list'}).then(l=>l.some(x=>x.about.name==='A small extension'&&x.on))"); U("ask('ext',{to:'list'}).then(l=>act('ext',{to:'on',id:l.find(x=>x.about.name==='A small extension').id,on:false}))"); must("one is switched off", "chrome.management.getAll().then(l=>l.find(x=>x.name==='A small extension').enabled===false)", here=False); must("our list knows it by itself", "exts.length===1&&!exts[0].on"); U("ownPage('extensions')"); web.wait(600); must("the page shows it off", "document.querySelector('.own .sw').getAttribute('aria-checked')==='false'"); w.shot("extensions-off.png"); H("chrome.management.getAll().then(l=>chrome.management.setEnabled(l.find(x=>x.name==='A small extension').id,true))"); must("switched on elsewhere, the page follows", "document.querySelector('.own .sw').getAttribute('aria-checked')==='true'"); U("act('ext',{to:'pin',id:exts[0].id,on:false})"); must("it leaves the bar", "extBox.children.length===0"); U("act('ext',{to:'pin',id:exts[0].id,on:true})"); must("and is back", "extBox.children.length===1"); web.wait(400); w.shot("extensions.png"); U("act('ext',{to:'drop',id:exts[0].id})"); web.wait(1200); print("     removed:", U("exts.length===0"))
    U("ownPage('settings')"); web.wait(900); w.shot("settings.png");
    was = len([t for t in web.b.send("Target.getTargets", {"filter": [{}]})["targetInfos"] if "webui-browser" in t["url"]]); U("act('window',{secret:true})"); web.wait(1500); l = [t for t in web.b.send("Target.getTargets", {"filter": [{}]})["targetInfos"] if "webui-browser" in t["url"]]; n += 1
    if len(l) == was + 1 and len({t.get("browserContextId") for t in l}) == 2: print("ok   a private window opens, apart from the others")
    else: print("FAIL the private window", was, len(l), len({t.get("browserContextId") for t in l})); bad.append("private")
    print("asked for and not there yet:", U("[...new Set(kbUnknown)].join(' ')"), "| trouble:", U("self.kbTrouble||'none'"))
finally: web.end(); shutil.rmtree(X, ignore_errors=True); shutil.rmtree(DOWN, ignore_errors=True)
print("PASS" if not bad else "FAIL", f"more: {n - len(bad)} of {n}"); sys.exit(bool(bad))
