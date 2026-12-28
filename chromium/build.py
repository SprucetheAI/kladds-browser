"""Builds Kladds Browser from Chromium's source on Windows, in stages that fit a machine that is taken away after six hours.
    python chromium/build.py [minutes this stage may take]
Every stage fetches the same source again and gives all files the same date, so only out/ travels from stage to stage (work/out.7z). Prints done=true when the browser is packed (work/kladds-browser.zip)."""
import concurrent.futures, hashlib, json, os, shutil, signal, subprocess, sys, time
from pathlib import Path

VERSION = "159.0.8154.113"  # the stable version of the day; a newer one is only this line
T0, MINUTES = time.time(), float(sys.argv[1]) if len(sys.argv) > 1 else 285
HERE = Path(__file__).resolve().parent
ROOT = Path(os.environ.get("KB_ROOT") or ("D:/kb" if os.path.exists("D:/") and shutil.disk_usage("D:/").free > shutil.disk_usage("C:/").free else "C:/kb"))
SRC, OUT, TOOLS, WORK = ROOT / "src", ROOT / "src/out/kb", ROOT / "depot_tools", Path(os.environ.get("KB_WORK", HERE.parent / "work"))
ZIP = shutil.which("7z") or r"C:\Program Files\7-Zip\7z.exe"
ENV = {**os.environ, "PATH": f"{TOOLS};{os.environ['PATH']}", "DEPOT_TOOLS_WIN_TOOLCHAIN": "0", "DEPOT_TOOLS_UPDATE": "0", "GCLIENT_SUPPRESS_GIT_VERSION_WARNING": "1", "PYTHONUTF8": "1", "vs2022_install": r"C:\Program Files\Microsoft Visual Studio\2022\Enterprise"}

# no debug names, no slow whole-program linking: this is the first build, it has to run, not to win a race
ARGS = """is_debug=false is_component_build=false is_official_build=false dcheck_always_on=false symbol_level=0 blink_symbol_level=0 v8_symbol_level=0
target_cpu="x64" proprietary_codecs=true ffmpeg_branding="Chrome" treat_warnings_as_errors=false use_remoteexec=false enable_iterator_debugging=false"""

ICON = "chrome/app/theme/chromium/win/chromium.ico"
# file, what stands there, what shall stand there. Each must be there exactly as often as said, or the build stops here and not after thirty hours
CHANGES = [
    ("chrome/common/chrome_features.cc", "BASE_FEATURE(kWebium, base::FEATURE_DISABLED_BY_DEFAULT);", "BASE_FEATURE(kWebium, base::FEATURE_ENABLED_BY_DEFAULT);", 1),
    ("chrome/browser/ui/webui_browser/webui_browser_window.cc", "#if BUILDFLAG(IS_CHROMEOS)\n  params.remove_standard_frame = true;", "#if BUILDFLAG(IS_CHROMEOS) || BUILDFLAG(IS_WIN)  // one title bar, ours\n  params.remove_standard_frame = true;", 1),
    ("chrome/app/theme/chromium/BRANDING", "PRODUCT_FULLNAME=Chromium", "PRODUCT_FULLNAME=Kladds Browser", 1),
    ("chrome/app/theme/chromium/BRANDING", "PRODUCT_SHORTNAME=Chromium", "PRODUCT_SHORTNAME=Kladds Browser", 1),
    ("chrome/install_static/chromium_install_modes.h", 'kProductPathName[] = L"Chromium"', 'kProductPathName[] = L"Kladds Browser"', 1),
    ("chrome/install_static/chromium_install_modes.h", '.base_app_name = L"Chromium"', '.base_app_name = L"Kladds Browser"', 1),
    ("chrome/install_static/chromium_install_modes.h", '.base_app_id = L"Chromium"', '.base_app_id = L"KladdsBrowser"', 1),
]


def say(*a): print(f"[{(time.time() - T0) / 60:5.0f} min]", *a, flush=True)
def left(): return MINUTES * 60 - (time.time() - T0)
def disk(): say("free:", ", ".join(f"{d} {shutil.disk_usage(d).free / 1e9:.0f} GB" for d in ("C:/", "D:/") if os.path.exists(d)))


def run(*cmd, cwd=None, tries=1, fine=(0,)):
    cmd = [str(c) for c in cmd]
    for n in range(tries):
        say(">", " ".join(cmd)[:200])
        if subprocess.run(cmd, cwd=cwd, env=ENV).returncode in fine: return
        time.sleep(20 * (n + 1))
    raise SystemExit(f"failed: {' '.join(cmd)[:200]}")


def fetch():
    ROOT.mkdir(parents=True, exist_ok=True)
    if not TOOLS.exists(): run("git", "clone", "--depth", 1, "https://chromium.googlesource.com/chromium/tools/depot_tools.git", TOOLS, tries=3); run("cmd", "/c", TOOLS / "bootstrap/win_tools.bat", cwd=TOOLS, tries=2)
    if not (SRC / "DEPS").exists(): run("git", "-c", "core.longpaths=true", "clone", "--depth", 1, "--branch", VERSION, "https://chromium.googlesource.com/chromium/src.git", SRC, tries=3)
    (ROOT / ".gclient").write_text('solutions=[{"name":"src","url":"https://chromium.googlesource.com/chromium/src.git","managed":False,"custom_deps":{},"custom_vars":{"checkout_configuration":"small","checkout_pgo_profiles":False}}]\ntarget_os=["win"]\n')
    run("cmd", "/c", "gclient", "sync", "--no-history", "--nohooks", "--shallow", "-j", 8, cwd=ROOT, tries=3); disk()
    run("cmd", "/c", "gclient", "runhooks", cwd=ROOT, tries=2); disk()


