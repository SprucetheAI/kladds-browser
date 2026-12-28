// Finds the fields where people sign in, puts a small key in them, fills when the host says so, and tells the host what was typed.
// Runs after agent.js in the page's separate script world. It never fills by itself and never draws a name or a password into the page.
//   out: kb.emit("keys",  { rect: { x, y, width, height }, kind: "in" | "up" | "change" | "code", field: "user" | "pass" | "new" | "code" })  the key was clicked; rect is in this frame's CSS pixels
//        kb.emit("login", { user, pass, kind: "in" | "up" | "change" })  once for each new pair
//   in:  kb.on.fill({ user, pass, code, fresh }) gives { user, pass, code } as true or false; fresh: a newly made password, for the "new password" fields
(function () {
  "use strict";
  // ---- thinking, without a page (tests/keys_test.cs runs this part in node)
  const plain = s => (s || "").replace(/([a-z])([A-Z])/g, "$1 $2").toLowerCase().replace(/[^a-z0-9\u00df-\u024f]+/g, " ").trim();
  const isCard = /\b(cvv|cvc|csc|card)\b/, isNew = /\b(new|confirm|confirmation|repeat|retype|re enter|again|verify|choose|create|ny|nytt|bekr\u00e4fta|upprepa|neues|wiederholen|nouveau|nueva)\b/;
  const isCode = /\b(otp|totp|2fa|mfa|one ?time|verification code|security code|auth\w* code|login code|sms code|passcode|eng\u00e5ngskod|verifieringskod)\b/, isOther = /\b(search|query|promo|coupon|discount|gift|zip|postal|postcode|captcha|newsletter|subscribe)\b/;
  const isUser = /\b(user|user ?name|user ?id|login|log ?in|sign ?in|e ?mail|mail|account|identifier|phone|mobile|member|e ?post|anv(a|\u00e4)ndar\w*|kund\w*|personn\w*|benutzer\w*|usuario|identifiant)\b/;
  const inWords = /\b(log ?in|log on|sign ?in|logga in|anmelden|einloggen|connexion|se connecter|iniciar sesi\S*|accedi|entrar|inloggen|logg inn|log ind)\b/, upWords = /\b(sign ?up|register|registr\w*|create|join|skapa|bli medlem|konto erstellen|get started)\b/;
  const goWords = /\b(continue|next|submit|save|change|update|reset|set|confirm|go|ok|forts\u00e4tt|n\u00e4sta|spara|\u00e4ndra|weiter|suivant)\b/, noWords = /\b(show|hide|visa|d\u00f6lj|toggle|reveal|eye|forgot|gl\u00f6mt|cancel|avbryt|close|st\u00e4ng)\b/;

  // f: { type, auto, words, max }. "maybe" is a name field only next to a password or among sign-in words; "digit" is one box of a split code
  function kind(f) {
    const a = f.auto.toLowerCase().split(/\s+/), w = plain(f.words), secret = f.type === "password";
    if (!/^(text|email|tel|number|password|)$/.test(f.type) || a.some(x => x.startsWith("cc-")) || isCard.test(w)) return "";
    if (f.max === 1) return "digit";
    if (a.includes("one-time-code")) return "code";
    if (secret) return a.includes("current-password") ? "pass" : a.includes("new-password") ? "new" : isCode.test(w) && f.max > 0 && f.max < 11 ? "code" : isNew.test(w) ? "new" : "pass";
    if (a.includes("username")) return "user";
    if (isOther.test(w)) return "";
    return isCode.test(w) ? "code" : f.type === "email" || isUser.test(w) ? "maybe" : "";
  }
  const signIn = w => inWords.test(plain(w)) && !/\b(newsletter|subscribe)\b/.test(plain(w));
  function form(kinds, words) {
    const pass = kinds.filter(k => k === "pass").length, fresh = kinds.filter(k => k === "new").length, name = kinds.includes("user");
    if (pass > 2 || pass && fresh > 1 || pass && fresh && !name) return "change";
    return fresh || pass > 1 || upWords.test(plain(words)) && !signIn(words) ? "up" : "in";
  }
  // the password that will count from now on, or "" while two that must agree do not
  function typed(fields, how) {
    const of = k => fields.filter(f => f.kind === k).map(f => f.value), agree = v => v.length && v.every(x => x === v[0]) ? v[0] : "";
    if (how === "in") return of("pass").find(v => v) || "";
    return how === "up" ? agree(of("pass").concat(of("new"))) : agree(of("new").length ? of("new") : of("pass").slice(1));
  }
  if (typeof module === "object") module.exports = { kind, form, typed, signIn };
  if (typeof kb !== "object" || kb.keysOn || !/^https?:$/.test(location.protocol)) return;
  kb.keysOn = true;

  // ---- the page
  const TAG = "kladds-key", known = new Map(), was = new WeakMap(), roots = new WeakSet(), waiting = new Set();
  let timer = 0, frame = 0, target = null, host = null, shadow = null, last = null, sent = "", held = "";
  const up = n => n.assignedSlot || n.parentNode || n.host, first = e => (e.composedPath && e.composedPath()[0]) || e.target;
  const inside = (el, box) => { for (let n = el; n; n = up(n)) if (n === box) return true; return false; };
  const wordsOf = el => [el.name, el.id, el.placeholder, el.getAttribute("aria-label"), ...Array.from(el.labels || [], l => l.textContent.slice(0, 80))].filter(Boolean).join(" ");
  const look = el => kind({ type: el.type, auto: el.getAttribute("autocomplete") || "", words: wordsOf(el), max: el.maxLength });

  // the form, or without one the smallest part of the page that holds a name and a password
  function boxOf(el) {
    if (el.form) return el.form;
    let two = null;
    for (let n = up(el), i = 0; n && i < 14; n = up(n), i++) {
      if (n.localName === "form") return n;
      const ks = [...known].filter(([f]) => inside(f, n)).map(([, k]) => k);
      if (ks.length > 1 && !two) two = n;
      if (ks.some(k => k === "user" || k === "maybe") && ks.some(k => k === "pass" || k === "new")) return n;
    }
    return two || document.documentElement;
  }
  function boxWords(box) {
    if (!box.querySelectorAll) return "";
    const all = box === document.documentElement, t = [box.id, box.getAttribute("name"), box.getAttribute("action"), box.getAttribute("aria-label"), all ? document.title + " " + location.pathname : ""];
    for (const b of [...box.querySelectorAll("button,input[type=submit],h1,h2,h3,legend")].slice(0, 12)) t.push((b.value || b.textContent || "").slice(0, 60));
    return t.filter(Boolean).join(" ");
  }
  // the fields that belong together, in page order, with their final kinds
  function group(el) {
    const box = boxOf(el), all = [...known].filter(([f]) => f.isConnected && (f.form === box || inside(f, box))).map(([f, k]) => ({ el: f, kind: k, value: f.value }));
    all.sort((a, b) => a.el.compareDocumentPosition(b.el) & 4 ? -1 : 1);
    const digits = all.filter(f => f.kind === "digit"); digits.forEach(f => { f.kind = digits.length > 3 && digits.length < 9 ? "code" : ""; });
    const secret = all.findIndex(f => f.kind === "pass" || f.kind === "new"), words = boxWords(box);
    let name = all.find(f => f.kind === "user" && !hiddenKind(f.el)) || all.find(f => f.kind === "user");
    if (!name && (secret >= 0 || signIn(words))) name = (secret > 0 ? all.slice(0, secret).reverse() : all).find(f => f.kind === "maybe");
    all.forEach(f => { if (f === name) f.kind = "user"; else if (f.kind === "maybe" || f.kind === "user") f.kind = ""; });
    const fields = all.filter(f => f.kind);
    return { box, fields, words, how: form(fields.map(f => f.kind), words) };
  }
  const hiddenKind = el => el.disabled || el.readOnly;

  // seen by a person: big enough, not transparent, not pushed or clipped away. Hidden fields are how pages steal what gets filled
  function visible(el) {
    if (!el.isConnected || hiddenKind(el) || !el.checkVisibility({ checkOpacity: true, checkVisibilityCSS: true })) return false;
    const r = el.getBoundingClientRect(); if (r.width < 8 || r.height < 8 || r.right + scrollX <= 0 || r.bottom + scrollY <= 0) return false;
    let seen = 1; for (let n = el; n; n = up(n)) if (n.nodeType === 1) seen *= +getComputedStyle(n).opacity; if (seen < 0.1) return false;
    const x = r.left + r.width / 2, y = r.top + r.height / 2;
    return x < 0 || y < 0 || x >= innerWidth || y >= innerHeight || at(el, x, y).includes(el);
  }
  const at = (el, x, y) => el.getRootNode().elementsFromPoint(x, y).filter(n => n.localName !== TAG);

  // ---- finding: one observer, at most one look every 200 ms, none while hidden
  const watcher = new MutationObserver(list => {
    for (const m of list) {
      if (m.type === "attributes") { if (m.target.localName === "input") waiting.add(m.target); }
      else for (const n of m.addedNodes) if (n.nodeType === 1 && n.localName !== TAG) waiting.add(n);
    }
    if (waiting.size || known.size) soon();
  });
  function soon() { if (!timer && !document.hidden) timer = setTimeout(tick, 200); }
  function adopt(root) {
    if (roots.has(root)) return; roots.add(root);
    watcher.observe(root, { childList: true, subtree: true, attributes: true, attributeFilter: ["type"] });
    if (root !== document) root.addEventListener("submit", onSubmit, true); // submit does not leave a shadow root
    collect(root);
  }
  function collect(n) {
    if (n.localName === "input") add(n);
    if (n.shadowRoot) adopt(n.shadowRoot);
    if (n.querySelectorAll) for (const e of n.querySelectorAll("*")) { if (e.localName === "input") add(e); else if (e.shadowRoot) adopt(e.shadowRoot); }
  }
  function add(el) {
    let k = look(el); const old = was.get(el);
    if ((old === "pass" || old === "new") && el.type === "text") k = old; // "show password" turns it into a text field
    if (k) { was.set(el, k); if (!known.has(el)) size.observe(el); known.set(el, k); } else if (known.delete(el)) size.unobserve(el);
  }
  function tick() {
    timer = 0; if (document.hidden) return;
    const list = waiting.size > 200 ? [document] : [...waiting]; waiting.clear(); for (const n of list) if (n.isConnected) collect(n);
    for (const el of known.keys()) if (!el.isConnected) { known.delete(el); size.unobserve(el); }
    // a page that changes without loading: the field is gone and the address is another one
    if (last && !last.el.isConnected && last.href !== location.href) tell(last);
    draw();
  }

  // ---- the key in the field
  const css = "button{all:initial;position:absolute;display:grid;place-items:center;box-sizing:border-box;border-radius:9px;cursor:pointer;opacity:.62;transition:opacity .12s}button:hover{opacity:1;background:color-mix(in srgb,currentColor 12%,transparent)}button:active{opacity:.8}svg{width:17px;height:17px;pointer-events:none}@media (prefers-reduced-motion:reduce){button{transition:none}}";
  const size = new ResizeObserver(() => later()), keys = new Map();
  function later() { if (!frame && known.size && !document.hidden) frame = requestAnimationFrame(() => { frame = 0; place(); }); }
  function draw() {
    const want = new Set(), done = new Set();
    for (const el of known.keys()) { if (done.has(el)) continue; const g = group(el); done.add(el); for (const f of g.fields) { done.add(f.el); if (!(f.kind === "code" && f.el.maxLength === 1)) want.add(f.el); } }
    for (const [el, b] of keys) if (!want.has(el)) { if (b) b.remove(); keys.delete(el); }
    for (const el of want) if (!keys.has(el)) keys.set(el, null);
    place();
  }
  function button(el) {
    const b = document.createElement("button"), ns = "http://www.w3.org/2000/svg", s = document.createElementNS(ns, "svg"), p = document.createElementNS(ns, "path");
    b.type = "button"; b.tabIndex = -1; b.setAttribute("aria-label", "Saved passwords"); // built by hand: a page may forbid innerHTML
    s.setAttribute("viewBox", "0 0 24 24"); s.setAttribute("fill", "none"); s.setAttribute("stroke", "currentColor"); s.setAttribute("stroke-width", "1.9"); s.setAttribute("stroke-linecap", "round"); s.setAttribute("stroke-linejoin", "round");
    p.setAttribute("d", "M12.6 11.4 20 4M16.6 7.4l2.8 2.8M13.5 15.5a5 5 0 1 1-10 0 5 5 0 0 1 10 0Z"); s.append(p); b.append(s);
    b.addEventListener("mousedown", e => e.preventDefault()); // the field keeps the focus
    b.addEventListener("click", e => {
      e.stopPropagation(); if (!e.isTrusted) return; target = el;
      const r = el.getBoundingClientRect(), g = group(el), f = g.fields.find(x => x.el === el); if (!f) return;
      kb.emit("keys", { rect: { x: r.x, y: r.y, width: r.width, height: r.height }, kind: f.kind === "code" ? "code" : g.how, field: f.kind });
    });
    return b;
  }
  // an open dialog makes everything outside it dead, so the host then sits in the dialog
  function home() { for (const el of keys.keys()) for (let n = el; n; n = up(n)) if (n.nodeType === 1 && n.matches("dialog[open],:popover-open,:fullscreen")) return n; return document.documentElement; }
  function place() {
    const spots = [];
    for (const [el, b] of keys) {
      let spot = null; const r = el.isConnected && el.getBoundingClientRect();
      if (r && r.width > 79 && r.height > 15 && r.bottom > 0 && r.top < innerHeight && visible(el)) {
        const d = Math.min(28, Math.max(16, r.height - 6)), y = r.top + r.height / 2;
        // the site's own "show password" may sit at the edge: step aside; covered everywhere means no key
        for (let off = 5; off < 72; off += 6) { const x = r.right - off - d / 2; if (x - d > r.left && [x, x - d / 2 + 1, x + d / 2 - 1].every(q => at(el, q, y)[0] === el)) { spot = { el, d, x: x - d / 2, y: y - d / 2 }; break; } }
      }
      if (spot) spots.push(spot); else if (b) { b.remove(); keys.set(el, null); }
    }
    if (!spots.length) { if (host) { host.remove(); host = shadow = null; } return; }
    const where = home(); if (!host) { host = document.createElement(TAG); shadow = host.attachShadow({ mode: "closed" }); const s = new CSSStyleSheet(); s.replaceSync(css); shadow.adoptedStyleSheets = [s]; }
    if (host.parentNode !== where) { host.style.cssText = "all:initial!important;position:fixed!important;left:0!important;top:0!important;width:0!important;height:0!important;display:block!important;z-index:2147483647!important"; where.append(host); }
    const o = host.getBoundingClientRect(); // not 0,0 inside something that is moved by a transform
    for (const { el, d, x, y } of spots) {
      let b = keys.get(el); if (!b) keys.set(el, b = button(el)); if (b.parentNode !== shadow) shadow.append(b);
      b.style.cssText = `left:${x - o.x}px;top:${y - o.y}px;width:${d}px;height:${d}px;color:${getComputedStyle(el).color}`;
    }
  }

  // ---- filling, like a person
  const setter = Object.getOwnPropertyDescriptor(HTMLInputElement.prototype, "value").set; // the browser's own, so React sees a change
  function put(el, v) {
    el.focus({ preventScroll: true }); if (el.value === v) return true; const o = { bubbles: true, composed: true };
    el.dispatchEvent(new KeyboardEvent("keydown", { ...o, key: "Unidentified" })); setter.call(el, v);
    el.dispatchEvent(new InputEvent("input", { ...o, inputType: "insertReplacementText" })); el.dispatchEvent(new KeyboardEvent("keyup", { ...o, key: "Unidentified" })); el.dispatchEvent(new Event("change", { bubbles: true }));
    return el.value === v;
  }
  kb.on.fill = function (d) {
    d = d || {}; const did = { user: false, pass: false, code: false }; for (const n of waiting) if (n.isConnected) collect(n); waiting.clear();
    let a = document.activeElement; while (a && a.shadowRoot && a.shadowRoot.activeElement) a = a.shadowRoot.activeElement;
    const start = [target, a].find(e => e && known.has(e) && visible(e)) || [...known.keys()].find(e => visible(e) && group(e).fields.some(f => f.el === e)); if (!start) return did;
    const g = group(start), of = k => g.fields.filter(f => f.kind === k && visible(f.el)).map(f => f.el);
    if (d.user) for (const el of of("user")) did.user = put(el, String(d.user));
    if (d.pass) { const cur = of("pass"), fresh = of("new"), to = d.fresh ? (g.how === "up" ? cur.concat(fresh) : fresh.length ? fresh : cur.slice(1)) : cur.length ? (g.how === "up" ? cur.concat(fresh) : cur.slice(0, 1)) : fresh; for (const el of to) did.pass = put(el, String(d.pass)); }
    if (d.code) { const c = of("code"), code = String(d.code), split = c.filter(el => el.maxLength === 1); if (split.length >= code.length) did.code = split.slice(0, code.length).map((el, i) => put(el, code[i])).every(Boolean); else if (c.length) did.code = put(c.find(el => el.maxLength !== 1) || c[0], code); }
    return did;
  };

  // ---- what was typed
  function read(el) {
    const g = group(el), f = g.fields.find(x => x.kind === "user"); let user = f ? f.value : "";
    // the second page of a sign-in shows the name as text and keeps it in a field nobody can type in
    if (!user && g.box.querySelectorAll) for (const i of g.box.querySelectorAll("input[type=hidden],input[readonly],input[autocomplete=username]")) if (i.value && i.value.length < 120 && (i.getAttribute("autocomplete") === "username" || /^(user ?name|e ?mail|login|identifier|user)$/.test(plain(i.name || i.id)))) { user = i.value; break; }
    return { el, href: location.href, user: (user || held).trim(), pass: typed(g.fields, g.how), kind: g.how, ok: g.fields.every(x => x.el.validity.valid), box: g.box };
  }
  function tell(x) { last = null; if (!x || !x.pass) return; const id = JSON.stringify([x.user, x.pass, x.kind]); if (id === sent) return; sent = id; kb.emit("login", { user: x.user, pass: x.pass, kind: x.kind }); }
  const secretIn = box => [...known].find(([f, k]) => (k === "pass" || k === "new") && f.value && f.isConnected && (f.form === box || inside(f, box)));
  function onSubmit(e) { const f = secretIn(e.target); if (f) tell(read(f[0])); }
  addEventListener("submit", onSubmit, true);
  addEventListener("click", e => {
    if (!last) return; const b = (e.composedPath() || []).find(n => n.nodeType === 1 && n.matches("button,input[type=submit],input[type=button],input[type=image],[role=button],a")); if (!b) return;
    const w = plain([b.value, b.textContent.slice(0, 60), b.getAttribute("aria-label"), b.title].filter(Boolean).join(" ")); if (noWords.test(w) || !(inWords.test(w) || upWords.test(w) || goWords.test(w))) return;
    if (!last.el.isConnected) return; const x = read(last.el); if (x.ok && (b.form === x.box || inside(b, x.box) || inWords.test(w) || upWords.test(w))) tell(x);
  }, true);
  addEventListener("keydown", e => { if (e.key !== "Enter" || e.isComposing) return; const el = first(e); if (!known.has(el)) return; const f = secretIn(boxOf(el)); if (f) { const x = read(f[0]); if (x.ok) tell(x); } }, true);
  addEventListener("input", e => { const el = first(e), k = known.get(el); if (!k) return; if (k === "pass" || k === "new") last = read(el); else if (k === "user" || k === "maybe") held = el.value; }, true);
  addEventListener("pagehide", () => { if (last) tell(last.el.isConnected ? read(last.el) : last); });
  // a shadow root made after its element was added shows itself here
  addEventListener("focusin", e => { const el = first(e); if (el.localName !== "input" || known.has(el)) return later(); const r = el.getRootNode(); if (r !== document && r.host) adopt(r); add(el); if (known.has(el)) draw(); }, true);
  addEventListener("scroll", later, { capture: true, passive: true }); addEventListener("resize", later, { passive: true }); addEventListener("transitionend", later, { capture: true, passive: true });
  document.addEventListener("visibilitychange", () => { if (!document.hidden) soon(); });
  adopt(document); if (document.hidden) waiting.add(document); else soon();
})();
