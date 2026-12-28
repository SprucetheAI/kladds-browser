// Measuring tools for people who build websites. One expression (the host wraps it), run in the "kb" script world when a tool is first asked for.
// kb.on.tool({name}) starts one and ends the one before; {name: null} ends. measure, colour and grid draw into the page; fonts, outline and vitals only answer with data.
((self) => {
  'use strict';
  // ---- pure: node tests these ----
  const round = (n, d = 0) => { const k = 10 ** d; return Math.round(n * k) / k || 0 };
  // [r, g, b, a] from what getComputedStyle says for sRGB colours; null for the newer kinds, see colour()
  const parse = s => { const m = /^rgba?\(([\d.]+)[, ]+([\d.]+)[, ]+([\d.]+)(?:[,/ ]+([\d.]+)(%?))?\)$/.exec(s); return m ? [+m[1], +m[2], +m[3], m[4] === undefined ? 1 : m[4] / (m[5] ? 100 : 1)] : null };
  const hex = c => '#' + c.slice(0, 3).map(v => Math.round(v).toString(16).padStart(2, '0')).join('') + (c[3] < 1 ? Math.round(c[3] * 255).toString(16).padStart(2, '0') : '');
  const over = (a, b) => { const k = a[3] + b[3] * (1 - a[3]); return k ? [0, 1, 2].map(i => (a[i] * a[3] + b[i] * b[3] * (1 - a[3])) / k).concat(k) : [0, 0, 0, 0] };
  const line = v => { v /= 255; return v <= .04045 ? v / 12.92 : ((v + .055) / 1.055) ** 2.4 };
  const light = c => .2126 * line(c[0]) + .7152 * line(c[1]) + .0722 * line(c[2]);
  const contrast = (a, b) => { const x = light(a), y = light(b); return (Math.max(x, y) + .05) / (Math.min(x, y) + .05) };
  // WCAG 2: large is 24 px, or 18.66 px in bold
  const grade = (ratio, px, weight) => { const big = px >= 24 || px >= 18.66 && weight >= 700; return { big, need: big ? 3 : 4.5, mark: ratio >= (big ? 4.5 : 7) ? 'AAA' : ratio >= (big ? 3 : 4.5) ? 'AA' : 'fails' } };
  const oklch = c => {
    const r = line(c[0]), g = line(c[1]), b = line(c[2]);
    const l = Math.cbrt(.4122214708 * r + .5363325363 * g + .0514459929 * b), m = Math.cbrt(.2119034982 * r + .6806995451 * g + .1073969566 * b), s = Math.cbrt(.0883024619 * r + .2817188376 * g + .6299787005 * b);
    const L = .2104542553 * l + .793617785 * m - .0040720468 * s, A = 1.9779984951 * l - 2.428592205 * m + .4505937099 * s, B = .0259040371 * l + .7827717662 * m - .808675766 * s, C = Math.hypot(A, B);
    return { l: round(L, 4), c: round(C, 4), h: C < .0005 ? 0 : round((Math.atan2(B, A) * 180 / Math.PI + 360) % 360, 1) };
  };
  const oklchText = c => { const o = oklch(c); return `oklch(${round(o.l * 100, 1)}% ${round(o.c, 3)} ${round(o.h)}${c[3] < 1 ? ' / ' + round(c[3], 2) : ''})` };
  // four sides the way CSS writes them: 12 16
  const sides = v => { const [t, r, b, l] = v.map(n => round(n, 1)); return l !== r ? [t, r, b, l].join(' ') : b !== t ? [t, r, b].join(' ') : r !== t ? t + ' ' + r : '' + t };
  // the distances between two boxes {l,t,r,b}. Apart: the gap on each axis. Overlapping or one in the other: side to side, all four.
  // Each is a line on `axis` from..to, standing at `at`; `guide` lengthens the edge of the other box up to the line if it does not reach it
  const gaps = (a, b) => {
    const one = (axis, s, e, S, E) => {
      const lo = Math.max(a[S], b[S]), hi = Math.min(a[E], b[E]), meets = hi > lo, at = meets ? (lo + hi) / 2 : (a[S] + a[E]) / 2, out = [];
      const add = (from, to, edge) => out.push({ axis, from: Math.min(from, to), to: Math.max(from, to), at, px: round(Math.abs(to - from), 1), guide: meets ? null : { edge, from: at, to: at < b[S] ? b[S] : b[E] } });
      if (b[s] >= a[e]) add(a[e], b[s], b[s]); else if (b[e] <= a[s]) add(b[e], a[s], b[e]); else if (meets) { add(a[s], b[s], b[s]); add(a[e], b[e], b[e]) }
      return out;
    };
    return [...one('x', 'l', 'r', 't', 'b'), ...one('y', 't', 'b', 'l', 'r')].filter(g => g.px > 0);
  };
  // where a label of w x h goes: under the box, else over it, else inside at the bottom; never off the screen
  const seat = (r, w, h, W, H, gap = 8) => { const y = r.b + gap + h <= H - gap ? r.b + gap : r.t - gap - h >= gap ? r.t - gap - h : Math.min(H, r.b) - gap - h; return { x: Math.max(gap, Math.min(r.l, W - w - gap)), y: Math.max(gap, Math.min(y, H - h - gap)) } };
  const columns = (width, n, gutter) => { n = n || (width >= 900 ? 12 : width >= 600 ? 8 : 4); gutter = gutter == null ? (width >= 900 ? 24 : 16) : gutter; return { n, gutter, size: (width - gutter * (n - 1)) / n } };
  // layout shifts count in bursts: at most 1 s between two, 5 s in all; the worst burst is the number
  const cls = list => { let worst = 0, sum = 0, first = 0, last = -1e9; for (const s of list) { if (s.hadRecentInput) continue; if (s.startTime - last > 1000 || s.startTime - first > 5000) { sum = 0; first = s.startTime } last = s.startTime; sum += s.value; worst = Math.max(worst, sum) } return round(worst, 4) };
  // the slowest answer to a person, leaving out one for every 50 interactions
  const inp = list => { const by = new Map(); for (const e of list) if (e.interactionId) by.set(e.interactionId, Math.max(by.get(e.interactionId) || 0, e.duration)); const v = [...by.values()].sort((a, b) => b - a); return v.length ? { ms: v[Math.min(v.length - 1, Math.floor(v.length / 50))], count: v.length } : null };
  const rate = (v, good, poor) => v == null ? null : v <= good ? 'good' : v <= poor ? 'fair' : 'poor';
  const pure = { round, parse, hex, over, contrast, grade, oklch, oklchText, sides, gaps, seat, columns, cls, inp, rate };
  if (!self.kb) return self.kbPure = pure;

  // ---- reading the page ----
  const kb = self.kb, doc = document, root = doc.documentElement;
  const boxOf = e => { const r = e.getBoundingClientRect(); return { l: r.left, t: r.top, r: r.right, b: r.bottom, w: r.width, h: r.height } };
  const nameOf = e => { const c = typeof e.className === 'string' ? e.className.trim().split(/\s+/)[0] : ''; return (e.localName + (e.id ? '#' + e.id : c ? '.' + c : '')).slice(0, 34) };
  const flat = (s, n = 80) => { s = (s || '').replace(/\s+/g, ' ').trim(); return s.length > n ? s.slice(0, n - 1) + '\u2026' : s };
  const ownText = e => { for (const n of e.childNodes) if (n.nodeType === 3 && n.data.trim()) return true; return false };
  const seen = e => e.checkVisibility({ opacityProperty: true, visibilityProperty: true, contentVisibilityAuto: true });
  const up = e => e.assignedSlot || e.parentElement || (e.getRootNode().host || null);
  const at = (x, y) => { let e = doc.elementFromPoint(x, y), s; while (e && e.shadowRoot && (s = e.shadowRoot.elementFromPoint(x, y)) && s !== e) e = s; return e };
  const pause = () => new Promise(r => setTimeout(r));
  // every element, also inside open shadow roots; hands the page its thread back every 10 ms
  async function* every() { const stack = [root]; let t = performance.now(); while (stack.length) { const e = stack.pop(); if (e === host) continue; yield e; for (const p of [e, e.shadowRoot]) if (p) for (let c = p.lastElementChild; c; c = c.previousElementSibling) stack.push(c); if (performance.now() - t > 10) { await pause(); t = performance.now() } } }
  const known = new Map(); let dot;
  const colour = s => { // oklch(), color() and the like: let the browser paint one pixel of it
    let c = known.get(s); if (c) return c; c = parse(s);
    if (!c) { dot = dot || new OffscreenCanvas(1, 1).getContext('2d', { willReadFrequently: true }); const m = /\/\s*([\d.]+)(%?)\s*\)$/.exec(s); dot.fillStyle = '#000'; dot.fillStyle = s.replace(/\s*\/\s*[\d.]+%?\s*\)$/, ')'); dot.fillRect(0, 0, 1, 1); c = [...dot.getImageData(0, 0, 1, 1).data.slice(0, 3), m ? m[1] / (m[2] ? 100 : 1) : 1] }
    known.set(s, c); return c;
  };
  // what lies behind an element's text. picture: an image or a gradient is in between, so nobody can say for sure
  const behind = e => { let c = [0, 0, 0, 0], picture = false; for (; e && c[3] < 1; e = up(e)) { const s = getComputedStyle(e); if (s.backgroundImage !== 'none') picture = true; c = over(c, colour(s.backgroundColor)) } if (c[3] < 1) c = over(c, /dark/.test(getComputedStyle(root).colorScheme) && !/light/.test(getComputedStyle(root).colorScheme) ? [18, 18, 18, 1] : [255, 255, 255, 1]); return { c, picture } };
  const inks = e => { const s = getComputedStyle(e), b = behind(e); let k = 1; for (let p = e; p; p = up(p)) k *= +getComputedStyle(p).opacity; const t = colour(s.color), ink = over([t[0], t[1], t[2], t[3] * k], b.c), px = parseFloat(s.fontSize), ratio = contrast(ink, b.c); return { text: t, ink, back: b.c, picture: b.picture, ratio: round(Math.floor(ratio * 100) / 100, 2), ...grade(ratio, px, +s.fontWeight), px } };

  // ---- drawing: one element, a closed shadow root, all styles inside ----
  const LINE = '#0a9c67', INK = '#fbfaf6', DIM = '#ffffffd1', ACCENT = '#a6ecc6', SOLID = '#1a1917', FACE = `'Segoe UI Variable Text','Segoe UI',system-ui,sans-serif`;
  const CSS = `canvas,.grid{position:absolute;inset:0;width:100%;height:100%}
.tag{position:fixed;left:0;top:0;max-width:340px;box-sizing:border-box;padding:8px 11px;border-radius:11px;font:400 12px/16px ${FACE};color:${DIM};white-space:nowrap;font-variant-numeric:tabular-nums;background:linear-gradient(rgb(23 22 19/.79),rgb(13 12 11/.83));backdrop-filter:blur(36px) saturate(1.55);box-shadow:0 5px 28px rgb(0 0 0/.46),0 1px 6px rgb(0 0 0/.3);opacity:0;transition:opacity 80ms}
.tag::before{content:"";position:absolute;inset:0;border-radius:inherit;padding:1px;background:linear-gradient(#ffffff33,#ffffff0f);mask:linear-gradient(#000 0 0) content-box exclude,linear-gradient(#000 0 0)}
.tag.on{opacity:1}
.row{display:flex;gap:8px;align-items:center}.row>:last-child{overflow:hidden;text-overflow:ellipsis}
b{font-weight:600;font-size:13px;line-height:18px;color:${INK}}i{font-style:normal;color:#ffffffa6}
.key{width:8px;height:8px;border-radius:3px;flex:none}.chip{width:16px;height:16px;border-radius:6px;flex:none;box-shadow:inset 0 0 0 1px #ffffff40}
.good{color:#5fd98f}.bad{color:#ff7a6b}.warn{color:#ffc845}
@media (prefers-reduced-motion:reduce){.tag{transition:none}}`;
  let W = 0, H = 0, host = null, shade = null, tag = null, canvas = null, ctx = null, stop = null, name = null, frame = 0, mark = null;
  const el = (cls, ...kids) => { const e = doc.createElement(cls === 'b' || cls === 'i' || cls === 'canvas' ? cls : 'div'); if (e.localName === 'div') e.className = cls; e.append(...kids); return e };
  const row = (...kids) => el('row', ...kids);
  const paint = c => { const e = el('chip'); e.style.background = hex(c); return e }, key = c => { const e = el('key'); e.style.background = c; return e };
  function open(tall) {
    host = doc.createElement('kladds-tool'); const size = tall ? `position:absolute;top:0;left:0;width:100%;height:${root.scrollHeight}px` : 'position:fixed;inset:0;width:100%;height:100%';
    host.style.cssText = ('all:initial;display:block;' + size + ';margin:0;padding:0;border:0;background:none;overflow:visible;pointer-events:none;z-index:2147483647').split(';').map(s => s + '!important').join(';');
    shade = host.attachShadow({ mode: 'closed' }); const css = new CSSStyleSheet(); css.replaceSync(CSS); shade.adoptedStyleSheets = [css]; // works where the page forbids styles
    root.append(host); try { host.popover = 'manual'; host.showPopover() } catch (e) { } // above the page's own dialogs too
    tag = el('tag'); shade.append(tag);
  }
  function sheet() { canvas = el('canvas'); shade.prepend(canvas); ctx = canvas.getContext('2d') }
  // the size of our own element, not of the window: a scroll bar is not part of it
  function wipe() { const k = devicePixelRatio; W = host.clientWidth; H = host.clientHeight; const w = Math.round(W * k), h = Math.round(H * k); if (canvas.width !== w || canvas.height !== h) { canvas.width = w; canvas.height = h } ctx.setTransform(k, 0, 0, k, 0, 0); ctx.clearRect(0, 0, W, H) }
  const snap = v => Math.round(v * devicePixelRatio) / devicePixelRatio;
  // a line that shows on anything: a middle green, with a light edge that only dark ground lets you see
  function stroke(path, dash) { ctx.setLineDash(dash || []); for (const [c, w] of [['rgb(255 255 255/.5)', 3], [LINE, 1]]) { ctx.strokeStyle = c; ctx.lineWidth = w; ctx.beginPath(); path(); ctx.stroke() } ctx.setLineDash([]) }
  const frameOf = (b, dash) => { const l = snap(b.l) + .5, t = snap(b.t) + .5; stroke(() => ctx.rect(l, t, Math.max(0, snap(b.l + b.w) - l - .5), Math.max(0, snap(b.t + b.h) - t - .5)), dash) };
  const ring = (o, i, c) => { ctx.fillStyle = c; ctx.beginPath(); for (const q of [o, i]) { const l = snap(q.l), t = snap(q.t); ctx.rect(l, t, snap(q.r) - l, snap(q.b) - t) } ctx.fill('evenodd') };
  function pill(text, x, y) { ctx.font = `600 11px ${FACE}`; const w = ctx.measureText(text).width + 12; x = Math.max(2, Math.min(x - w / 2, W - w - 2)); y = Math.max(2, Math.min(y - 9, H - 20)); ctx.fillStyle = SOLID; ctx.beginPath(); ctx.roundRect(x, y, w, 18, 7); ctx.fill(); ctx.strokeStyle = '#ffffff33'; ctx.lineWidth = 1; ctx.stroke(); ctx.fillStyle = ACCENT; ctx.textBaseline = 'middle'; ctx.fillText(text, x + 6, y + 9.5) }
  function place(b) { const s = seat(b, tag.offsetWidth, tag.offsetHeight, W, H); tag.style.transform = `translate(${Math.round(s.x)}px,${Math.round(s.y)}px)`; tag.className = 'tag on' }
  // at the foot of the screen. Also by transform: a changed left or top would count as a layout shift of the page
  function hint(...kids) { tag.replaceChildren(row(...kids)); tag.style.transform = `translate(${Math.round((root.clientWidth - tag.offsetWidth) / 2)}px,${innerHeight - 20 - tag.offsetHeight}px)`; tag.className = 'tag on' }
  function end(told) {
    clearTimeout(mark); cancelAnimationFrame(frame); frame = 0; if (stop) stop(); if (host) host.remove(); const was = name; host = shade = tag = canvas = ctx = stop = name = null; known.clear();
    if (told && was) kb.emit('tool', { name: null, ended: was }); // the person pressed Esc: the shell lets its button go
  }
  // pointing, shared by measure and colour: one look per frame however many moves come in; the page gets no clicks meanwhile
  function point({ show, pick, keys }) {
    const off = new AbortController(), o = { capture: true, signal: off.signal }; let x = -1, y = -1, now = null, held = false, moved = false;
    const draw = () => { frame = 0; if (moved && !held) now = at(x, y); moved = false; if (now && !now.isConnected) now = null; show(now) };
    const soon = () => { if (!frame) frame = requestAnimationFrame(draw) }, eat = e => { e.preventDefault(); e.stopImmediatePropagation() };
    addEventListener('pointermove', e => { if (held && Math.hypot(e.clientX - x, e.clientY - y) < 4) return; held = false; x = e.clientX; y = e.clientY; moved = true; soon() }, { ...o, passive: true });
    addEventListener('scroll', () => { moved = x >= 0; soon() }, { ...o, passive: true }); addEventListener('resize', soon, o);
    for (const t of ['pointerdown', 'mousedown', 'pointerup', 'mouseup', 'auxclick', 'dblclick', 'contextmenu']) addEventListener(t, eat, o);
    addEventListener('click', e => { eat(e); if (!held) now = at(e.clientX, e.clientY); if (now) pick(now, e); soon() }, o);
    addEventListener('keydown', e => {
      if (e.ctrlKey || e.metaKey || e.altKey) return; if (e.key === 'Escape') { eat(e); end(true); return }
      const kin = { ArrowUp: n => up(n), ArrowDown: n => n.firstElementChild || n.shadowRoot && n.shadowRoot.firstElementChild, ArrowLeft: n => n.previousElementSibling, ArrowRight: n => n.nextElementSibling }[e.key];
      if (kin) { eat(e); let n = now && kin(now); if (n === host) n = null; if (n) { now = n; held = true; moved = false } soon() } else if (e.key === 'Enter' && now) { eat(e); pick(now, e); soon() } else if (keys && now && keys(e.key, now)) { eat(e); soon() }
    }, o);
    stop = () => off.abort(); return soon;
  }

  // ---- the tools ----
  const facts = e => {
    const s = getComputedStyle(e), b = boxOf(e), n = p => parseFloat(s[p]) || 0, four = p => ['Top', 'Right', 'Bottom', 'Left'].map(d => n(p + d + (p === 'border' ? 'Width' : ''))), k = e.offsetWidth ? b.w / e.offsetWidth : 1;
    return { name: nameOf(e), b, k, pad: four('padding'), edge: four('border'), gap: four('margin'), text: ownText(e) || 'value' in e, font: `${round(n('fontSize'), 1)}/${s.lineHeight === 'normal' ? 'normal' : round(parseFloat(s.lineHeight), 1)} ${s.fontWeight} ${family(s.fontFamily)}`, inline: s.display === 'inline' };
  };
  const grow = (b, v, k) => ({ l: b.l - v[3] * k, t: b.t - v[0] * k, r: b.r + v[1] * k, b: b.b + v[2] * k });
  const PAD = '#8ab8ff', GAP = '#ffc845';
  function measure() {
    open(); sheet(); let pin = null; hint(el('b', 'Point'), el('i', 'click pins, Esc ends'));
    point({
      show(e) {
        const f = e && facts(e), p = pin && pin.isConnected ? boxOf(pin) : null; wipe(); if (!f) { tag.className = 'tag'; if (p) frameOf(p); return }
        const inner = grow(f.b, f.edge.map(v => -v), f.k), core = grow(inner, f.pad.map(v => -v), f.k), out = grow(f.b, f.inline ? [0, f.gap[1], 0, f.gap[3]] : f.gap.map(v => Math.max(0, v)), f.k);
        ring(out, f.b, GAP + '59'); ring(inner, core, PAD + '59');
        if (p && e !== pin) {
          frameOf(p); frameOf(f.b, [4, 3]); const g = gaps(p, f.b);
          for (const d of g) { const x = d.axis === 'x', half = v => snap(v) + .5, to = (a, b) => x ? ctx.lineTo(half(a), half(b)) : ctx.lineTo(half(b), half(a)), go = (a, b) => x ? ctx.moveTo(half(a), half(b)) : ctx.moveTo(half(b), half(a)); if (d.guide) stroke(() => { go(d.guide.edge, d.guide.from); to(d.guide.edge, d.guide.to) }, [2, 3]); stroke(() => { go(d.from, d.at); to(d.to - 1, d.at); for (const v of [d.from, d.to - 1]) { go(v, d.at - 4); to(v, d.at + 4) } }) }
          for (const d of g) { const m = (d.from + d.to) / 2; d.axis === 'x' ? pill('' + d.px, m, d.at) : pill('' + d.px, d.at, m) }
        } else frameOf(f.b);
        const rows = [row(el('b', `${round(f.b.w, 1)} \u00d7 ${round(f.b.h, 1)}`), el('i', f.name))]; if (f.pad.some(Boolean)) rows.push(row(key(PAD), el('i', 'padding'), sides(f.pad))); if (f.gap.some(Boolean)) rows.push(row(key(GAP), el('i', 'margin'), sides(f.gap))); if (f.text) rows.push(row(f.font));
        tag.replaceChildren(...rows); place(f.b);
      },
      pick(e) { pin = pin === e ? null : e; if (pin) { const f = facts(e); kb.emit('tool', { name: 'measure', pinned: { name: f.name, w: round(f.b.w, 1), h: round(f.b.h, 1), padding: sides(f.pad), margin: sides(f.gap), font: f.font } }) } },
      keys(k, e) { if (k !== 'c') return false; const f = facts(e); kb.emit('tool', { name: 'measure', copy: `width: ${round(f.b.w, 1)}px; height: ${round(f.b.h, 1)}px; padding: ${sides(f.pad).replace(/(\d)(?= |$)/g, '$1px')}; margin: ${sides(f.gap).replace(/(\d)(?= |$)/g, '$1px')};` }); return true }
    });
  }

  const both = c => ({ hex: hex(c), oklch: oklchText(c) });
  function colours() {
    open(); sheet(); let until = 0; hint(el('b', 'Point'), el('i', 'click copies, Esc ends'));
    const soon = point({
      show(e) {
        wipe(); if (!e) { tag.className = 'tag'; return } const k = inks(e), text = ownText(e) || 'value' in e, line = (c, w) => row(paint(c), el('b', hex(c)), el('i', w), oklchText(c)); frameOf(boxOf(e));
        const rows = []; if (text) rows.push(line(k.text, 'text')); rows.push(line(k.back, 'behind')); if (text) { const m = el(k.mark === 'fails' ? 'bad' : 'good', k.mark === 'fails' ? `needs ${k.need}` : k.mark); rows.push(row(el('b', k.ratio.toFixed(2)), m)) } if (k.picture) rows.push(row(el('warn', 'over a picture'))); if (performance.now() < until) rows.push(row(el('good', 'Copied')));
        tag.replaceChildren(...rows); for (const r of rows) r.style.marginBottom = r === rows[rows.length - 1] ? '' : '4px'; place(boxOf(e));
      },
      pick(e, how) { const k = inks(e), text = (ownText(e) || 'value' in e) !== how.shiftKey; kb.emit('tool', { name: 'colour', copy: hex(text ? k.text : k.back), text: both(k.text), behind: both(k.back), ratio: k.ratio, mark: k.mark, need: k.need, picture: k.picture }); until = performance.now() + 900; setTimeout(() => { if (name === 'colour') soon() }, 950) } // Shift: the other one of the two
    });
    // any pixel, also of pictures. The browser allows it only right after a click or a key in this page; without that pointing shows the colours the page asked for
    if (self.EyeDropper) new EyeDropper().open().then(r => { if (name !== 'colour') return; const v = r.sRGBHex, c = v[0] === '#' ? [1, 3, 5].map(i => parseInt(v.slice(i, i + 2), 16)).concat(1) : colour(v); kb.emit('tool', { name: 'colour', copy: hex(c), pixel: both(c) }); hint(paint(c), el('b', hex(c)), oklchText(c), el('good', 'Copied')) }, () => { });
  }

  // which of a list of families the text is really drawn with: loaded web fonts are known, for the others a width that differs from two fallbacks gives them away
  const here = new Map(); let ruler;
  function family(stack) {
    if (here.has(stack)) return here.get(stack); ruler = ruler || new OffscreenCanvas(1, 1).getContext('2d'); const wide = f => { ruler.font = '72px ' + f; return ruler.measureText('mmmMMMwwlliWQ@&0123').width }, web = [...doc.fonts], plain = /^(serif|sans-serif|monospace|cursive|fantasy|system-ui|math|emoji|fangsong|ui-[a-z-]+|-apple-system|BlinkMacSystemFont)$/i;
    const list = stack.match(/"[^"]*"|'[^']*'|[^,]+/g).map(s => s.trim().replace(/^["']|["']$/g, '')).filter(Boolean); let got = list[list.length - 1];
    for (const f of list) { const mine = web.filter(w => w.family.replace(/["']/g, '') === f); if (mine.length ? mine.some(w => w.status === 'loaded') : plain.test(f) ? !/^(-apple-system)$/.test(f) : ['monospace', 'serif'].some(g => wide(`"${f}",${g}`) !== wide(g))) { got = f; break } }
    here.set(stack, got); return got;
  }
  async function fonts() {
    here.clear(); const by = new Map(); let total = 0;
    for await (const e of every()) {
      if (/^(script|style|noscript|template|title|head)$/.test(e.localName)) continue; let n = 0; for (const t of e.childNodes) if (t.nodeType === 3) n += t.data.trim().length; if (!n || !seen(e)) continue;
      const s = getComputedStyle(e), f = family(s.fontFamily), k = [s.fontSize, s.fontWeight, s.fontStyle, s.lineHeight].join(' '); total += n;
      let F = by.get(f); if (!F) by.set(f, F = { name: f, web: [...doc.fonts].some(w => w.family.replace(/["']/g, '') === f), stack: s.fontFamily, letters: 0, styles: new Map() }); F.letters += n; let S = F.styles.get(k); if (!S) F.styles.set(k, S = { size: parseFloat(s.fontSize), weight: +s.fontWeight, italic: s.fontStyle !== 'normal', line: s.lineHeight === 'normal' ? null : round(parseFloat(s.lineHeight), 1), letters: 0, places: 0 }); S.letters += n; S.places++;
    }
    return { name: 'fonts', letters: total, families: [...by.values()].sort((a, b) => b.letters - a.letters).map(F => ({ ...F, share: round(F.letters / total * 100), styles: [...F.styles.values()].sort((a, b) => b.letters - a.letters) })) };
  }

  function grid(d) {
    open(true); const full = root.clientWidth; let l = 24, w = full - 48; // the page's own column if it has one in the middle, else the screen with a margin
    for (const e of doc.querySelectorAll('main,article,[class*=container],[class*=wrapper],[class*=content],body>*,body>*>*')) { if (e === host) continue; const b = boxOf(e), s = getComputedStyle(e), pl = parseFloat(s.paddingLeft) || 0, pr = parseFloat(s.paddingRight) || 0, cw = b.w - pl - pr; if (cw >= 320 && cw < full - 16 && Math.abs(b.l + pl - (full - b.r + pr)) < 3 && (w === full - 48 || cw > w)) { l = b.l + pl; w = cw } }
    const c = columns(w, d.columns, d.gutter), step = d.step || 8, g = el('grid'); shade.prepend(g); const rows = (n, a) => `repeating-linear-gradient(rgb(0 123 80/${a}) 0 1px,transparent 1px ${n}px)`;
    g.style.background = `${rows(step * 8, .24)},${rows(step, .1)},repeating-linear-gradient(90deg,rgb(0 123 80/.1) 0 ${c.size}px,transparent ${c.size}px ${c.size + c.gutter}px) ${l}px 0/${w}px 100% no-repeat`;
    hint(el('b', c.n + ' columns'), el('i', 'gap'), '' + c.gutter, el('i', 'width'), '' + round(w), el('i', 'grid'), '' + step);
    const off = new AbortController(), o = { capture: true, signal: off.signal }, fit = new ResizeObserver(() => { if (host) host.style.setProperty('height', doc.body.scrollHeight + 'px', 'important') }); if (doc.body) fit.observe(doc.body);
    addEventListener('keydown', e => { if (e.key === 'Escape') { e.preventDefault(); e.stopImmediatePropagation(); end(true) } }, o); let t; addEventListener('resize', () => { clearTimeout(t); t = setTimeout(() => { if (name === 'grid') { end(); name = 'grid'; grid(d) } }, 120) }, o); stop = () => { off.abort(); fit.disconnect(); clearTimeout(t) };
    return { name: 'grid', columns: c.n, gutter: c.gutter, width: round(w), left: round(l), step };
  }

  let refs = [];
  const ref = e => refs.push(new WeakRef(e)) - 1;
  const called = e => { // the name a screen reader would say
    const by = e.getAttribute('aria-labelledby'), tree = e.getRootNode(); if (by && by.split(/\s+/).some(i => { const t = tree.getElementById && tree.getElementById(i); return t && t.textContent.trim() })) return true; if ((e.getAttribute('aria-label') || '').trim() || (e.title || '').trim()) return true;
    if (e.localName === 'input' && /^(submit|reset)$/.test(e.type)) return true; if (e.localName === 'input' && e.type === 'button') return !!e.value.trim(); if (e.localName === 'input' && e.type === 'image') return !!(e.alt || '').trim();
    if (e.labels && [...e.labels].some(l => l.textContent.trim())) return true; if (/^(input|textarea|select)$/.test(e.localName)) return !!(e.placeholder || '').trim();
    return !!e.textContent.trim() || [...e.querySelectorAll('img[alt],svg title,[aria-label]')].some(k => (k.alt || k.getAttribute('aria-label') || k.textContent || '').trim());
  };
  async function outline() {
    refs = []; const out = { name: 'outline', headings: [], images: [], controls: [], contrast: [], unsure: 0, more: 0 }; let before = 0; const add = (l, v) => { if (l.length < 200) l.push(v()); else out.more++ };
    for await (const e of every()) {
      const n = e.localName, role = e.getAttribute('role'); if (/^(script|style|noscript|template|head|title|meta|link)$/.test(n) || !seen(e) || e.closest('[aria-hidden=true]')) continue;
      const h = /^h([1-6])$/.exec(n), level = role === 'heading' ? +e.getAttribute('aria-level') || 2 : h && !role ? +h[1] : 0;
      if (level) { const was = before; before = level; add(out.headings, () => ({ level, text: flat(e.textContent), empty: !e.textContent.trim() && !called(e), skips: level > was + 1, ref: ref(e) })) }
      if (n === 'img' && !e.hasAttribute('alt') && !/^(presentation|none)$/.test(role) && !(e.getAttribute('aria-label') || '').trim()) add(out.images, () => { const b = boxOf(e); return { file: flat((e.currentSrc || e.src).startsWith('data:') ? 'inline picture' : (e.currentSrc || e.src).split(/[?#]/)[0].split('/').pop(), 60), w: round(b.w), h: round(b.h), ref: ref(e) } });
      if ((/^(button|select|textarea)$/.test(n) || n === 'input' && e.type !== 'hidden' || n === 'a' && e.hasAttribute('href') || /^(button|link|checkbox|switch|tab|textbox|menuitem)$/.test(role)) && !called(e)) add(out.controls, () => ({ what: nameOf(e), kind: role || (n === 'input' ? e.type : n === 'a' ? 'link' : n), ref: ref(e) }));
      if (ownText(e) && !e.closest(':disabled,[aria-disabled=true]')) { const k = inks(e); if (k.mark === 'fails' && k.text[3] > 0) { if (k.picture) out.unsure++; else add(out.contrast, () => ({ text: flat([...e.childNodes].filter(t => t.nodeType === 3).map(t => t.data).join(' '), 60), ratio: k.ratio, need: k.need, colour: hex(k.ink), behind: hex(k.back), ref: ref(e) })) } }
    }
    out.first = out.headings.filter(h => h.level === 1).length; return out; // how many h1
  }
  function jump(n) {
    const e = refs[n] && refs[n].deref(); if (!e || !e.isConnected) return { gone: true }; e.scrollIntoView({ block: 'center', behavior: 'instant' }); clearTimeout(mark); if (host) host.remove(); open(); sheet(); let t = 0;
    const show = () => { if (!host || !e.isConnected) return; wipe(); const b = boxOf(e); frameOf({ l: b.l - 4, t: b.t - 4, w: b.w + 8, h: b.h + 8 }) }; show(); const off = new AbortController(); addEventListener('scroll', () => { cancelAnimationFrame(t); t = requestAnimationFrame(show) }, { capture: true, passive: true, signal: off.signal });
    stop = () => { off.abort(); cancelAnimationFrame(t) }; mark = setTimeout(() => { if (stop) stop(); stop = null; if (host) host.remove(); host = null }, 1600); return { gone: false };
  }

  async function vitals() {
    const got = { shift: [], event: [], long: [] }; let lcp = null, sent = 0, late = 0; const eyes = [], t0 = (performance.getEntriesByType('navigation')[0] || {}).activationStart || 0;
    const see = (type, f, more) => { try { const p = new PerformanceObserver(l => { l.getEntries().forEach(f); news() }); p.observe({ type, buffered: true, ...more }); eyes.push(p) } catch (e) { } };
    const sum = () => {
      const nav = performance.getEntriesByType('navigation')[0], all = performance.getEntriesByType('resource'), files = nav ? [nav, ...all] : all, fcp = performance.getEntriesByName('first-contentful-paint')[0], i = inp(got.event), shift = cls(got.shift), big = lcp && Math.max(0, lcp.startTime - t0);
      return { name: 'vitals', lcp: big == null ? null : { ms: round(big), what: lcp.element ? nameOf(lcp.element) : lcp.url ? 'picture' : 'gone', rate: rate(big, 2500, 4000) }, cls: { value: shift, rate: rate(shift, .1, .25), shifts: got.shift.length }, inp: i && { ...i, rate: rate(i.ms, 200, 500) }, fcp: fcp ? round(Math.max(0, fcp.startTime - t0)) : null, ttfb: nav ? round(Math.max(0, nav.responseStart - t0)) : null,
        bytes: files.reduce((n, f) => n + (f.transferSize || 0), 0), requests: files.length, unsaid: files.filter(f => !f.transferSize && !f.decodedBodySize).length, long: { count: got.long.length, ms: round(got.long.reduce((n, l) => n + l.duration, 0)), worst: round(Math.max(0, ...got.long.map(l => l.duration))) } }; // unsaid: servers that do not tell their sizes to other sites
    };
    const news = () => { if (!sent || late) return; late = setTimeout(() => { late = 0; if (name === 'vitals') kb.emit('tool', { name: 'vitals', data: sum() }) }, 1000) }; // the numbers grow while the page is used
    see('largest-contentful-paint', e => { lcp = e }); see('layout-shift', e => got.shift.push({ startTime: e.startTime, value: e.value, hadRecentInput: e.hadRecentInput })); see('event', e => { if (e.interactionId) got.event.push({ interactionId: e.interactionId, duration: e.duration }) }, { durationThreshold: 16 }); see('longtask', e => got.long.push({ duration: e.duration })); see('resource', () => { }, { buffered: false });
    stop = () => { eyes.forEach(p => p.disconnect()); clearTimeout(late) }; await new Promise(r => setTimeout(r, 120)); sent = 1; return sum();
  }

  kb.on.tool = d => {
    if (d.jump != null) return jump(d.jump);
    end(); const make = { measure, colour: colours, fonts, grid, outline, vitals }[d.name]; if (!make) return { name: null }; name = d.name;
    return make(d) || { name: d.name };
  };
  return pure;
})(globalThis)
