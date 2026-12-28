// A page as compact text for a model. src/pilot.cs runs this in its own script world, where the page cannot see it.
// [e4 Pricing] is a link, [e5 button Send] any other control. A ref stays with its element for as long as the page lives.
(function (first) {
  'use strict';
  const get = (p, n) => Object.getOwnPropertyDescriptor(p, n).get, call = (f, el, ...a) => f.call(el, ...a);
  // a page can hide a form's or the document's own properties behind <input name="method">: read them from the prototype
  const nodes = get(Node.prototype, 'childNodes'), local = get(Element.prototype, 'localName'), rootOf = get(Document.prototype, 'documentElement'), activeOf = get(Document.prototype, 'activeElement'), viewOf = get(Document.prototype, 'defaultView'), shadowOf = get(Element.prototype, 'shadowRoot');
  const tag = el => el.nodeType === 1 ? call(local, el) : '', attr = (el, n) => call(Element.prototype.getAttribute, el, n) || '', has = (el, n) => call(Element.prototype.hasAttribute, el, n);
  const all = (el, q) => call(Element.prototype.querySelectorAll, el, q), win = el => call(viewOf, el.ownerDocument);
  const refs = new Map(), ids = new WeakMap();
  let next = first, old = null, rest = [], landed = null, unguard = null;

  // zero-width, direction and tag characters carry text no person sees
  const flat = s => String(s || '').replace(/[\u00ad\u200b-\u200f\u202a-\u202e\u2060-\u2064\ufeff]|[\u{e0000}-\u{e007f}]/gu, '').replace(/\s+/g, ' ').trim();
  const cut = (s, n) => s.length > n ? s.slice(0, n - 1) + '…' : s;
  const style = el => win(el) ? win(el).getComputedStyle(el) : null;
  const kids = n => { if (tag(n) === 'slot') { const a = n.assignedNodes({ flatten: true }); if (a.length) return a; } return call(nodes, n.nodeType === 1 && call(shadowOf, n) || n); };
  const up = n => n.assignedSlot || n.parentNode || n.host || null;
  const inside = (el, n) => { for (; n; n = up(n)) if (n === el) return true; return false; };
  const inner = f => { try { const d = f.contentDocument; return d && call(rootOf, d) ? d : null; } catch (e) { return null; } };
  const SKIP = new Set(['script', 'style', 'noscript', 'template', 'head', 'object', 'embed', 'datalist']);

  function* every(n) {
    if (n.nodeType === 9) n = call(rootOf, n);
    if (!n || n.nodeType !== 1 || SKIP.has(tag(n))) return;
    yield n;
    if (/^i?frame$/.test(tag(n))) { const d = inner(n); if (d) yield* every(d); return; }
    for (const k of kids(n)) if (k.nodeType === 1) yield* every(k);
  }

  const INPUT = { button: 'button', submit: 'button', reset: 'button', image: 'button', checkbox: 'check', radio: 'radio', range: 'slider', file: 'file', password: 'password', hidden: '' };
  const ROLE = { button: 'button', link: 'link', checkbox: 'check', radio: 'radio', switch: 'switch', tab: 'tab', menuitem: 'item', menuitemcheckbox: 'check', menuitemradio: 'radio', option: 'option', combobox: 'box', textbox: 'box', searchbox: 'box', slider: 'slider', spinbutton: 'box', treeitem: 'item' };
  function role(el) {
    const t = tag(el);
    if (t === 'input') return el.type in INPUT ? INPUT[el.type] : 'box';
    if (t === 'textarea') return 'box';
    if (t === 'select') return 'select';
    const r = ROLE[attr(el, 'role').trim().split(/\s+/)[0].toLowerCase()];
    if (r) return r;
    if ((t === 'a' || t === 'area') && has(el, 'href')) return 'link';
    if (t === 'button' || t === 'summary') return 'button';
    return el.isContentEditable && !(el.parentElement && el.parentElement.isContentEditable) ? 'box' : '';
  }
  const editable = el => el.isContentEditable || tag(el) === 'textarea' || tag(el) === 'input' && !(el.type in INPUT && el.type !== 'password');

  function said(el) { // the words a control shows
    let s = '';
    for (const k of kids(el)) {
      if (k.nodeType === 3) s += k.data;
      else if (k.nodeType === 1 && !SKIP.has(tag(k))) {
        const t = tag(k);
        if (t === 'svg') { const n = k.querySelector('title'); s += ' ' + (attr(k, 'aria-label') || n && n.textContent || '') + ' '; }
        else if (t === 'img') s += ' ' + attr(k, 'alt') + ' ';
        else if (!k.checkVisibility || k.checkVisibility({ visibilityProperty: true }) || style(k).display === 'contents') s += (/^inline$|^contents$/.test(style(k).display) ? '' : ' ') + said(k) + (/^inline$|^contents$/.test(style(k).display) ? '' : ' ');
      }
    }
    return s;
  }
  function named(el) {
    const by = attr(el, 'aria-labelledby').split(/\s+/).filter(Boolean).map(i => el.getRootNode().getElementById(i)).filter(Boolean).map(said).join(' ');
    const field = editable(el) || /^(input|select)$/.test(tag(el)), labels = field && el.labels ? [...el.labels].map(said).join(' ') : '';
    return flat(by) || flat(attr(el, 'aria-label')) || flat(labels) || flat(attr(el, 'alt')) || (tag(el) === 'input' && /^(submit|button|reset)$/.test(el.type) ? flat(el.value) || (el.type === 'submit' ? 'Submit' : '') : '')
      || (field ? '' : flat(said(el))) || flat(attr(el, 'title')) || flat(attr(el, 'placeholder')) || flat(attr(el, 'aria-placeholder')) || flat(attr(el, 'name'));
  }
  const SECRET = /pass(word|phrase|code)|lösen(ord|fras)|(recovery|seed|secret).{0,3}(phrase|key|code)|one.?time|engångskod|säkerhetskod|security.?code|verification.?code|\b(otp|2fa|mfa|pin|pinkod|cvc|cvv|csc|iban|ssn)\b|card.?(number|no)|kort(nummer|nr)|personnummer|social.?security|konto(nummer|nr)|account.?number|bankid|clearing/i;
  function secret(el) {
    if (!editable(el) || el.isContentEditable) return '';
    const auto = attr(el, 'autocomplete'), words = [attr(el, 'name'), attr(el, 'id'), named(el), attr(el, 'placeholder')].join(' ').replace(/[_-]/g, ' ');
    if (el.type === 'password' || /password/.test(auto) || (style(el) || {}).webkitTextSecurity === 'disc') return 'a password';
    return /cc-(number|csc|exp)/.test(auto) || /card|kort|cvc|cvv|csc/i.test(words) && SECRET.test(words) ? 'card details' : /one-time-code/.test(auto) || SECRET.test(words) ? 'a secret or personal number' : '';
  }

  const key = el => tag(el) + '|' + role(el) + '|' + named(el);
  function ref(el) { let r = ids.get(el); if (!r) { r = 'e' + next++; ids.set(el, r); refs.set(r, { el, key: key(el) }); } return r; }
  function find1(r) {
    const k = refs.get(r); if (!k) throw Error('There is no ' + r + ' on this page now. Read the page again.');
    if (k.el.isConnected && win(k.el)) return k.el;
    const same = []; // redrawn by the page: the one control with the same kind and name is it
    if (role(k.el)) for (const x of every(document)) if (tag(x) === tag(k.el) && !ids.has(x) && key(x) === k.key) same.push(x);
    if (same.length !== 1) throw Error(r + ' is gone. Read the page again.');
    ids.set(same[0], r); k.el = same[0]; return k.el;
  }

  function control(el, r, name) {
    if (r === 'link') return '[' + ref(el) + (name ? ' ' + name : '') + ']';
    let s = '[' + ref(el) + ' ' + r + (name ? ' ' + cut(name, 100) : ''); const t = tag(el);
    if (t === 'select') { const o = el.selectedOptions[0]; s += ' = ' + cut(flat(o ? o.label : ''), 60) + ' (' + el.options.length + ' choices)'; }
    else if (editable(el)) { const v = el.isContentEditable ? flat(said(el)) : flat(el.value); if (v) s += secret(el) ? ' = (filled)' : ' = ' + cut(v, 120); }
    else if (r === 'slider') s += ' = ' + (el.value || attr(el, 'aria-valuenow'));
    if (/^(check|radio|switch)$/.test(r)) s += (t === 'input' ? el.checked : attr(el, 'aria-checked') === 'true') ? ' on' : ' off';
    if (attr(el, 'aria-expanded')) s += attr(el, 'aria-expanded') === 'true' ? ', open' : ', closed';
    if (attr(el, 'aria-selected') === 'true' || attr(el, 'aria-pressed') === 'true') s += ', chosen';
    if (el.required || attr(el, 'aria-required') === 'true') s += ', needed';
    if (attr(el, 'aria-invalid') === 'true') s += ', wrong';
    if (off(el)) s += ', disabled';
    return s + ']';
  }
  const off = el => attr(el, 'aria-disabled') === 'true' || !!(el.matches && el.matches(':disabled'));

  const LAND = { nav: 'nav', main: 'main', header: 'top', footer: 'foot', aside: 'side', dialog: 'dialog', navigation: 'nav', banner: 'top', contentinfo: 'foot', complementary: 'side', alertdialog: 'dialog', alert: 'alert', search: 'search' };
  const CTRL = 'a[href],button,input,select,textarea,summary,[role=button],[role=link],[role=checkbox],[contenteditable]';

  function lines(from, everything) {
    const out = []; let cur = '';
    const put = s => { cur += s; }, br = () => { const s = flat(cur); cur = ''; if (s && s !== '|' && s !== out[out.length - 1]) out.push(s); };
    const unseen = (el, cs) => {
      if (parseFloat(cs.opacity) === 0 && !(tag(el) === 'input' && /check|radio/.test(role(el)))) return true;
      const b = el.getBoundingClientRect(), w = win(el), small = b.width <= 1 || b.height <= 1;
      if (small && cs.overflow !== 'visible' && cs.display !== 'inline') return true;
      if (cs.position === 'absolute' && (/^rect\((0|1)px,? (0|1)px/.test(cs.clip) || /inset\((50|100)%/.test(cs.clipPath))) return true;
      return !small && cs.position !== 'static' && (b.right + w.scrollX <= 0 || b.bottom + w.scrollY <= 0);
    };
    function walk(n, c) {
      if (n.nodeType === 3) { if (c.text) put(n.data); return; }
      if (n.nodeType !== 1) return;
      const t = tag(n); if (SKIP.has(t)) return;
      if (t === 'br') { br(); return; }
      const cs = style(n); if (!cs) return;
      if (!everything) {
        if (cs.display === 'none') return;
        if (cs.display !== 'contents' && (n.checkVisibility && !n.checkVisibility() || unseen(n, cs))) return;
      }
      const seen = everything || cs.visibility === 'visible', line = !/^(inline|contents)/.test(cs.display), cell = cs.display === 'table-cell';
      c = Object.assign({}, c, { text: c.text && (everything || seen && parseFloat(cs.fontSize) >= 3 && !/^rgba\(.*, 0\)$/.test(cs.color)) });
      if (/^i?frame$/.test(t)) {
        const d = inner(n), b = n.getBoundingClientRect(); br();
        if (d) { put('(frame)'); br(); walk(call(rootOf, d), { text: true }); br(); }
        else if (b.width > 60 && b.height > 60 && /^https?:/.test(n.src)) { put('(a frame from ' + cut(n.src, 120) + ', open that address to read it)'); br(); }
        return;
      }
      if (t === 'svg') return;
      if (t === 'img') { const a = flat(attr(n, 'alt')); if (a && seen) put(' (picture: ' + cut(a, 80) + ') '); return; }
      if (t === 'canvas') { put(' (a drawing, use picture) '); return; }
      let r = seen ? role(n) : ''; const hand = cs.cursor === 'pointer';
      if (!r && seen && hand && !c.hand && t !== 'label' && t !== 'html' && t !== 'body') r = 'click';
      c.hand = hand;
      if (t === 'label' && n.control) { // the label of a control that is drawn some other way stands in for it
        const k = n.control, ks = style(k); if (seen && ks && (ks.display === 'none' || ks.visibility !== 'visible') && /check|radio|file/.test(role(k))) { put(' ' + control(k, role(k), named(k)) + ' '); return; }
        if (named(k) === flat(said(n))) c.text = false;
      }
      if (line && !cell) br();
      if (r) {
        const name = named(n), field = r === 'select' || editable(n) || t === 'input';
        if (field || name.length <= 100 && !all(n, CTRL).length) { put((line ? '' : ' ') + control(n, r, name) + ' '); if (line && !cell) br(); return; }
        put(control(n, r, '') + ' ');
      }
      const land = seen && (LAND[attr(n, 'role')] || LAND[t]); if (land) { const l = flat(attr(n, 'aria-label')); put('(' + land + (l ? ' ' + cut(l, 60) : '') + ')'); br(); }
      const h = /^h[1-6]$/.test(t) ? +t[1] : attr(n, 'role') === 'heading' ? +attr(n, 'aria-level') || 2 : 0; if (h && seen) put('#'.repeat(h) + ' ');
      if (t === 'table' && !everything && n !== from && n.rows.length > 14 && all(n, 'th').length && !all(n, 'table').length) {
        const id = ref(n); [...n.rows].slice(0, 6).forEach(x => { walk(x, c); br(); }); put('(' + (n.rows.length - 6) + ' more rows: table ' + id + ')'); br(); return;
      }
      for (const k of kids(n)) walk(k, c);
      if (h && cur.replace(/[#\s]/g, '') === '') cur = '';
      if (cell) put(' | '); else if (line) br(); else if (cs.display !== 'inline') put(' ');
    }
    if (from) walk(from, { text: true, hand: false }); br(); // a page can be empty for a moment
    return out.map(s => s.replace(/(\s*\|)+$/, '')).filter(Boolean);
  }

  const whole = () => [flat('title: ' + document.title)].concat(lines(call(rootOf, document), false));
  function give(max) {
    let s = '', n = 0;
    while (n < rest.length && s.length + rest[n].length < max) s += (n ? '\n' : '') + rest[n++];
    rest = rest.slice(n);
    if (!n && rest.length) { s = rest[0].slice(0, max); rest[0] = rest[0].slice(max); if (!rest[0]) rest.shift(); }
    return { text: s, left: rest.reduce((a, x) => a + x.length + 1, 0), n: next };
  }
  function read(o) {
    const max = Math.max(200, o.max || 6000);
    if (o.more) return give(max);
    if (o.ref) { rest = lines(find1(o.ref), !!o.all); return give(max); }
    if (o.all) { rest = lines(call(rootOf, document), true); return give(max); }
    const now = whole(), was = old; old = now; rest = now;
    if (!o.changes || !was) return give(max);
    const had = new Map(); was.forEach(l => had.set(l, (had.get(l) || 0) + 1));
    const add = now.filter(l => { const k = had.get(l) || 0; if (k) had.set(l, k - 1); return !k; });
    let gone = []; had.forEach((k, l) => { for (; k > 0; k--) gone.push('- ' + cut(l, 80)); });
    if (now.length > 12 && add.length > now.length * .7) return Object.assign(give(max), { whole: true });
    if (gone.length > 8) gone = gone.slice(0, 6).concat('- and ' + (gone.length - 6) + ' more lines');
    rest = gone.concat(add.map(l => '+ ' + l));
    return rest.length ? give(max) : { text: '(nothing changed)', left: 0, n: next };
  }
  function find(text) {
    const want = flat(text).toLowerCase().split(' ').filter(Boolean), got = []; let head = '', shown = '', count = 0;
    for (const l of whole()) {
      if (l[0] === '#') head = l;
      const low = l.toLowerCase(); if (!want.every(w => low.includes(w))) continue;
      if (++count > 20) continue;
      if (head !== shown && head !== l) got.push(cut(head, 100)); shown = head; got.push(cut(l, 400));
    }
    return { text: got.join('\n') + (count > 20 ? '\n(' + (count - 20) + ' more)' : ''), count, n: next };
  }
  function links(match) {
    const out = [], had = new Set(), low = flat(match).toLowerCase(); let more = 0;
    for (const el of every(document)) {
      if (!/^(a|area)$/.test(tag(el)) || !/^https?:/.test(el.href) || had.has(el.href) || el.checkVisibility && !el.checkVisibility({ visibilityProperty: true })) continue;
      const name = cut(named(el), 80), at = el.origin === location.origin ? el.href.slice(el.origin.length) : el.href;
      if (low && !(name + ' ' + el.href).toLowerCase().includes(low)) continue;
      had.add(el.href); if (out.length < 100) out.push(ref(el) + ' ' + name + ' ' + cut(at, 300)); else more++;
    }
    return { text: out.join('\n') + (more ? '\n(' + more + ' more, use match)' : ''), count: out.length, n: next };
  }
  function table(r, from) {
    let el = r ? find1(r) : null;
    if (!el) for (const x of every(document)) if ((tag(x) === 'table' || /^(grid|table)$/.test(attr(x, 'role'))) && (!el || all(x, 'tr,[role=row]').length > all(el, 'tr,[role=row]').length)) el = x;
    if (!el) throw Error('There is no table on this page.');
    const rows = tag(el) === 'table' ? [...el.rows] : [...all(el, '[role=row]')];
    if (!rows.length) throw Error(r + ' is not a table.');
    const text = rows.slice(from, from + 200).map(x => (tag(x) === 'tr' ? [...x.cells] : [...all(x, '[role=cell],[role=gridcell],[role=columnheader],[role=rowheader]')]).map(c => flat(said(c))).join('\t')).join('\n');
    return { text, count: rows.length, n: next };
  }

  // what a control does, for the question to the person
  function look(el) {
    const btn = tag(el) === 'button' || tag(el) === 'input' ? el : null, t = btn ? btn.type : '', form = btn || tag(el) === 'textarea' || tag(el) === 'select' ? el.form : call(Element.prototype.closest, el, 'form');
    const own = n => btn && has(btn, 'form' + n) ? attr(btn, 'form' + n) : form ? attr(form, n) : '', abs = u => { try { return new URL(u || el.ownerDocument.URL, el.baseURI).href; } catch (e) { return ''; } };
    const link = /^(a|area)$/.test(tag(el)) && /^https?:/.test(el.href) && !attr(el, 'href').startsWith('#') ? el.href : '';
    const ask = form ? [...all(form, 'input,textarea')].filter(x => x.type !== 'hidden') : [];
    const o = {
      ref: ids.get(el) || '', role: role(el) || 'click', name: cut(named(el), 100), words: cut(flat([said(el), attr(el, 'aria-label'), attr(el, 'title'), named(el), btn && /submit|button/.test(t) ? el.value : ''].join(' ')), 400),
      link, submit: !!form && !!btn && /^(submit|image)$/.test(t), form: !!form, method: form ? (own('method') || 'get').toLowerCase() : '', action: form ? abs(own('action')) : '',
      fills: ask.some(x => /^(password|email|tel|textarea|file)$/.test(x.type)), edit: editable(el), secret: secret(el), rich: el.isContentEditable || tag(el) === 'textarea', blind: /^i?frame$/.test(tag(el)) && !inner(el) || tag(el).includes('-') && !call(shadowOf, el) && !flat(said(el)), // what happens inside cannot be seen from here
     
      search: el.type === 'search' || attr(el, 'role') === 'searchbox' || !!call(Element.prototype.closest, el, '[role=search],search') || /^(q|query|search|sök)/i.test(attr(el, 'name') || named(el))
    };
    o.mark = [o.role, o.words, o.link, o.method, o.action, o.secret].join('|'); return o;
  }

  const frame = () => new Promise(r => { requestAnimationFrame(r); setTimeout(r, 120); });
  function offset(el) { let x = 0, y = 0; for (let w = win(el); w && w !== window && w.frameElement; w = win(w.frameElement)) { const f = w.frameElement, b = f.getBoundingClientRect(); x += b.left + f.clientLeft; y += b.top + f.clientTop; } return [x, y]; }
  function box(el) {
    let b = [...el.getClientRects()].sort((p, q) => q.width * q.height - p.width * p.height)[0];
    if ((!b || b.width < 3 || b.height < 3 || style(el).opacity === '0' && b.width < 10) && el.labels && el.labels[0]) b = el.labels[0].getBoundingClientRect();
    return b && b.width >= 1 && b.height >= 1 ? b : null;
  }
  function on(el, x, y) { // is this point of the window really this control, through frames and shadow roots
    const at = (d, x, y) => { let e = call(Document.prototype.elementFromPoint, d, x, y); for (let i; e && call(shadowOf, e) && (i = call(shadowOf, e).elementFromPoint(x, y)) && i !== e;) e = i; return e; };
    let d = el.ownerDocument, hit = at(d, x, y);
    if (!hit) return 'the edge of the window';
    if (!inside(el, hit)) { const l = call(Element.prototype.closest, hit, 'label'); if (!l || l.control !== el) return '<' + tag(hit) + '> ' + cut(flat(said(hit)), 60); }
    for (let w = win(el); w !== window && w.frameElement; w = win(w.frameElement)) { const f = w.frameElement, b = f.getBoundingClientRect(); x += b.left + f.clientLeft; y += b.top + f.clientTop; hit = at(f.ownerDocument, x, y); if (hit !== f) return hit ? '<' + tag(hit) + '> ' + cut(flat(said(hit)), 60) : 'the edge of the window'; }
    return '';
  }
  const place = (el, b) => { const o = offset(el); return { x: b.left + o[0], y: b.top + o[1], w: b.width, h: b.height, sx: scrollX, sy: scrollY, vw: innerWidth, vh: innerHeight }; };
  async function aim(r) {
    const el = find1(r), end = performance.now() + 3000; let why = '';
    if (role(el) === 'select') throw Error(r + ' is a list of choices: use type with the choice as text.');
    if (role(el) === 'file') throw Error(r + ' asks for a file. Files are never handed over from here.');
    (el.getClientRects().length || !el.labels || !el.labels[0] ? el : el.labels[0]).scrollIntoView({ block: 'center', inline: 'center', behavior: 'instant' });
    for (;;) {
      const a = box(el); await frame(); const b = box(el);
      if (!el.isConnected) return aim(r);
      if (off(el)) why = 'is disabled'; else if (!b) why = 'cannot be seen';
      else if (!a || Math.abs(a.left - b.left) + Math.abs(a.top - b.top) + Math.abs(a.width - b.width) > 1) why = 'keeps moving';
      else for (const p of [[.5, .5], [.25, .5], [.75, .5], [.5, .25], [.5, .75]]) {
        const x = b.left + b.width * p[0], y = b.top + b.height * p[1], cover = on(el, x, y);
        if (!cover) { const o = offset(el); return Object.assign(look(el), { x: x + o[0], y: y + o[1], box: place(el, b), n: next }); }
        why = 'is covered by ' + cover;
      }
      if (performance.now() > end) throw Error(r + ' ' + why + '.');
    }
  }
  // the page may slip another control under the pointer between the look and the click: then the click is swallowed
  function guard(r) {
    const el = find1(r), w = win(el), types = ['pointerdown', 'mousedown', 'pointerup', 'mouseup', 'click']; let bad = false; landed = null; if (unguard) unguard();
    const f = e => { if (!e.isTrusted) return; if (/down$/.test(e.type)) { const t = e.composedPath()[0], l = t.nodeType === 1 && call(Element.prototype.closest, t, 'label'); bad = !(inside(el, t) || l && l.control === el); landed = !bad; } if (bad) { e.preventDefault(); e.stopImmediatePropagation(); } };
    types.forEach(t => w.addEventListener(t, f, true)); unguard = () => { types.forEach(t => w.removeEventListener(t, f, true)); unguard = null; }; return true;
  }
  const hit = () => { if (unguard) unguard(); return { hit: landed }; };

  function field(r) {
    let el = find1(r); const t = tag(el);
    if (role(el) === 'file') throw Error(r + ' asks for a file. Files are never handed over from here.');
    if (t !== 'select' && !editable(el)) { const i = [...every(el)].find(x => x !== el && editable(x)); if (!i) throw Error(r + ' is not a field to type in.'); el = i; ref(el); }
    if (off(el) || el.readOnly) throw Error(r + ' cannot be changed now.');
    el.scrollIntoView({ block: 'center', behavior: 'instant' }); const b = box(el);
    return Object.assign(look(el), { how: t === 'select' ? 'select' : t === 'input' && /^(date|time|month|week|datetime-local|color|range)$/.test(el.type) ? 'set' : 'text', box: b ? place(el, b) : null, n: next });
  }
  const tell = el => ['input', 'change'].forEach(t => el.dispatchEvent(new Event(t, { bubbles: true, composed: true })));
  const setter = (el, v) => { const p = win(el)[tag(el) === 'select' ? 'HTMLSelectElement' : 'HTMLInputElement'].prototype; Object.getOwnPropertyDescriptor(p, 'value').set.call(el, v); };
  function choose(r, text) {
    const el = find1(r), low = flat(text).toLowerCase(), os = [...el.options].filter(o => !o.disabled), name = o => flat(o.label).toLowerCase();
    const part = os.filter(o => name(o).includes(low)), o = os.find(o => name(o) === low) || os.find(o => o.value === text) || (part.length === 1 ? part[0] : null);
    if (!o) throw Error('No such choice. Choices: ' + cut(os.map(x => flat(x.label)).join(', '), 800));
    el.focus(); o.selected = true; tell(el); return { value: flat(o.label), same: true };
  }
  function put(r, text) { const el = find1(r); el.focus(); setter(el, text); if (!el.value || el.type !== 'range' && el.type !== 'color' && !el.value.startsWith(text)) throw Error(r + ' takes a ' + el.type + ', written like ' + ({ date: '2026-12-28', time: '14:30', month: '2026-12', week: '2026-W52', 'datetime-local': '2026-12-28T14:30', color: '#ff8800' }[el.type] || '5')); tell(el); return { value: el.value, same: true }; }
  function focus(r) {
    const el = find1(r); el.focus({ preventScroll: true }); if (deep() !== el && !inside(el, deep())) throw Error(r + ' does not take the typing.');
    if (el.isContentEditable) { const s = win(el).getSelection(), g = el.ownerDocument.createRange(); g.selectNodeContents(el); s.removeAllRanges(); s.addRange(g); } else el.select(); return true;
  }
  function typed(r, text) { const el = find1(r), v = el.isContentEditable ? said(el) : el.value; return { same: flat(v) === flat(text), value: secret(el) ? '' : cut(flat(v), 200) }; }
  function deep() { let d = document, a = null; for (;;) { const x = d.nodeType === 9 ? call(activeOf, d) : d.activeElement; if (!x) return a; a = x; const f = /^i?frame$/.test(tag(x)) && inner(x), s = call(shadowOf, x); if (f) d = f; else if (s && s.activeElement) d = s; else return a; } }
  function active() { const el = deep(); if (!el || /^(body|html)$/.test(tag(el))) return null; ref(el); const b = box(el); return Object.assign(look(el), { box: b ? place(el, b) : null, n: next }); }

  function calm(quiet, max) { // no new or changed text for a while
    return new Promise(done => {
      const end = setTimeout(stop, max); let t = setTimeout(stop, quiet);
      const m = new MutationObserver(() => { clearTimeout(t); t = setTimeout(stop, quiet); });
      function stop() { m.disconnect(); clearTimeout(t); clearTimeout(end); done(true); }
      m.observe(document, { subtree: true, childList: true, characterData: true });
    });
  }
  function until(text, gone, ms) {
    const low = flat(text).toLowerCase(), met = () => whole().some(l => l.toLowerCase().includes(low)) !== gone;
    return new Promise(done => {
      if (met()) return done(true);
      let t = 0; const end = setTimeout(() => stop(met()), ms), m = new MutationObserver(() => { if (!t) t = setTimeout(() => { t = 0; if (met()) stop(true); }, 120); });
      function stop(v) { m.disconnect(); clearTimeout(t); clearTimeout(end); done(v); }
      m.observe(document, { subtree: true, childList: true, characterData: true, attributes: true });
    });
  }
  function scroll(to) {
    if (/^e\d+$/.test(to)) find1(to).scrollIntoView({ block: 'start', behavior: 'instant' });
    else {
      let s = document.scrollingElement || call(rootOf, document), big = 0;
      if (s.scrollHeight <= innerHeight + 4) for (const x of every(document)) if (x.scrollHeight > x.clientHeight + 40 && x.clientHeight * x.clientWidth > big && /auto|scroll/.test(style(x).overflowY)) { s = x; big = x.clientHeight * x.clientWidth; }
      const h = big ? s.clientHeight : innerHeight; s.scrollTo({ top: to === 'top' ? 0 : to === 'bottom' ? s.scrollHeight : s.scrollTop + (to === 'up' ? -.85 : .85) * h, behavior: 'instant' });
      return { at: Math.round(100 * s.scrollTop / Math.max(1, s.scrollHeight - h)) };
    }
    return { at: -1 };
  }
  function area(r) { if (r) { const el = find1(r); el.scrollIntoView({ block: 'center', behavior: 'instant' }); const b = el.getBoundingClientRect(); return place(el, b); } return { x: 0, y: 0, w: innerWidth, h: innerHeight, sx: scrollX, sy: scrollY, vw: innerWidth, vh: innerHeight }; }
  function address(r) { const el = find1(r); if (!el.href) throw Error(r + ' is not a link.'); return { text: el.href, name: cut(named(el), 100), file: attr(el, 'download') }; }

  return { read, find, links, table, aim, guard, hit, field, choose, put, focus, typed, active, calm, until, scroll, area, address };
})