def change():
    for name, old, new, times in CHANGES:
        p = SRC / name; s = p.read_bytes().decode("utf-8")
        if s.count(new) == times and s.count(old) != times: continue
        if s.count(old) != times: raise SystemExit(f"{name}: '{old}' is there {s.count(old)} times, not {times}")
        p.write_bytes(s.replace(old, new).encode("utf-8"))
    shutil.copyfile(HERE.parent / "brand/browser.ico", SRC / ICON); say("our name, sign and window are in")


def same_date():
    """a file fetched again is a new file to the build unless its date says otherwise"""
    day = 1767225600
    def one(d):
        n = 0
        for f in os.scandir(d):
            if f.is_file(follow_symlinks=False):
                try: os.utime(f.path, (day, day)); n += 1
                except OSError: pass
        return n
    dirs = []
    for d, subs, _ in os.walk(SRC): subs[:] = [x for x in subs if x != ".git" and not (d == str(SRC) and x == "out")]; dirs.append(d)
    with concurrent.futures.ThreadPoolExecutor(16) as ex: say("same date on", sum(ex.map(one, dirs)), "files")
    # the files we changed: the date is the moment their text last changed, so a later stage leaves them alone and a new change is built
    book = OUT / "kb_changes.json"; old = json.loads(book.read_text()) if book.exists() else {}; new = {}
    for name in sorted({c[0] for c in CHANGES} | {ICON} | set(old)):
        if not (SRC / name).exists(): continue
        h = hashlib.sha256((SRC / name).read_bytes()).hexdigest(); was = old.get(name); new[name] = was if was and was[0] == h else [h, int(time.time())]; os.utime(SRC / name, (new[name][1],) * 2)
    OUT.mkdir(parents=True, exist_ok=True); book.write_text(json.dumps(new)); say("changed since the last stage:", sum(new[n] != old.get(n) for n in new), "of", len(new))


def compile_():
    OUT.mkdir(parents=True, exist_ok=True); args = "\n".join(ARGS.replace("\n", " ").split()) + "\n"; f = OUT / "args.gn"
    if not f.exists() or f.read_text() != args: f.write_text(args)
    run("cmd", "/c", "gn", "gen", OUT, cwd=SRC)
    say("building for", round(left() / 60), "minutes"); p = subprocess.Popen(["cmd", "/c", "autoninja", "-C", str(OUT), "chrome"], cwd=SRC, env=ENV, creationflags=subprocess.CREATE_NEW_PROCESS_GROUP)
    while p.poll() is None and left() > 0: time.sleep(5)
    if p.poll() is not None:
        settle()
        if p.returncode: say(f"the build failed with {p.returncode}")
        return not p.returncode or None
    say("time is up, stopping in good order"); p.send_signal(signal.CTRL_BREAK_EVENT)
    settle(); subprocess.run(["taskkill", "/PID", str(p.pid), "/T", "/F"], capture_output=True); return False


def settle():
    """the compiler outlives the command that started it, and writes down what is finished as the last thing it does"""
    t = time.time()
    while b"siso.exe" in subprocess.run(["tasklist", "/FI", "IMAGENAME eq siso.exe", "/NH"], capture_output=True).stdout.lower():
        if time.time() - t > 600: raise SystemExit("the compiler does not stop")
        time.sleep(2)
    say("the compiler is gone after", round(time.time() - t), "seconds; its notes:", {x.name: x.stat().st_size for x in OUT.glob(".siso*")})


def pack(done):
    WORK.mkdir(parents=True, exist_ok=True)
    if done:
        run("cmd", "/c", "gn", "desc", OUT, "//chrome:chrome", "runtime_deps", cwd=SRC); names = subprocess.run(["cmd", "/c", "gn", "desc", str(OUT), "//chrome:chrome", "runtime_deps"], cwd=SRC, env=ENV, capture_output=True, text=True).stdout.split("\n")
        to = ROOT / "Kladds Browser"; shutil.rmtree(to, ignore_errors=True)
        for n in {x.strip() for x in names if x.strip().startswith("./")}:
            a = OUT / n
            if a.is_dir(): shutil.copytree(a, to / n, dirs_exist_ok=True)
            elif a.exists() and a.suffix != ".pdb": (to / n).parent.mkdir(parents=True, exist_ok=True); shutil.copy2(a, to / n)
        for x in ("LICENSE",): shutil.copy2(SRC / x, to / "LICENSE.chromium")
        run(ZIP, "a", "-tzip", "-mx=7", WORK / "kladds-browser.zip", to)
    else: run(ZIP, "a", "-t7z", "-mx=1", "-mtm=on", "-mmt=on", WORK / "out.7z", OUT, fine=(0, 1)); run(ZIP, "t", WORK / "out.7z"); say("handed on:", round((WORK / "out.7z").stat().st_size / 1e9, 1), "GB")


if __name__ == "__main__":
    say("Chromium", VERSION, "in", ROOT, "with", os.cpu_count(), "processors"); disk(); fetch(); old = WORK / "out.7z"
    if old.exists(): run(ZIP, "x", "-y", "-bso0", f"-o{OUT.parent}", old); old.unlink(); disk()
    change(); same_date(); done = compile_(); disk(); pack(done); say("done" if done else "stopped by a mistake in the code, the work so far is kept" if done is None else "to be continued")
    if os.environ.get("GITHUB_OUTPUT"):
        with open(os.environ["GITHUB_OUTPUT"], "a") as f: f.write(f"done={'true' if done else 'false'}\n")
    sys.exit(done is None)
