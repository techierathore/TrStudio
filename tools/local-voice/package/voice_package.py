"""Puts TrStudio's private voice component together, signs it and checks it (BRD-380). For the build of the app only; nobody who uses TrStudio
runs this. It fetches nothing, installs nothing, and writes only into the new folder it is given.

  stage   copies the runtime, the three library folders, FFmpeg and FFprobe into a new folder and writes voice-component.json
  sign    signs every library and program in it with the app's identity
  check   says everything that is wrong with it; --signed checks the signatures instead of starting the programs, because a program that is
          signed for the app's sandbox starts only from inside the app

A package carries its own FFmpeg and FFprobe and starts on any Mac. The one exception must be asked for by its whole name, both when the package
is staged and when it is checked: --this-mac-homebrew-ffmpeg makes a package for this Mac only, which uses the two programs of Homebrew where
they are. Its manifest says so, and no other place can be named.
"""
import argparse, ctypes, hashlib, json, os, plistlib, re, shutil, struct, subprocess, sys, tempfile, wave

HERE = os.path.dirname(os.path.abspath(__file__))
WORKER = os.path.join(os.path.dirname(HERE), "component")
MANIFEST, NAME, PROTOCOL = "voice-component.json", "trstudio-voice", 1
ROLES = ("speak", "copy", "listen")
PROGRAM = "python/bin/python3.12"
STARTED = [PROGRAM, "worker/worker.py", "worker/engines.py"]
OWN = {"ffmpeg": "bin/ffmpeg", "ffprobe": "bin/ffprobe"}
MINI, THIS_MAC = "--this-mac-homebrew-ffmpeg", {"ffmpeg": "/opt/homebrew/bin/ffmpeg", "ffprobe": "/opt/homebrew/bin/ffprobe"}
ARGUMENTS = ["-I", "-B", "-X", "utf8", "{root}/worker/worker.py"]
# Copying a voice needs numba, and numba asks for memory it may write and then run as soon as it is imported. Without this permission the hardened
# runtime ends the helper there (CODESIGNING, Invalid Page); allow-jit alone does not help (both tried on 1 January 2027). Only this program gets it.
CODE_MEMORY = {PROGRAM: ("com.apple.security.cs.allow-unsigned-executable-memory",)}
MACHO = {b"\xcf\xfa\xed\xfe", b"\xce\xfa\xed\xfe", b"\xca\xfe\xba\xbe", b"\xca\xfe\xba\xbf"}
FOREIGN = (b"/opt/homebrew", b"/usr/local/Cellar", b"/Users/")
DROP_FOLDERS = {"__pycache__", "pip", "tests", "test", "idlelib", "ensurepip", "turtledemo", "tkinter"}
QUIET = {"PATH": "/usr/bin:/bin", "LANG": "en_US.UTF-8"}


def files_of(root):
    for folder, names, files in os.walk(root):
        names.sort()
        for name in sorted(files):
            yield os.path.join(folder, name)
        for name in names:
            if os.path.islink(os.path.join(folder, name)):
                yield os.path.join(folder, name)


def is_macho(path):
    if os.path.islink(path) or not os.path.isfile(path):
        return False
    with open(path, "rb") as f:
        head = f.read(8)
    # A Java class file starts with the same four bytes as a fat file; its next number is far bigger.
    return head[:4] in MACHO and not (head[:4] == b"\xca\xfe\xba\xbe" and struct.unpack(">I", head[4:8])[0] > 20)


def is_program(path):
    with open(path, "rb") as f:
        head = f.read(16)
    if head[:4] in (b"\xca\xfe\xba\xbe", b"\xca\xfe\xba\xbf"):
        return os.access(path, os.X_OK) and not path.endswith((".dylib", ".so"))
    return struct.unpack("<I", head[12:16])[0] == 2


def sha(path):
    h = hashlib.sha256()
    with open(path, "rb") as f:
        for part in iter(lambda: f.read(1 << 20), b""):
            h.update(part)
    return h.hexdigest()


