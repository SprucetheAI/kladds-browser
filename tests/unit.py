#!/usr/bin/env python
"""Builds src/base.cs + src/<name>.cs + tests/<name>_test.cs as a console program and runs it: python tests/unit.py keys crx ...
Each runs in its own folder under trial/ and must print a last line "ok <n>"; anything else is a failure."""
import os, subprocess, sys
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path

HERE = Path(__file__).resolve().parent.parent
sys.path.insert(0, str(HERE))
import build


def one(name):
    at = HERE / "trial" / name
    at.mkdir(parents=True, exist_ok=True)
    exe = at / f"{name}_test.exe"
    try:
        ui = [f"/resource:{p},{p.name}" for p in sorted((HERE / "ui").glob("*")) if p.is_file()]
        build.compile_(exe, [HERE / "src/base.cs", HERE / f"src/{name}.cs", HERE / f"tests/{name}_test.cs"], ui, "exe")
        got = subprocess.run([str(exe)], capture_output=True, timeout=100, cwd=at, env={**os.environ, "KLADDS_BROWSER_TRIAL": str(at / "data")}, creationflags=0x08000000)
        text = (got.stdout + got.stderr).decode("utf-8", "replace").strip()
        return name, got.returncode == 0 and text.splitlines()[-1:] != [] and text.splitlines()[-1].startswith("ok "), text
    except SystemExit as x:
        return name, False, str(x)
    except subprocess.TimeoutExpired:
        return name, False, "timeout"


if __name__ == "__main__":
    names = sys.argv[1:] or sorted(p.name[:-8] for p in (HERE / "tests").glob("*_test.cs"))
    with ThreadPoolExecutor(2) as pool:
        done = list(pool.map(one, names))
    for name, good, text in done:
        print(f"{'PASS' if good else 'FAIL'} {name}: {text.splitlines()[-1] if good else text}")
    sys.exit(0 if all(g for _, g, _ in done) else 1)
