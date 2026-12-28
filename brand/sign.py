#!/usr/bin/env python
"""The browser's sign in the KLADDS family: a world cut from blocks with a coloured road across it. python -I brand/sign.py (needs F:/Claude/kladds-brand)"""
import sys
from pathlib import Path
sys.path.insert(0, r"F:\Claude\kladds-brand")
import blocks, make
HERE = Path(__file__).resolve().parent
# an octagon, cut from lower left to upper right; the road is the third block and runs past both edges
UP = [(149, 49), (330, 49), (64, 315), (64, 134)]
LOW = [(448, 197), (448, 378), (363, 463), (182, 463)]
ROAD = [(376, 49), (448, 49), (448, 151), (136, 463), (64, 463), (64, 361)]
blocks.SIGNS["browser"] = make.SIGNS["browser"] = [("ink", UP), ("ink", LOW), ("hue", ROAD)]
blocks.HUE["browser"] = make.HUE["browser"] = "#dba6f7"
blocks.PAPER["browser"] = make.PAPER["browser"] = "#9a5fc0"
make.FAMILY["browser"] = ("browser", "ladds", "Browser")
pics = {t: [blocks.tile("browser", s, t) for s in make.SIZES] for t in ("dark", "light")}
make.ico(HERE / "browser.ico", pics["dark"])
(HERE / "browser.svg").write_text(make.big("browser", "dark"), encoding="utf-8", newline="\n")
(HERE / "browser-small.svg").write_text(make.big("browser", "dark", True), encoding="utf-8", newline="\n")
(HERE / "k.svg").write_text(make.sign("bar", "#a6ecc6", "#a6ecc6"), encoding="utf-8", newline="\n")
(HERE / "browser-logotype.svg").write_text(make.logotype("browser", make.INK, blocks.HUE["browser"]), encoding="utf-8", newline="\n")
if len(sys.argv) > 1:
    from PIL import Image
    im = Image.new("RGB", (900, 300), "#2b2838"); x = 20
    for s in (256, 128, 64, 48, 32, 24, 20, 16): p = blocks.tile("browser", s, "dark"); im.paste(p, (x, 20), p); x += s + 14
    x = 20
    for k in ("os", "pc", "downloader", "omni", "browser", "video", "studio"): pass
    im.save(sys.argv[1])