def linked_outside(listing):
    """The libraries of an `otool -L` listing that a finished Mac does not have by itself."""
    names = [line.strip().split(" (")[0] for line in listing.splitlines() if line.startswith("\t")]
    return [name for name in names if not name.startswith(("/usr/lib/", "/System/", "@rpath/", "@loader_path/", "@executable_path/"))]


def folders_outside(path):
    """The fixed folders in which a library or program looks for others (LC_RPATH), and that a finished Mac does not have."""
    commands = run(["/usr/bin/otool", "-l", path]).stdout.decode("utf-8", "replace")
    return [line.split()[1] for line in commands.splitlines() if line.strip().startswith("path /") and not line.split()[1].startswith(("/usr/lib", "/System"))]


def links_outside(root, path):
    return not os.path.realpath(path).startswith(os.path.realpath(root) + os.sep)


def run(command, **more):
    return subprocess.run(command, stdout=subprocess.PIPE, stderr=subprocess.PIPE, timeout=60, **more)


def clone(source, target, **_):
    """A copy that takes no space until one of the two changes (APFS). Where the disk cannot do that, an ordinary copy."""
    if ctypes.CDLL(None).clonefile(os.fsencode(source), os.fsencode(target), 1) != 0:  # 1: a link is not followed
        shutil.copy2(source, target, follow_symlinks=False)
    return target


def left_out(role):
    """The names in a library folder that packaging.json leaves out: the package itself, its single file and its papers."""
    with open(os.path.join(HERE, "packaging.json"), encoding="utf-8") as f:
        names = ["pip", *(name for reason in json.load(f)["libraries"][role].get("canBeLeftOut", {}).values() for name in reason)]
    plain = lambda name: re.sub(r"[-_.]+", "_", name).lower()
    names = {plain(name) for name in names}
    return lambda entry: plain(re.sub(r"-[^-]*\.dist-info$|\.py$|\.cpython-[^.]*\.so$", "", entry)) in names


def mend(out):
    """Takes the folders of the machines that built the libraries out of the staged copies, and gives a library that is called by a builder's file
    name its own name. A changed file loses its signature, so it gets the unnamed one; the real one comes with sign."""
    for path in [path for path in files_of(out) if is_macho(path)]:
        changes = [x for folder in dict.fromkeys(folders_outside(path)) for x in ("-delete_rpath", folder)]
        names = run(["/usr/bin/otool", "-D", path]).stdout.decode("utf-8", "replace").splitlines()[1:]
        if any(os.path.basename(name) != os.path.basename(path) and not name.startswith("@") and not name.endswith(":") for name in names):
            changes += ["-id", "@rpath/" + os.path.basename(path)]
        # A folder that is written down twice takes two rounds.
        for _ in range(9):
            if not changes:
                break
            for command in (["/usr/bin/install_name_tool", *changes, path], ["/usr/bin/codesign", "--force", "--sign", "-", path]):
                done = run(command)
                if done.returncode != 0:
                    sys.exit(f"{os.path.relpath(path, out)} could not be mended: {done.stderr.decode('utf-8', 'replace').strip()}")
            changes = [x for folder in dict.fromkeys(folders_outside(path)) for x in ("-delete_rpath", folder)]


def missing_here():
    return [f"{path} is not there or cannot be started." for path in THIS_MAC.values() if not (os.path.isfile(path) and os.access(path, os.X_OK))]


