// Popovers. A page lies in its own window above the shell, so what must stand over it stands in a small see-through window. The shell writes straight into it: one process for both.
const Pop = {
  docs: {}, now: null, last: 0,
  async doc(name) { if (this.docs[name]) return this.docs[name]; if (this.making) return this.making; return this.making = (async () => { const w = open('pop.html', name); for (let i = 0; i < 200; i++) { await wait(15); try { if (w.location.href !== 'about:blank' && w.document.readyState === 'complete' && w.document.body?.className === 'pop') break } catch { } } this.making = null; const d = this.docs[name] = w.document; dress(d); d.fonts.load('600 20px "Bricolage Grotesque"').catch(() => { }); d.addEventListener('keydown', keys); d.addEventListener('contextmenu', e => e.preventDefault()); return d })() },
  // at: an element of the shell or {x,y}. o: width, side ('left'|'right' edge that lines up), type (needs the keyboard), key (same thing again closes it)
  async show(at, body, o = {}) {
    const key = o.key || at; if (!o.keep && this.shut === key && performance.now() - this.last < 260) { this.shut = null; return }
    if (this.now && this.now.key !== key) this.hide(); const mine = this.now = { key, o, at, body, type: !!o.type }; const d = await this.doc('menu'); if (this.now !== mine) return;
    const g = h('div.glass', { role: o.role || 'dialog', style: { width: (o.width || 280) + 'px' } }, body); mine.glass = g; d.body.replaceChildren(g); await this.fit(true); if (this.now !== mine) return; mine.seen = new ResizeObserver(() => this.fit()); mine.seen.observe(g); if (o.type) setTimeout(() => (g.querySelector('[autofocus]') || g.querySelector('input'))?.focus(), 40); return mine;
  },
  async fit(first) {
    const m = this.now; if (!m || !m.glass) return; const g = m.glass, o = m.o, r = m.at.nodeType ? m.at.getBoundingClientRect() : { left: m.at.x, right: m.at.x, bottom: m.at.y, top: m.at.y, width: 0 }, w = o.width || 280; g.style.maxHeight = Math.max(160, innerHeight - r.bottom - 34) + 'px'; const t = Math.ceil(g.getBoundingClientRect().height / (g.currentCSSZoom || 1)); if (!t) return;
    let x = o.side === 'right' ? r.right - w : o.side === 'mid' ? r.left + r.width / 2 - w / 2 : r.left, y = r.bottom + (m.at.nodeType ? 7 : 2); x = Math.max(8, Math.min(x, innerWidth - w - 8)); if (!m.at.nodeType && y + t > innerHeight - 8) y = Math.max(8, innerHeight - t - 8); g.style.setProperty('--ox', Math.round(Math.max(14, Math.min(w - 14, r.left + r.width / 2 - x))) + 'px');
    const at = [x - 20, y - 14, w + 40, t + 40]; if (!first && m.box && at.every((v, i) => Math.abs(v - m.box[i]) < 1)) return; m.box = at; const glass = await ask('pop', { name: 'menu', at, type: m.type }); if (this.now !== m) return; if (glass) under(g, glass); if (first) g.classList.add('in');
  },
  // new content in the open popover, same place
  fill(body) { if (this.now?.glass) { const g = this.now.glass; g.replaceChildren(...[body].flat()) } },
  hide(why) { const m = this.now; if (!m) return; this.now = null; m.seen?.disconnect(); if (why !== 'gone') tell('unpop', { name: 'menu' }); this.docs.menu?.body.replaceChildren(); this.shut = m.key; this.last = performance.now(); m.o.closed?.() }
};
const GUARD = { dark: [.4, .4, .4, .4, .4, .53, .62, .68, .73, .76, .79], light: [.78, .76, .73, .69, .63, .55, .43, .4, .4, .4, .4] };
function under(g, p) { const dark = document.documentElement.dataset.theme !== 'light', v = (dark ? p.top : p.low) * 10, t = GUARD[dark ? 'dark' : 'light']; g.style.setProperty('--strength', Math.max(t[Math.floor(v)], t[Math.ceil(v)], .62)); g.style.setProperty('--under', `url(${p.img})`) }
function dress(d) { const a = document.documentElement, b = d.documentElement; b.dataset.theme = a.dataset.theme; b.style.setProperty('--hue', a.style.getPropertyValue('--hue')); if (a.style.getPropertyValue('--k-accent')) b.style.setProperty('--k-accent', a.style.getPropertyValue('--k-accent')); else b.style.removeProperty('--k-accent') }
on('unpop', d => { if (d.name === 'menu' && d.why !== 'done') Pop.hide('gone') });
addEventListener('pointerdown', e => { const m = Pop.now; if (m && !m.o.stay?.contains(e.target)) Pop.hide() }, true);

