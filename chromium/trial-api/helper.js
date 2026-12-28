// tells what changed; try.py collects it and asks for the rest
self.news = new Set();
for (const ns of ['tabs', 'tabGroups', 'windows', 'bookmarks', 'sessions', 'downloads', 'management']) for (const k in chrome[ns]) if (/^on[A-Z]/.test(k) && chrome[ns][k].addListener) chrome[ns][k].addListener(() => { news.add(ns) });
self.take = () => { const l = [...news]; news.clear(); return l };
self.lend = async (path, a) => { const [ns, fn] = path.split('.'); try { return { ok: (await chrome[ns][fn](...a)) ?? null } } catch (e) { return { error: String(e.message || e) } } };
