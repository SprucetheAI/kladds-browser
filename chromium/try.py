"""Kladds' interface on real Chromium, without building anything: starts the installed Google Chrome with its web-page window (Webium), an empty profile and no visible window, puts ui/ on it and takes pictures.
    python chromium/try.py [folder for the pictures]      needs playwright"""
import base64, json, os, shutil, sys, tempfile, time
from pathlib import Path
from playwright.sync_api import sync_playwright
OUT = sys.argv[1] if len(sys.argv) > 1 else tempfile.gettempdir(); D = tempfile.mkdtemp(prefix="kladds-chromium-")
R = Path(__file__).resolve().parent.parent; r = lambda p: (R / p).read_text(encoding="utf-8")
class Win:
    """one window of the browser; ui(code) runs in its interface"""
    def __init__(s, web, target): s.w = web; s.target = target; s.ses = web.b.send("Target.attachToTarget", {"targetId": target, "flatten": False})["sessionId"]; s.id = None; s.n = 0; s.got = {}; s.asks = []; s.cdp("Runtime.enable"); s.cdp("Runtime.addBinding", {"name": "kbAsk"})
    def send(s, m, a=None):
        s.n += 1
        try: s.w.b.send("Target.sendMessageToTarget", {"sessionId": s.ses, "message": json.dumps({"id": s.n, "method": m, "params": a or {}})})
        except Exception as e:
            if "No session" not in str(e): raise
            s.w.wins = [w for w in s.w.wins if w is not s]  # its window has been closed
        return s.n
    def cdp(s, m, a=None, wait=12):
        k = s.send(m, a); t = time.time()
        while k not in s.got:
            s.w.pump()
            if time.time() - t > wait: raise TimeoutError(m)
        r = s.got.pop(k)
        if "error" in r: raise RuntimeError(r["error"])
        return r["result"]
    def ui(s, code):
        r = s.cdp("Runtime.evaluate", {"expression": code, "awaitPromise": True, "returnByValue": True, "userGesture": True})
        return r["result"].get("value") if "exceptionDetails" not in r else "ERR " + str(r["exceptionDetails"].get("exception", {}).get("description", r["exceptionDetails"]))[:500]
    def shot(s, name): (Path(OUT) / name).write_bytes(base64.b64decode(s.cdp("Page.captureScreenshot", {"format": "png"})["data"]))
    def mouse(s, kind, x, y, down=True): s.cdp("Input.dispatchMouseEvent", {"type": kind, "x": x, "y": y, "button": "left" if down else "none", "buttons": 1 if down and kind != "mouseReleased" else 0, "clickCount": 1 if kind != "mouseMoved" else 0})
class Web:
    """Chrome itself: windows, and the helper that lends them Chrome's functions"""
    def __init__(s, url="https://en.wikipedia.org/wiki/Web_browser", size="1280,820"):
        s.pw = sync_playwright().start(); s.wins = []
        s.c = s.pw.chromium.launch_persistent_context(D, channel="chrome", headless=not os.environ.get("KB_HEADED"), viewport=None, args=["--window-size=" + size, "--window-position=40,30", "--enable-features=Webium,WebiumDevTools", "--enable-unsafe-extension-debugging"], ignore_default_args=["--disable-extensions"])
        s.c.browser.new_browser_cdp_session().send("Extensions.loadUnpacked", {"path": str(R / "chromium/trial-api")}); s.p = s.c.pages[0]; s.p.goto(url, timeout=20000); s.p.wait_for_timeout(1200); s.h = s.c.service_workers[0]; s.b = s.c.new_cdp_session(s.p)
        def hear(e):
            m = json.loads(e["message"]); w = next((w for w in s.wins if w.ses == e["sessionId"]), None) or s.new
            if m.get("method") == "Runtime.bindingCalled": w.asks.append(json.loads(m["params"]["payload"]))
            elif "id" in m: w.got[m["id"]] = m
        s.new = type("X", (), {"got": {}, "asks": []})(); s.b.on("Target.receivedMessageFromTarget", hear); s.look()
    def look(s):
        """finds windows that are new and dresses them"""
        for t in s.b.send("Target.getTargets", {"filter": [{}]})["targetInfos"]:
            if "webui-browser" in t["url"] and all(w.target != t["targetId"] for w in s.wins):
                w = Win.__new__(Win); w.got = {}; w.asks = []; s.new = w; w.__init__(s, t["targetId"]); w.id = max(x["id"] for x in s.h.evaluate("chrome.windows.getAll()") if all(x["id"] != o.id for o in s.wins)); s.wins.append(w); print("window", w.id, dress(w))
        gone = [w for w in s.wins if w.id not in [x["id"] for x in s.h.evaluate("chrome.windows.getAll()")]]; s.wins = [w for w in s.wins if w not in gone]
    def pump(s, ms=25):
        """what the pages asked for goes to Chrome, what changed in Chrome goes to the pages"""
        for w in list(s.wins):
            while w.asks: a = w.asks.pop(0); r = s.h.evaluate("([p,a])=>lend(p,a)", [a["path"], a["a"]]); w.send("Runtime.evaluate", {"expression": f"kbLent({a['id']},{json.dumps(r)})"})
        for ns in s.h.evaluate("take()"):
            for w in s.wins: w.send("Runtime.evaluate", {"expression": f"self.kbHeard&&kbHeard('{ns}')"})
        s.p.wait_for_timeout(ms) if not s.p.is_closed() else time.sleep(ms / 1000)
    def wait(s, ms): t = time.time(); [s.pump() for _ in iter(lambda: time.time() - t < ms / 1000, False)]
    def end(s): s.c.close(); s.pw.stop(); shutil.rmtree(D, ignore_errors=True)
