# How the parts fit (for builders)

C# 5 only (the csc.exe of .NET Framework 4: no `$""`, `?.`, `nameof`, `out var`, `=>` members). Warnings are errors. No new libraries. Few, tidy lines; comments say why. Code and texts in plain English, no em dashes.

**Base** (`src/base.cs`): JSON, atomic files, sealing for this Windows user, `Sql`, `Base.Data`, `Base.Trial`, `Base.Log` (never addresses, titles or typed text), `Base.OnUi`.

**Page script world.** The host puts `ui/agent.js` into a separate script world ("kb") of each page, which the page cannot see. In it lives one object:
- `kb.emit(name, data)` page to host. The host adds the frame's real address itself and never trusts one sent by the script.
- `kb.on[name] = function (data) { return result }` host to page. The host calls `kb.on.fill({...})` and gets the returned JSON value or promise.
- Anything drawn into a page sits in one element with a closed shadow root, all styles inside it, `z-index:2147483647`, reduced motion respected, removed completely when it ends.

**Shell calls.** Every module offers `static object Call(string what, object d)`; `d` is parsed JSON; an exception's message is shown to the person, so it is written for them.

**Look.** KLADDS tokens (`ui/tokens.css`), accent `var(--k-accent)`, controls 36 px discs and 16 px radius tiles, a drawing plus one or two words.
**Tests.** `tests/<name>_test.cs` has a `Main`, checks real behaviour, prints `ok <count>` last. Run: `python tests/unit.py <name>`. Never the person's real data, windows, mouse, keyboard or focus; no internet; nothing left running.