def stage(a):
    out = os.path.abspath(a.out)
    own = [a.ffmpeg, a.ffprobe]
    if a.this_mac and any(own):
        sys.exit(f"{MINI} is used instead of --ffmpeg and --ffprobe: it takes Homebrew's two programs where they are and no others.")
    if not a.this_mac and not all(own):
        sys.exit("--ffmpeg and --ffprobe are needed: the package carries its own.")
    if a.this_mac and missing_here():
        sys.exit("\n".join(missing_here()))
    if os.path.lexists(out) and (not os.path.isdir(out) or os.listdir(out)):
        sys.exit(f"{out} is not empty. Give a new folder; nothing is written over.")
    for path in (a.runtime, a.speak, a.copy, a.listen, *([] if a.this_mac else own)):
        if not os.path.exists(path):
            sys.exit(f"{path} is not there.")

    def runtime(folder, names):
        """Of the runtime: the one program and its libraries. No other command, no headers, no Tcl/Tk (windows are the app's), no pip."""
        here = os.path.relpath(folder, a.runtime)
        if here == "bin":
            return [n for n in names if n != os.path.basename(PROGRAM)]
        return [n for n in names if n in DROP_FOLDERS and os.path.isdir(os.path.join(folder, n)) or n.endswith((".pyc", ".command", ".pth")) or re.match(r"pip-.*\.dist-info$|_tkinter\.", n)
                or here == "." and n in ("include", "share") or here == "lib" and re.match(r"pkgconfig$|(lib)?(tcl|tk|itcl|thread)\d", n)]

    # A library's own folder called "test" may be imported by it, so only caches, programs, headers, notes of the installation (they name the folders
    # it was made in) and what packaging.json names are left out. Torch looks for one program of its own when it is imported, and stops without it.
    def lean(top, unwanted):
        def ignore(folder, names):
            here = os.path.relpath(folder, top)
            if here == os.path.join("torch", "bin"):
                return [n for n in names if n != "torch_shm_manager"]
            return [n for n in names if n == "__pycache__" or n == "bin" and here != "torch" and os.path.isdir(os.path.join(folder, n)) or n.endswith((".pyc", ".command", ".pth"))
                    or here == "torch" and n == "include" or here.endswith(".dist-info") and n in ("sboms", "direct_url.json") or here == "." and unwanted(n)]
        return ignore

    shutil.copytree(a.runtime, os.path.join(out, "python"), symlinks=True, ignore=runtime, dirs_exist_ok=True, copy_function=clone)
    os.makedirs(os.path.join(out, "worker", "lib"))
    for name in ("worker.py", "engines.py"):
        shutil.copyfile(os.path.join(WORKER, name), os.path.join(out, "worker", name))
    for role in ROLES:
        shutil.copytree(getattr(a, role), os.path.join(out, "worker", "lib", role), symlinks=True, ignore=lean(getattr(a, role), left_out(role)), copy_function=clone)
    for name, path in ({} if a.this_mac else OWN).items():
        os.makedirs(os.path.join(out, "bin"), exist_ok=True)
        shutil.copyfile(getattr(a, name), os.path.join(out, path))
        os.chmod(os.path.join(out, path), 0o755)
    mend(os.path.join(out, "python"))
    mend(os.path.join(out, "worker"))
    write_manifest(out, a.version, a.this_mac)
    print(f"Staged {out}. Now: check, then sign." + (f" It works on this Mac only: it uses {' and '.join(THIS_MAC.values())}." if a.this_mac else ""))


def write_manifest(out, version, this_mac):
    start = STARTED + ([] if this_mac else list(OWN.values()))
    with open(os.path.join(out, MANIFEST), "w", encoding="utf-8") as f:
        json.dump({"name": NAME, "protocol": PROTOCOL, "version": version, **({"onlyForThisMac": True, "programs": THIS_MAC} if this_mac else {}), "program": PROGRAM, "arguments": ARGUMENTS,
                   "startFiles": [{"path": path, "sha256": sha(os.path.join(out, path))} for path in start]}, f, indent=2)
        f.write("\n")


def permissions(name):
    """What a program of the component may do: helper.entitlements for each, and for the runtime the one more that it needs."""
    with open(os.path.join(HERE, "helper.entitlements"), "rb") as f:
        return {**plistlib.load(f), **{key: True for key in CODE_MEMORY.get(name, ())}}


def for_one_mac(manifest):
    """Whether the package uses Homebrew's two programs. Half a setting, or one that names anything else, is an error."""
    if "programs" not in manifest and "onlyForThisMac" not in manifest:
        return False
    if manifest.get("programs") != THIS_MAC or manifest.get("onlyForThisMac") is not True:
        raise ValueError("The manifest names other programs than the two of Homebrew that a package for one Mac may use.")
    return True