LEND = "(()=>{let n=0;const w=new Map();self.kbLend=(path,a)=>new Promise((ok,no)=>{w.set(++n,[ok,no]);kbAsk(JSON.stringify({id:n,path,a}))});self.kbLent=(id,r)=>{const p=w.get(id);w.delete(id);'error' in r?p[1](new Error(r.error)):p[0](r.ok)}})();"
def dress(w):
    css = r("ui/tokens.css") + r("ui/shell.css") + r("ui/pages.css") + "html,body{margin:0}body.shell{position:fixed;inset:0;background:var(--k-solid)}#panes,.pane,#body{pointer-events:none;background:transparent!important}.poplayer{position:fixed;z-index:50;box-sizing:border-box;padding:14px 20px;visibility:hidden}.poplayer .glass{backdrop-filter:blur(30px) saturate(1.6);background:linear-gradient(color-mix(in srgb,var(--k-glass-top) 80%,transparent),color-mix(in srgb,var(--k-glass-low) 88%,transparent))}.poplayer .glass::before{display:none}#top,#bar,#marks,#side,.pane>*{pointer-events:auto}"
    font = base64.b64encode((R / "ui/BricolageGrotesque.woff2").read_bytes()).decode()
    out = [w.ui("(()=>{const s=new CSSStyleSheet();s.replaceSync(" + json.dumps(css) + ");document.adoptedStyleSheets=[...document.adoptedStyleSheets,s];return 'css'})()"),
           w.ui("(async()=>{const b=Uint8Array.from(atob('" + font + "'),c=>c.charCodeAt(0)),f=new FontFace('Bricolage Grotesque',b,{weight:'200 800'});await f.load();document.fonts.add(f);return 'font'})()"),
           w.ui("(()=>{document.title='Kladds';document.body.className='shell';const add=(tag,id,o={},...k)=>{const e=document.createElement(tag);e.id=id;Object.assign(e,o);e.append(...k);return e};const pa=add('section','paneA',{className:'pane'}),pb=add('section','paneB',{className:'pane',hidden:true});document.body.append(add('header','top',{},add('div','mode'),add('nav','strip'),add('div','win')),add('div','bar'),add('div','marks',{hidden:true}),add('main','body',{},add('div','left',{hidden:true}),add('div','panes',{},pa,add('div','split',{hidden:true}),pb),add('aside','side',{hidden:true})),add('div','live'));return 'body'})()"),
           w.ui(f"self.kbWindow={w.id};" + LEND + r("chromium/bridge.js") + ";'bridge'")]
    for f in ("base.js", "pops.js"): out.append(w.ui(r("ui/" + f) + "\n;'" + f + "'"))
    out.append(w.ui("kbLayers(Pop);'layers'"))
    out.append(w.ui("\n;".join(r("ui/" + f) for f in ("shell.js", "home.js", "side.js", "pages.js")) + "\n;self.kbPlace=()=>place();'shell'"))
    pics = {p.name: "data:image/svg+xml;base64," + base64.b64encode(p.read_bytes()).decode() for p in (R / "brand").glob("*.svg")}
    w.ui("(()=>{const P=" + json.dumps(pics) + ",fix=e=>{const n=(e.getAttribute('src')||'').split('/').pop();if(P[n])e.src=P[n]};const all=()=>document.querySelectorAll('img').forEach(fix);all();new MutationObserver(all).observe(document.body,{childList:true,subtree:true})})()")
    return out
