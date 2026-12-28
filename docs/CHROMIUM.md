STATUS: the way forward, decided 2026-12-28. Our interface runs on real Chromium; the first own build runs on GitHub (Actions, "Chromium")
STAMP: 2026-12-28 · `python chromium/try.py` 9 of 9 on Google Chrome 159; build hours and prices read from real runs the same day

# Kladds Browser on our own Chromium

The WebView2 version (`src/`) is frozen: only what stops it from being used gets fixed. The interface (`ui/`) serves both.

## What makes this possible

Chromium has a browser window whose whole interface is a web page: Webium, `chrome/browser/ui/webui_browser/` in its source, feature `kWebium`, off by default. Our interface is web pages already, and it talks to its host through one small bridge. `chromium/bridge.js` answers that bridge from Chromium's own tabs. `chromium/try.py` shows it in the Google Chrome that is already installed, so the interface can be worked on without building Chromium.

Pictures: `docs/pictures/chromium-page.png`, `docs/pictures/chromium-home.png`.

## What it costs

| Way | Time for one full Windows build | Price | Source |
|---|---|---|---|
| GitHub's standard machines, public repository | about 32 hours, in stages of up to 6 | free | ungoogled-chromium-windows 159.0.8154.112, build-x64 of 2026-12-18 |
| Depot, 64 processors | 57 minutes | about 15 dollars (0.256 a minute) | helium-windows, build of 2026-12-18 |

Memory, one Wikipedia page, empty profile: Chrome 179 MB, Chrome with Webium 186 MB.

## Steps, each with its stop

1. **First own build.** Chromium stable with our name, sign, video codecs and Webium on. Stop and rethink if it has not come out of the free machines after three tries.
2. **Our interface inside it.** `ui/` as a built-in page, read from the disk while developing, so a change to the design needs no build. Modes become Chromium profiles.
3. **What Webium lacks.** 53 places in `webui_browser_window.cc` say "not implemented" (2026-12-28): the download list, some dialogs, the save-bookmark window. Ours replace the ones that are needed.
4. **Our tools.** Ad blocker and KDownloader as built-in extensions, passwords, AI door, programs as tabs. Import, programs as tabs and the KDownloader link can live on as a small helper from `src/`.
5. **Before anyone else gets it.** Updates that install themselves, a signed installer, and a new build for each Chrome security release (every two weeks).

## Risks

- **Netflix and Spotify in the page** need Google's Widevine. Small browsers fetch the module from Chrome's updater; a proper licence is Google's to give. Not tried.
- **Webium is unfinished** and Google may change or drop it. It was worked on up to 2026-12-22.
- **Video codecs (H.264, AAC)** are patented; handing out a build with them may need a licence. To be settled before it is given to anyone.
- **Sync with a Google account** is for Chrome only. Signing in to Google's sites is something else and has not been tried.
