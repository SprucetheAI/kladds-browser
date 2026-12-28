STATUS: WebView2 version frozen 2026-12-28, installed for trying, never pushed. The way forward is [our own Chromium](CHROMIUM.md)
STAMP: 2026-12-28 · the lists below follow what was run; what was not run says so

# Kladds Browser: what was asked, and where it stands

A light work and development browser: modes instead of ten windows, tabs that sleep, our own tools built in, and a door for AI that never takes the person's own window. Free and open source (MIT). What costs us a server is paid, with a small free part.

## The asks

| Ask | How it is answered | State |
|---|---|---|
| Own browser on open-source Chromium, light, fast | C# shell on WebView2, Microsoft's Chromium. The engine itself is closed; our own Chromium is next, see [CHROMIUM.md](CHROMIUM.md) | built, frozen |
| Rust | Not used: the shell is thin, the weight is in the engine. The engine sits behind `src/engine.cs` | decided |
| Answers the complaints about Chrome, Brave, Firefox, Opera | Memory shown per tab, sleep, no feeds, no ads, no popups for permissions, AI off from the start | built |
| Modes: Work, Personal, Develop, own ones; other Google accounts at the same time | One engine profile per mode, saved tabs per mode, one tab can borrow another mode's login. Click cycles, right click for options | built, Google sign-in not tried |
| Sleep and memory | Quiet, nap after 3 min, asleep after 45 min or when memory is short; never with sound, a call, a download, typed words or a pin | built |
| Glassy, spacious, in the family look | KLADDS tokens, own see-through menus | built |
| Ad blocker where Brave has it, downloads to its right | Shield at the end of the address row, then the download sign; both are KDownloader | built |
| Side panel: Kladds, Spotify, Discord, notes, later, own sites | `ui/side.js` | built |
| Other programs as tabs | Owned windows, `src/docks.cs` | built, not tried with Spotify and Store apps |
| Measuring tools | `ui/measure.js` | built |
| AI native, and a version only for AI | `--mcp` and `--ai-only`; asks before a login is used and before it buys, sends or deletes | built, whole path not proven |
| Extensions and the Chrome Web Store | Packages are checked against the store's signature; daily updates | built, never run with a real store package |
| Password manager with autofill, free only here, sync paid | `src/keys.cs`, sealed for the Windows user, Windows Hello | local part built; sync not begun |
| Notifications in the browser when it is in front | Quiet bell and own messages | built |
| Reminders from Kladds | Read from the family folder | built |
| VPN | A route (proxy) per mode; if it cannot be set, nothing of that mode opens. A VPN service of our own is paid and later | route built |
| Bookmarks, history, cookies, scripts per site, private, find, split view, groups, vertical tabs | shell and own pages | built, partly walked |
| Colours that follow the OS | Family colour, light and dark | built |
| Home page: search, sites, Kladds login or showcase | `ui/home.js` | built |
| Bring bookmarks, history and tabs from the old browsers | `src/import.cs`, only reads | built |

## Before it goes to anyone

1. `tests/test_browser.py` green in one run. The last full run (2026-12-28) passed 21 of 23, the other two passed on their own.
2. Start time against Chrome. Memory was measured with six sites: 282 MB against 609 MB (Chrome without a window, ours with background tabs held low).
3. By hand: Google sign-in, Netflix and Spotify, a store extension, Windows Hello, a real program as a tab.
4. A walk in light, vertical tabs, downloads and the AI question card.

## Later, each a piece of its own

Password sync and VPN (server, paid) · phone · Kladds tasks and docs deeper in Work mode.