def sign(a):
    """Libraries first, then programs. Signing changes a program's bytes, so the manifest is written again at the end."""
    root = os.path.abspath(a.folder)
    with open(os.path.join(root, MANIFEST), encoding="utf-8") as f:
        manifest = json.load(f)
    try:
        this_mac = for_one_mac(manifest)
    except ValueError as e:
        sys.exit(f"Nothing was signed. {e}")
    if a.no_timestamp and not (a.identity == "-" or a.identity.startswith("Apple Development: ")):
        sys.exit("Nothing was signed. --no-timestamp is only for a development identity; what is given to others needs Apple's time stamp.")
    found = [path for path in files_of(root) if is_macho(path)]
    options = ["--force", "--options", "runtime"] + (["--timestamp=none"] if a.no_timestamp else [] if a.identity == "-" else ["--timestamp"])
    with tempfile.TemporaryDirectory() as work:
        for path in sorted(found, key=is_program):
            name, more = os.path.relpath(path, root), []
            if is_program(path):
                more = ["--entitlements", os.path.join(work, "program.entitlements")]
                with open(more[1], "wb") as f:
                    plistlib.dump(permissions(name), f)
            done = run(["/usr/bin/codesign", "--sign", a.identity, *options, *more, path])
            if done.returncode != 0:
                sys.exit(f"{name} was not signed: {done.stderr.decode('utf-8', 'replace').strip()}")
    write_manifest(root, manifest["version"], this_mac)
    print(f"Signed {len(found)} files. Now copy the folder into the app and sign the app.")


def check_static(root, faults, this_mac):
    set_up = False
    try:
        with open(os.path.join(root, MANIFEST), encoding="utf-8") as f:
            manifest = json.load(f)
        if (manifest["name"], manifest["protocol"], manifest["program"], manifest["arguments"]) != (NAME, PROTOCOL, PROGRAM, ARGUMENTS):
            faults.append("The manifest names another program.")
        try:
            set_up = for_one_mac(manifest)
            if set_up and not this_mac:
                faults.append(f"This package is made for one Mac: it uses {' and '.join(THIS_MAC.values())} and works nowhere else. If that is meant, check it with {MINI}.")
            elif this_mac and not set_up:
                faults.append(f"The package carries its own FFmpeg and FFprobe, so {MINI} does not belong to it.")
        except ValueError as e:
            faults.append(str(e))
        if [one["path"] for one in manifest["startFiles"]] != STARTED + ([] if set_up else list(OWN.values())):
            faults.append("The manifest does not name every file that starts, or names others.")
        if set_up:
            faults += missing_here() + [f"{path} is there as well, although the package uses Homebrew's." for path in OWN.values() if os.path.lexists(os.path.join(root, path))]
        for one in manifest["startFiles"]:
            path = os.path.join(root, one["path"])
            if not os.path.isfile(path) or links_outside(root, path) or sha(path) != one["sha256"]:
                faults.append(f"{one['path']} is missing or is not the file of the manifest.")
    except (OSError, ValueError, KeyError, TypeError, AttributeError) as e:
        faults.append(f"There is no usable {MANIFEST}: {type(e).__name__}.")
    for role in ROLES:
        if not os.path.isdir(os.path.join(root, "worker", "lib", role)):
            faults.append(f"The libraries to {role} are missing.")
    for path in files_of(root):
        name = os.path.relpath(path, root)
        if os.path.islink(path):
            if links_outside(root, path):
                faults.append(f"{name} is a link to outside the component.")
            continue
        if name.endswith((".command", ".pth", ".pyc")) or "__pycache__" in name.split(os.sep) or os.path.basename(name) in ("start.sh", "setup.sh", "env.sh"):
            faults.append(f"{name} does not belong into the app.")
        if name.endswith((".safetensors", ".gguf", ".ckpt")) and os.path.getsize(path) > 50_000_000:
            faults.append(f"{name} looks like a model's weights; they stay in the library.")
        if is_macho(path):
            # Two facts decide it: what the file loads, and where it looks (LC_RPATH).
            for wrong in linked_outside(run(["/usr/bin/otool", "-L", path]).stdout.decode("utf-8", "replace")):
                if os.path.basename(wrong) != os.path.basename(path):
                    faults.append(f"{name} needs {wrong}, which only a developer's Mac has.")
            faults += [f"{name} looks for libraries in {folder}." for folder in folders_outside(path)]
        elif name.endswith((".sh", ".cfg", ".json")) or name.startswith(("bin/", "python/bin/")) or name in STARTED:
            with open(path, "rb") as f:
                text = f.read(1 << 20)
            # The two whole names, in quotes, may stand in two places: the worker, which refuses all others, and the manifest of a package for one Mac.
            for allowed in THIS_MAC.values() if name == "worker/engines.py" or name == MANIFEST and set_up and this_mac else ():
                text = text.replace(json.dumps(allowed).encode(), b"")
            faults += [f"{name} names {word.decode()}, a folder of a developer's Mac." for word in FOREIGN if word in text]


