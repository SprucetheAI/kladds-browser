STATUS: what a person expects from a browser, and where ours stands on Chromium
STAMP: 2026-12-28 · "works" means checked by `chromium/try.py`, `chromium/more.py` or `chromium/drag.py` on Google Chrome 159 with our interface on it

# Features

**Works** is checked. **Build 2** has its interface ready and waits for our own Chromium with a few added lines (see the end). **Chromium's** works by itself, in Chromium's own look, until ours replaces it. **To make** is not there yet.

| Feature | State |
|---|---|
| Open, close, reopen, reorder tabs; back, forward, typed address or search | works |
| Pull a tab out into a new window, drop it into another window | works, with a real mouse on GitHub's machine |
| Move a tab to a new window from its menu; new window; double a tab | works (new window and double: same function, not checked apart) |
| Pin, mute, group with name and colour | works |
| Two pages side by side | works |
| Keep for later | works |
| Bookmarks: star, bar, folders, manager page | works |
| History: page, search, suggestions while typing | works |
| Zoom | works |
| One title bar, ours | build 2: today Windows puts its own above ours |
| Cookies per site, clear a site, clear everything | works |
| Downloads: list, pause, go on, stop, clear | works; "open" and "show in folder" not checked |
| Tabs to sleep, memory per tab | sleep and waking work, memory in build 2 |
| Print, save, developer tools, task manager | build 2; the keyboard shortcuts are Chromium's |
| Find on the page | Chromium's bar; ours in build 2 |
| Extensions: list, switch on and off, remove | list and switch work, remove not checked (Chrome asks first) |
| An extension's own window from our bar | build 2 |
| Private window | opens, apart from the others |
| Chrome Web Store, Google sign-in on sites | build 2 has to show it |
| Netflix, Spotify | build 2 has to show it, needs Google's module |
| Permissions (camera, place, notifications) | Chromium's |
| Translate, reader view, spell check | Chromium's |
| Passwords, fill in forms | our own manager exists for the old version, to be moved |
| Modes with their own logins | build 3: each mode becomes a Chromium profile |
| Ad blocker and KDownloader built in | build 3, as built-in extensions |
| AI door, programs as tabs, import from other browsers | exist for the old version, to be moved as a helper program |
| Updates that install themselves, installer, default browser | before anyone else gets it |

## The added lines for build 2

1. `chrome/common/extensions/api/_api_features.json`: our page may use tabs, windows, bookmarks, history, downloads, sessions, tabGroups, management, cookies, browsingData, processes, topSites and scripting. Chromium already does this for its own pages. Some of these were written with an extension in mind and may refuse a page; build 2 shows which.
2. `browser.mojom` and `webui_browser_page_handler`: one call, `RunCommand(id)`, for a fixed list: print, save, find, developer tools, task manager, source, new window, private window, full screen.
3. `webui_browser_window.cc`: no Windows title bar above ours (already in `chromium/build.py`; resizing at the edges has to be checked).
4. `ui/` as the page of the window, read from disk while developing.