// ---- a menu: [{icon, face, label, sub, key, run, bad, check, off, items}] , '-' is a line
function menu(list, o = {}) {
  const box = h('div.col.scroll', { role: 'menu', style: { gap: '1px' } });
  for (const x of list) { if (!x) continue; if (x === '-') { if (box.lastChild && !box.lastChild.matches('.line')) box.append(h('div.line')); continue } if (x.nodeType) { box.append(x); continue }
    const b = h('button.row' + (x.bad ? '.bad' : ''), { role: 'menuitem', disabled: x.off, style: { opacity: x.off ? .4 : null, 'min-height': x.sub ? '46px' : '36px' }, onclick: e => { if (x.items) { Pop.fill(menu([{ icon: 'back', label: x.label, run: () => { Pop.fill(menu(list, o)); return true } }, '-', ...x.items], o)); return } if (x.run(e) !== true) Pop.hide() } }, x.face || (x.icon ? icon(x.icon, 17) : x.img ? h('img', { src: x.img, width: '16', height: '16', alt: '' }) : null), h('span.grow', h('div', x.label), x.sub ? h('small', x.sub) : null), x.check ? icon('check', 16) : null, x.key ? h('kbd', x.key) : null, x.items ? icon('right', 15) : null); box.append(b) }
  if (box.lastChild?.matches('.line')) box.lastChild.remove(); return box;
}
const openMenu = (at, list, o = {}) => Pop.show(at, menu(list, o), { width: 262, role: 'menu', ...o });
function toggle(label, value, run, sub, ic) { const s = h('button.sw', { role: 'switch', 'aria-checked': String(!!value), 'aria-label': label, onclick: async () => { const v = s.getAttribute('aria-checked') !== 'true'; s.setAttribute('aria-checked', String(v)); try { await run(v) } catch { s.setAttribute('aria-checked', String(!v)) } } }); return h('div.row', ic ? icon(ic, 18) : null, h('div.grow', h('div', label), sub ? h('small', { style: { 'white-space': 'normal' } }, sub) : null), s) }
function choose(list, value, run) { const s = h('div.seg', { role: 'group' }); const draw = v => s.replaceChildren(...list.map(([k, label, ic, tip]) => h('button', { 'aria-pressed': String(k === v), title: tip || (ic ? label : null), 'aria-label': label, onclick: () => { draw(k); run(k) } }, ic ? icon(ic, 16) : label))); draw(value); return s }
const disc = (ic, title, run, cls = '') => h('button.disc' + cls, { title, 'aria-label': title, onclick: run }, icon(ic));

// ---- messages at the top right, inside the browser ----
const Toast = {
  list: new Map(),
  async put(id, body, ms) { const d = await Pop.doc2(); let box = d.querySelector('.toasts'); if (!box) d.body.append(box = h('div.toasts')); this.list.get(id)?.el.remove(); const g = h('div.glass.in', { role: 'alert' }, body); box.append(g); clearTimeout(this.list.get(id)?.t); this.list.set(id, { el: g, t: ms ? setTimeout(() => this.drop(id), ms) : 0 }); while (this.list.size > 4) this.drop(this.list.keys().next().value); this.fit() },
  drop(id) { const x = this.list.get(id); if (!x) return; clearTimeout(x.t); x.el.remove(); this.list.delete(id); this.fit() },
  async fit() { const d = Pop.docs.toast, box = d?.querySelector('.toasts'); if (!box || !this.list.size) { this.box = null; tell('unpop', { name: 'toast' }); return } const w = 380, t = Math.ceil(box.getBoundingClientRect().height), y = $('#body').getBoundingClientRect().top; const p = await ask('pop', { name: 'toast', at: [$('#panes').getBoundingClientRect().right - w - 4, y - 4, w, t + 44] }); if (p) this.glass = p; if (this.glass) for (const g of box.children) under(g, this.glass) }
};
Pop.doc2 = async function () { if (this.docs.toast) return this.docs.toast; await this.doc('menu'); return this.doc('toast') };
function say(text, kind, more) { $('#live').textContent = text; const id = 'say' + (say.n = (say.n || 0) + 1); Toast.put(id, [icon(kind === 'bad' || kind === 'warn' ? 'stop' : 'check', 18), h('span.grow', text), more ? h('button.btn', { onclick: () => { Toast.drop(id); more[1]() } }, more[0]) : null], more ? 7000 : 3200); if (Toast.last) Toast.drop(Toast.last); Toast.last = more ? null : id }
on('say', d => say(d.text, d.kind));
on('toast', d => Toast.put(d.id, [face(d.host, d.title, 30), h('button.grow', { style: { 'text-align': 'left' }, onclick: () => { tell('noted', { id: d.id, to: 'click' }); if (d.page) tell('select', { id: d.page }); Toast.drop(d.id) } }, h('b', d.title), h('div.dim', d.text || d.host)), h('button.disc.small', { 'aria-label': 'Close', onclick: () => { tell('noted', { id: d.id, to: 'close' }); Toast.drop(d.id) } }, icon('close', 15))], 9000));
on('untoast', d => Toast.drop(d.id));