def check_start(root, faults, this_mac):
    """Starts each program once, with nothing of this Mac's own settings. A tiny made-up sound goes through FFmpeg and FFprobe."""
    with tempfile.TemporaryDirectory(dir=os.environ.get("TMPDIR")) as work:
        env = {**QUIET, "HOME": work, "TMPDIR": work}
        seen = run([os.path.join(root, PROGRAM), "-I", "-B", "-c", "import json,sys,ssl,sqlite3,ctypes;print(json.dumps([sys.prefix,sys.version_info[:2],[p for p in sys.path if p]]))"], env=env, cwd=work)
        try:
            prefix, version, paths = json.loads(seen.stdout)
            inside = [p for p in [prefix, *paths] if os.path.realpath(p).startswith(os.path.realpath(root) + os.sep)]
            if len(inside) != len(paths) + 1 or version != [3, 12]:
                faults.append(f"The runtime is {version} and looks outside the component: {[p for p in [prefix, *paths] if p not in inside]}.")
        except ValueError:
            faults.append(f"The runtime does not start: {seen.stderr.decode('utf-8', 'replace')[-300:]}")
        sound = os.path.join(work, "tone.wav")
        with wave.open(sound, "wb") as w:
            w.setnchannels(1); w.setsampwidth(2); w.setframerate(8000); w.writeframes(b"\x00\x10" * 4000)
        program = THIS_MAC if this_mac else {name: os.path.join(root, path) for name, path in OWN.items()}
        made = run([program["ffmpeg"], "-hide_banner", "-loglevel", "error", "-nostdin", "-i", sound, "-filter:a", "atempo=2", "-f", "s16le", "-ar", "16000", "-ac", "1", "pipe:1"], env=env, cwd=work)
        if made.returncode != 0 or not 7000 <= len(made.stdout) <= 9000:
            faults.append(f"FFmpeg did not turn half a second into a quarter: {len(made.stdout)} bytes. {made.stderr.decode('utf-8', 'replace')[-200:]}")
        told = run([program["ffprobe"], "-v", "error", "-show_entries", "format=duration", "-of", "csv=p=0", sound], env=env, cwd=work)
        if told.returncode != 0 or told.stdout.strip()[:3] != b"0.5":
            faults.append(f"FFprobe did not read the length: {told.stdout[:40]!r}. {told.stderr.decode('utf-8', 'replace')[-200:]}")
        for role in ROLES:
            faults += [f"The helper to {role} {wrong}" for wrong in greet(root, role, env, work)]


