"""Kladds' interface on real Chromium, without building anything: starts the installed Google Chrome with its web-page window (Webium), an empty profile and no visible window, puts ui/ on it and takes pictures.
    python chromium/try.py [folder for the pictures]      needs playwright"""
import base64, json, shutil, sys, tempfile, time
from pathlib import Path
from playwright.sync_api import sync_playwright
OUT = sys.argv[1] if len(sys.argv) > 1 else tempfile.gettempdir(); D = tempfile.mkdtemp(prefix="kladds-chromium-")
class Web:
    def __init__(s, url="https://en.wikipedia.org/wiki/Web_browser", size="1280,820"):
        s.pw = sync_playwright().start()
        s.c = s.pw.chromium.launch_persistent_context(D, channel="chrome", headless=True, viewport=None, args=["--window-size=" + size, "--enable-features=Webium,WebiumDevTools"], ignore_default_args=["--disable-extensions"])
        s.p = s.c.pages[0]; s.p.goto(url, timeout=20000); s.p.wait_for_timeout(1500); s.b = s.c.new_cdp_session(s.p); s.n = 0; s.got = {}; s.log = []
        t = next(t for t in s.b.send("Target.getTargets", {"filter": [{}]})["targetInfos"] if "webui-browser" in t["url"])
        s.ses = s.b.send("Target.attachToTarget", {"targetId": t["targetId"], "flatten": False})["sessionId"]
        def hear(e): m = json.loads(e["message"]); s.got[m.get("id")] = m
        s.b.on("Target.receivedMessageFromTarget", hear)
    def cdp(s, m, a=None, wait=8):
        s.n += 1; k = s.n; s.b.send("Target.sendMessageToTarget", {"sessionId": s.ses, "message": json.dumps({"id": k, "method": m, "params": a or {}})}); t = time.time()
        while k not in s.got:
            s.p.wait_for_timeout(30)
            if time.time() - t > wait: raise TimeoutError(m)
        r = s.got.pop(k)
        if "error" in r: raise RuntimeError(r["error"])
        return r["result"]
    def ui(s, code):
        r = s.cdp("Runtime.evaluate", {"expression": code, "awaitPromise": True, "returnByValue": True, "userGesture": True})
        return r["result"].get("value") if "exceptionDetails" not in r else "ERR " + str(r["exceptionDetails"].get("exception", {}).get("description", r["exceptionDetails"]))[:500]
    def shot(s, name): open(OUT + "\\" + name, "wb").write(base64.b64decode(s.cdp("Page.captureScreenshot", {"format": "png"})["data"]))
    def end(s): s.c.close(); s.pw.stop(); shutil.rmtree(D, ignore_errors=True)
