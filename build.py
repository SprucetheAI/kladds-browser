#!/usr/bin/env python
"""Builds "Kladds Browser.exe" with the C# compiler that is part of Windows: python build.py [folder]
Downloads nothing. The three WebView2 files come from the SDK already on this PC (see SDK), or from the folder itself if they are there."""
import os, shutil, subprocess, sys, time
from pathlib import Path

HERE = Path(__file__).resolve().parent
SDK = Path(os.environ.get("WEBVIEW2_SDK", r"F:\Claude\downloads\webview2\pkg"))
NET = Path(os.environ["SystemRoot"]) / "Microsoft.NET/Framework64/v4.0.30319"
LIBS = ["System.Core.dll", "System.Web.Extensions.dll", "System.Windows.Forms.dll", "System.Drawing.dll", "System.Security.dll", "System.Management.dll", "System.Runtime.dll", "System.IO.Compression.dll", "System.IO.Compression.FileSystem.dll", "System.Net.Http.dll"]


def compile_(out: Path, sources, extra=(), kind="winexe"):
    core = out.parent / "Microsoft.Web.WebView2.Core.dll"
    out.parent.mkdir(parents=True, exist_ok=True)
    for f in ("lib/net462/Microsoft.Web.WebView2.Core.dll", "runtimes/win-x64/native/WebView2Loader.dll"):
        if not (out.parent / Path(f).name).exists():
            shutil.copy2(SDK / f, out.parent)
    got = subprocess.run([str(NET / "csc.exe"), "/nologo", f"/target:{kind}", "/platform:x64", "/optimize+", "/warnaserror+", f"/win32manifest:{HERE / 'src/app.manifest'}", *(f"/r:{NET / x}" for x in LIBS), f"/r:{core}", *extra, f"/out:{out}", *map(str, sources)], capture_output=True, timeout=90, creationflags=0x08000000)
    if got.returncode:
        raise SystemExit(got.stdout.decode("mbcs", "replace").strip())


def build(to: Path) -> Path:
    to.mkdir(parents=True, exist_ok=True)
    exe, new = to / "Kladds Browser.exe", to / "new.exe"
    parts = [p for d in ("ui", "brand") for p in sorted((HERE / d).rglob("*")) if p.is_file()]
    icon = HERE / "brand/browser.ico"
    compile_(new, sorted((HERE / "src").glob("*.cs")), [*(f"/resource:{p},{p.name}" for p in parts), *([f"/win32icon:{icon}"] if icon.exists() else [])])
    for old in to.glob("*.old"):
        try:
            old.unlink()
        except OSError:
            pass
    if exe.exists():  # a running program keeps its old copy
        exe.rename(to / f"{int(time.time())}.old")
    new.rename(exe)
    for f in ("LICENSE", "LICENCES.txt"):
        if (HERE / f).exists():
            shutil.copy2(HERE / f, to)
    lic = SDK / "LICENSE.txt"
    if lic.exists():
        shutil.copy2(lic, to / "webview2-LICENSE.txt")
    for d in ("helper",):  # copied file by file and never emptied: a running browser has it loaded
        for p in (HERE / d).rglob("*"):
            if p.is_file():
                q = to / d / p.relative_to(HERE / d)
                q.parent.mkdir(parents=True, exist_ok=True)
                shutil.copy2(p, q)
    return exe


if __name__ == "__main__":
    out = build(Path(sys.argv[1] if len(sys.argv) > 1 else HERE / "out"))
    print(f"built {out}, {out.stat().st_size // 1024} KB")
