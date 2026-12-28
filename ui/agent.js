// In every page, in a script world the page cannot see. `kb` is the only way in and out; the host asks kb.next() again and again and gets what happened.
if (!self.kb) self.kb = (() => {
  const queue = [], on = {}; let wake = null;
  const kb = {
    on,
    emit(n, d) { queue.push({ n, d }); if (wake) { const w = wake; wake = null; setTimeout(w, 0) } },
    next() { return new Promise(r => { const go = () => { wake = null; r(queue.splice(0)) }; if (queue.length) go(); else wake = go }) },
    call(n, d) { if (!on[n]) throw new Error('no ' + n); return on[n](d || {}) }
  };
  // words typed and not sent: a page with those is never put to sleep
  let dirty = false; const say = v => { if (v !== dirty) { dirty = v; kb.emit('form', { on: v }) } };
  addEventListener('input', e => { if (!e.isTrusted) return; const t = e.composedPath()[0]; if (!t || !t.closest) return; const text = t.isContentEditable || t.localName === 'textarea' || t.localName === 'input' && /^(text|email|tel|url|number|date|datetime-local|)$/.test(t.type); if (text && !t.closest('[role=search],form[action*=search]') && t.name !== 'q') say(!!(t.isContentEditable ? t.textContent : t.value)) }, { capture: true, passive: true });
  { const t = document.activeElement; if (t && /^(input|textarea)$/.test(t.localName) && t.type !== 'password' && t.name !== 'q' && t.value && t.value !== t.defaultValue) say(true) } // typed before we were here
  addEventListener('submit', () => say(false), { capture: true, passive: true });
  // Shift and a click: beside this page instead of in a window of its own
  addEventListener('click', e => { if (!e.isTrusted || !e.shiftKey || e.ctrlKey || e.button) return; const a = e.composedPath().find(x => x.localName === 'a' && x.href); if (a && /^https?:/.test(a.href)) { e.preventDefault(); e.stopImmediatePropagation(); kb.emit('beside', { url: a.href }) } }, true);
  on.scroll = d => { const go = () => scrollTo({ top: d.y, behavior: 'instant' }); go(); let n = 0; const t = setInterval(() => { if (Math.abs(scrollY - d.y) < 4 || ++n > 12) clearInterval(t); else go() }, 150) };
  on.text = () => ({ title: document.title, text: (document.querySelector('main,article') || document.body).innerText.slice(0, 60000), picked: String(getSelection()) });
  return kb;
})();