R = Path(__file__).resolve().parent.parent; r = lambda p: (R / p).read_text(encoding="utf-8")
def dress(w):
    css = r("ui/tokens.css") + r("ui/shell.css") + r("ui/pages.css") + "html,body{margin:0}body.shell{position:fixed;inset:0;background:var(--k-solid)}#panes,.pane,#body{pointer-events:none;background:transparent!important}.poplayer{position:fixed;z-index:50;box-sizing:border-box;padding:14px 20px;visibility:hidden}.poplayer .glass::before{inset:0;filter:none;backdrop-filter:blur(26px) saturate(1.5);background:linear-gradient(color-mix(in srgb,var(--k-glass-top) 74%,transparent),color-mix(in srgb,var(--k-glass-low) 80%,transparent))}#top,#bar,#marks,#side,.pane>*{pointer-events:auto}"
    font = base64.b64encode((R / "ui/BricolageGrotesque.woff2").read_bytes()).decode()
    out = [w.ui("(()=>{const s=new CSSStyleSheet();s.replaceSync(" + json.dumps(css) + ");document.adoptedStyleSheets=[...document.adoptedStyleSheets,s];return 'css'})()"),
           w.ui("(async()=>{const b=Uint8Array.from(atob('" + font + "'),c=>c.charCodeAt(0)),f=new FontFace('Bricolage Grotesque',b,{weight:'200 800'});await f.load();document.fonts.add(f);return 'font'})()"),
           w.ui("(()=>{document.title='Kladds';document.body.className='shell';const add=(tag,id,o={},...k)=>{const e=document.createElement(tag);e.id=id;Object.assign(e,o);e.append(...k);return e};const pa=add('section','paneA',{className:'pane'}),pb=add('section','paneB',{className:'pane',hidden:true});document.body.append(add('header','top',{},add('div','mode'),add('nav','strip'),add('div','win')),add('div','bar'),add('div','marks',{hidden:true}),add('main','body',{},add('div','left',{hidden:true}),add('div','panes',{},pa,add('div','split',{hidden:true}),pb),add('aside','side',{hidden:true})),add('div','live'));return 'body'})()"),
           w.ui(r("chromium/bridge.js") + ";'bridge'")]
    for f in ("base.js", "pops.js"): out.append(w.ui(r("ui/" + f) + "\n;'" + f + "'"))
    out.append(w.ui("kbLayers(Pop);'layers'"))
    out.append(w.ui("\n;".join(r("ui/" + f) for f in ("shell.js", "home.js", "side.js", "pages.js")) + "\n;'shell'"))
    pics = {p.name: "data:image/svg+xml;base64," + base64.b64encode(p.read_bytes()).decode() for p in (R / "brand").glob("*.svg")}
    w.ui("(()=>{const P=" + json.dumps(pics) + ",fix=e=>{const n=(e.getAttribute('src')||'').split('/').pop();if(P[n])e.src=P[n]};const all=()=>document.querySelectorAll('img').forEach(fix);all();new MutationObserver(all).observe(document.body,{childList:true,subtree:true})})()")
    return out
if __name__ == "__main__":
    w = Web(); bad = []
    def must(what, ok): print("ok  " if ok else "FAIL", what); ok or bad.append(what)
    try:
        dress(w); w.p.wait_for_timeout(900); must("the open page is a tab", w.ui("S.tabs.length===1&&S.tabs[0].host==='en.wikipedia.org'"))
        w.ui("act('new',{url:'https://github.com/chromium/chromium'})"); w.p.wait_for_timeout(2500); must("a new tab opens and is in front", w.ui("S.tabs.length===2&&page().url.includes('github.com')"))
        must("the page lies under our bar", w.ui("Math.abs(document.querySelector('webui-browser-app').getBoundingClientRect().top-$('#paneA').getBoundingClientRect().top)<1"))
        w.ui("act('read',{text:'example.com'})"); w.p.wait_for_timeout(1800); must("an address typed goes there", w.ui("page().url==='https://example.com/'"))
        w.ui("act('back')"); w.p.wait_for_timeout(1800); must("back goes back", w.ui("page().url.includes('github.com')"))
        w.ui("modeMenu()"); w.p.wait_for_timeout(700); must("a menu stands over the page", w.ui("getComputedStyle(Pop.docs.menu.body).visibility==='visible'&&Pop.docs.menu.body.innerText.includes('Personal')")); w.shot("page.png"); w.ui("Pop.hide()")
        w.ui("act('select',{id:S.tabs[0].id})"); w.p.wait_for_timeout(700); must("another tab comes to the front", w.ui("page().url.includes('wikipedia')")); w.ui("act('close',{id:S.tabs[1].id})"); w.p.wait_for_timeout(900); must("a tab closes", w.ui("S.tabs.length===1"))
        w.ui("act('new',{})"); w.p.wait_for_timeout(1200); must("a new tab is our start page", w.ui("page().url==='kladds://home'")); w.shot("home.png")
        print("asked for and not there yet:", w.ui("[...new Set(kbUnknown)].join(' ')"))
    finally: w.end()
    print("PASS" if not bad else "FAIL", "chromium:", 9 - len(bad), "of 9"); sys.exit(bool(bad))
