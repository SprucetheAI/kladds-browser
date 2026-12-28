# Kladds Browser

A light browser for work. Your tabs live in modes (Work, Personal, Develop, your own), each with its own logins. Tabs you do not use go to sleep. An AI can work in it without touching your window, and asks before it uses a login or presses anything that counts.

Windows 11. Free, MIT. Early: nothing here is ready for daily use.

There are two versions. The one in `src/` is a shell around Microsoft Edge WebView2 and is no longer developed. The way forward is our own build of open-source Chromium with the same interface: [docs/CHROMIUM.md](docs/CHROMIUM.md), built by `.github/workflows/chromium.yml`.

## Build

    python build.py out

Uses the C# compiler that is part of Windows and downloads nothing. It needs the WebView2 SDK on the PC; `WEBVIEW2_SDK` says where.

## Test

    python tests/unit.py keys crx import pilot docks
    python tests/test_browser.py out

The second one needs Playwright. It starts a trial copy with its own data on pages from this PC, and never uses your mouse, keyboard or focus.

## For an AI

    "Kladds Browser.exe" --mcp

speaks MCP over standard input and output. It has to be switched on in Settings, AI. `--ai-only` runs it with no window until there is a question for you.

## Where things are

`src/` the host · `ui/` everything you see · `helper/` the small extension that sets a mode's route · `docs/PLAN.md` what is done and what is not · `docs/CONTRACT.md` how the parts talk · `LICENCES.txt` what comes from others