def greet(root, role, env, work):
    """The first words between the app and a helper, and its end when the app goes away. No model is loaded."""
    child = subprocess.Popen([os.path.join(root, PROGRAM), *[one.replace("{root}", root) for one in ARGUMENTS], "--role", role], stdin=subprocess.PIPE, stdout=subprocess.PIPE, stderr=subprocess.DEVNULL, env=env, cwd=work)
    try:
        child.stdin.write(json.dumps({"id": 1, "op": "hello", "protocol": PROTOCOL, "nonce": "check", "parent": os.getpid(), "bytes": 0}).encode() + b"\n")
        child.stdin.flush()
        said = json.loads(child.stdout.readline() or b"{}")
        if (said.get("name"), said.get("role"), said.get("nonce"), said.get("pid")) != (NAME, role, "check", child.pid):
            return [f"did not greet: {said}."]
        child.stdin.close()
        child.wait(5)
        return []
    except (OSError, ValueError, subprocess.TimeoutExpired) as e:
        return [f"did not end or answer: {type(e).__name__}."]
    finally:
        child.kill()
        child.wait()
        child.stdout.close()


def check_signed(root, app, faults):
    team = team_of(app) if app else None
    for path in files_of(root):
        if not is_macho(path):
            continue
        name = os.path.relpath(path, root)
        if run(["/usr/bin/codesign", "--verify", "--strict", path]).returncode != 0:
            faults.append(f"{name} is not signed, or was changed afterwards.")
            continue
        if app and team_of(path) != team:
            faults.append(f"{name} is signed by another team than the app.")
        given = run(["/usr/bin/codesign", "-d", "--entitlements", "-", "--xml", path]).stdout
        given = plistlib.loads(given) if given.strip() else {}
        if given != (permissions(name) if is_program(path) else {}):
            faults.append(f"{name} has the wrong permissions: {sorted(given)}.")
    if app:
        if run(["/usr/bin/codesign", "--verify", "--deep", "--strict", app]).returncode != 0:
            faults.append("The app's signature does not hold.")
        for folder in ("Library/LoginItems", "Library/LaunchAgents", "Library/LaunchDaemons"):
            if os.path.exists(os.path.join(app, "Contents", folder)):
                faults.append(f"The app carries {folder}; the voice needs none.")


def team_of(path):
    told = run(["/usr/bin/codesign", "-dv", path]).stderr.decode("utf-8", "replace")
    return next((line.split("=", 1)[1] for line in told.splitlines() if line.startswith("TeamIdentifier=")), None)


def check(a):
    root, faults = os.path.abspath(a.folder), []
    if not os.path.isdir(root):
        sys.exit(f"{root} is not there.")
    check_static(root, faults, a.this_mac)
    if a.signed:
        check_signed(root, os.path.abspath(a.app) if a.app else None, faults)
    elif not faults:
        check_start(root, faults, a.this_mac)
    for one in faults:
        print("WRONG  " + one)
    print(f"{'FAIL' if faults else 'PASS'}  {root}: {len(faults)} wrong. " + ("Signatures checked; the programs were not started." if a.signed else "Started once each, without a model." if not faults else "Not everything was tried."))
    sys.exit(1 if faults else 0)


def main():
    p = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    s = p.add_subparsers(required=True)
    # No shortened names: half of the word for the one-Mac package must not switch it on.
    one = s.add_parser("stage", allow_abbrev=False); one.set_defaults(do=stage)
    for name in ("runtime", *ROLES, "version", "out"):
        one.add_argument("--" + name, required=True)
    for name in OWN:
        one.add_argument("--" + name, help="a program that needs nothing outside macOS; it is copied in")
    one.add_argument(MINI, dest="this_mac", action="store_true", help="instead of the two: a package for this Mac only, with Homebrew's programs where they are")
    one = s.add_parser("sign", allow_abbrev=False); one.set_defaults(do=sign); one.add_argument("folder"); one.add_argument("--identity", required=True)
    one.add_argument("--no-timestamp", action="store_true", help="do not ask Apple's time server; only for a development identity")
    one = s.add_parser("check", allow_abbrev=False); one.set_defaults(do=check); one.add_argument("folder"); one.add_argument("--signed", action="store_true"); one.add_argument("--app")
    one.add_argument(MINI, dest="this_mac", action="store_true", help="the package is meant for this Mac only; without this word such a package fails")
    a = p.parse_args()
    a.do(a)


if __name__ == "__main__":
    main()