if __name__ == "__main__":
    web = Web(); w = web.wins[0]; bad = []; n = 0; U = lambda c: w.ui(c)
    def must(what, code, wait=6):
        """true at once or within a few seconds"""
        global n
        n += 1; t = time.time(); r = None
        while time.time() - t < wait:
            r = w.ui(code)
            if r is True: print("ok  ", what); return
            web.wait(150)
        print("FAIL", what, "|", str(r)[:200]); bad.append(what)
    try:
        must("the open page is a tab", "S.tabs.length===1&&S.tabs[0].host==='en.wikipedia.org'")
        U("act('new',{url:'https://github.com/chromium/chromium'})"); must("a new tab opens and is in front", "S.tabs.length===2&&page().url.includes('github.com')")
        must("the page lies under our bar", "Math.abs(document.querySelector('webui-browser-app').getBoundingClientRect().top-$('#paneA').getBoundingClientRect().top)<1")
        U("act('read',{text:'example.com'})"); must("an address typed goes there", "page().url==='https://example.com/'&&!nowTab().loading"); U("act('back')"); must("back goes back", "page().url.includes('github.com')")
        U("act('mark',{url:page().url,title:'Chromium'})"); must("the star keeps a bookmark", "!!page().mark&&marks.bar.some(m=>m.title==='Chromium')")
        U("act('group',{ids:[S.tabs[0].id],hue:262,name:'Reading'})"); must("a group with a name and colour", "S.groups[0]?.name==='Reading'&&S.groups[0].hue===262&&S.tabs.some(t=>t.group===S.groups[0].id)")
        U("act('new',{url:'https://news.ycombinator.com/'})"); must("three tabs", "S.tabs.length===3&&page().url.includes('ycombinator')&&!nowTab().loading"); U("modeMenu()"); web.wait(500); w.shot("page.png"); U("Pop.hide()")
        U("act('tab',{id:S.active,to:'pin',on:true})"); must("a tab is pinned", "S.tabs[0].pin&&S.tabs[0].host==='news.ycombinator.com'"); U("act('tab',{id:S.active,to:'mute'})"); must("a tab is muted", "S.tabs[0].muted"); U("act('tab',{id:S.active,to:'pin',on:false})"); must("and let go again", "!S.tabs.some(t=>t.pin)")
        U("act('zoom',{by:1.25})"); must("the page gets larger", "page().zoom===1.25"); U("act('zoom',{})"); must("and normal again", "page().zoom===1")
        U("act('split',{id:S.tabs.find(t=>t.host==='github.com').id})"); must("two pages side by side", "!!S.split&&!!S.other"); must("both pages are drawn, half and half", "(()=>{const v=[...document.querySelector('webui-browser-app').shadowRoot.querySelector('#contentRegion').webviews.values()].map(v=>[v,v.getBoundingClientRect()]).filter(([v,r])=>getComputedStyle(v).visibility==='visible'&&r.width>300);return v.length===2&&v.some(([v])=>v.tabId===document.querySelector('webui-browser-app').shadowRoot.querySelector('#contentRegion').activeWebview.tabId)&&Math.abs(v[0][1].width-v[1][1].width)<14&&v[0][1].left!==v[1][1].left})()"); web.wait(900); w.shot("split.png"); U("act('split',{})"); must("and one again", "!S.split")
        U("act('close',{id:S.active})"); must("a tab closes", "S.tabs.length===2&&S.closed>0"); U("act('reopen',{})"); must("and comes back", "S.tabs.length===3")
        U("act('later',{id:S.tabs.find(t=>t.host==='news.ycombinator.com').id})"); must("a tab is kept for later", "S.tabs.length===2&&S.laterN===1"); U("ask('laterlist').then(l=>act('lateropen',{id:l[0].items[0].id}))"); must("and opened again", "S.tabs.length===3&&S.laterN===0")
        must("history finds a page", "ask('history',{q:'wikipedia',from:0}).then(l=>l.length>0&&l[0].url.includes('wikipedia'))"); must("typing suggests what was seen", "ask('guess',{q:'example'}).then(g=>g.seen.length>0)"); must("the site's cookies are counted", "ask('site').then(s=>typeof s.cookies==='number'&&s.secure)")
        U("ownPage('history')"); must("our own history page opens", "page().url==='kladds://history'"); web.wait(700); w.shot("history.png"); U("act('new',{})"); must("a new tab is our start page", "page().url==='kladds://home'"); web.wait(500); w.shot("home.png")
        U("act('window',{id:S.tabs.find(t=>t.host==='github.com').id})"); must("a tab moves to a window of its own", "S.tabs.every(t=>t.host!=='github.com')"); web.wait(900); web.look(); web.wait(700); n += 1; o = web.wins[-1]
        if len(web.wins) == 2 and o.ui("S.tabs.length===1&&S.tabs[0].host==='github.com'") is True: print("ok   the new window has our interface and the tab"); o.shot("second.png")
        else: print("FAIL the second window", len(web.wins), o.ui("JSON.stringify([S.tabs.map(t=>t.url),self.kbTrouble])")); bad.append("second")
        print("asked for and not there yet:", U("[...new Set(kbUnknown)].join(' ')"), "| trouble:", U("self.kbTrouble||'none'"))
    finally: web.end()
    print("PASS" if not bad else "FAIL", f"chromium: {n - len(bad)} of {n}"); sys.exit(bool(bad))
