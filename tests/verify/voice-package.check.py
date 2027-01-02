"""REQ-NFR-039: the tool that puts the private voice component together and checks it, on tiny made-up files. No download, no real runtime, no
model, no signing identity (only the unnamed one, on a copy of /bin/echo). Run: python3 tests/verify/voice-package.check.py"""
import importlib.util, json, os, re, shutil, subprocess, sys, tempfile, types, unittest
from unittest import mock

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
TOOL = os.path.join(ROOT, "tools", "local-voice", "package", "voice_package.py")
sys.dont_write_bytecode = True
spec = importlib.util.spec_from_file_location("voice_package", TOOL)
tool = importlib.util.module_from_spec(spec); spec.loader.exec_module(tool)

PYTHON = """#!/bin/sh
here="$(cd "$(dirname "$0")/.." && pwd)"
if [ "$3" = "-c" ]; then echo "[\\"$here\\",[3,12],[\\"$here/lib\\"]]"; exit 0; fi
exec /usr/bin/python3 "$@"
"""
FFMPEG = "#!/bin/sh\nexec /usr/bin/head -c 8000 /dev/zero\n"
FFPROBE = "#!/bin/sh\necho 0.500000\n"
MINI = "--this-mac-homebrew-ffmpeg"
THIS_MAC = {"ffmpeg": "/opt/homebrew/bin/ffmpeg", "ffprobe": "/opt/homebrew/bin/ffprobe"}


def engines():
    spec = importlib.util.spec_from_file_location("engines", os.path.join(ROOT, "tools", "local-voice", "component", "engines.py"))
    module = importlib.util.module_from_spec(spec); spec.loader.exec_module(module)
    return module


class VoicePackage(unittest.TestCase):
    def setUp(self):
        base = os.path.join(ROOT, "tests", ".artifacts", "tmp")
        os.makedirs(base, exist_ok=True)
        self.work = tempfile.mkdtemp(prefix="voice-package-", dir=base)
        self.addCleanup(shutil.rmtree, self.work)
        self.write("runtime/bin/python3.12", PYTHON, True)
        self.write("runtime/lib/thing.py", "x = 1\n")
        self.write("runtime/lib/pip/run.py", "x = 1\n")
        for role in tool.ROLES:
            self.write(f"{role}/made_up/__init__.py", "")
            self.write(f"{role}/made_up/__pycache__/a.pyc", "")
        shutil.copyfile("/bin/echo", os.path.join(self.work, "speak", "made_up", "part.so"))
        self.write("ffmpeg", FFMPEG, True)
        self.write("ffprobe", FFPROBE, True)
        self.out = os.path.join(self.work, "out")

    def write(self, name, text, program=False):
        path = os.path.join(self.work, name)
        os.makedirs(os.path.dirname(path), exist_ok=True)
        with open(path, "w") as f:
            f.write(text)
        if program:
            os.chmod(path, 0o755)
        return path

    def run_tool(self, *arguments):
        done = subprocess.run([sys.executable, "-B", TOOL, *arguments], capture_output=True, text=True, timeout=60)
        return done.returncode, done.stdout + done.stderr

    def parts(self):
        return ["stage", "--runtime", f"{self.work}/runtime", *[x for role in tool.ROLES for x in (f"--{role}", f"{self.work}/{role}")], "--version", "1.0", "--out", self.out]

    def stage(self):
        return self.run_tool(*self.parts(), "--ffmpeg", f"{self.work}/ffmpeg", "--ffprobe", f"{self.work}/ffprobe")

    def in_process(self, *arguments):
        """The tool in this process, so a test can put made-up programs in the place of the two of Homebrew."""
        said = []
        with mock.patch.object(sys, "argv", [TOOL, *arguments]), mock.patch("builtins.print", lambda *words, **_: said.append(" ".join(map(str, words)))):
            try:
                tool.main()
                code = 0
            except SystemExit as e:
                code = e.code
        return (code, "\n".join(said)) if isinstance(code, int) else (1, "\n".join([*said, str(code)]))

    def made_up_homebrew(self):
        """A made-up Mac where Homebrew's two programs are stand-ins, so these cases say the same on a Mac without Homebrew. The real names have cases of their own."""
        places = {name: os.path.join(self.work, name) for name in THIS_MAC}
        for name in ("worker.py", "engines.py"):
            with open(os.path.join(ROOT, "tools", "local-voice", "component", name), encoding="utf-8") as f:
                text = f.read()
            for program, place in places.items():
                text = text.replace(THIS_MAC[program], place)
            self.write("component/" + name, text)
        for patch in (mock.patch.dict(tool.THIS_MAC, places), mock.patch.object(tool, "WORKER", os.path.join(self.work, "component"))):
            patch.start()
            self.addCleanup(patch.stop)
        code, said = self.in_process(*self.parts(), MINI)
        self.assertEqual(code, 0, said)

    def manifest(self, **changes):
        path = os.path.join(self.out, "voice-component.json")
        with open(path) as f:
            manifest = json.load(f)
        if changes:
            manifest.update(changes)
            with open(path, "w") as f:
                json.dump(manifest, f)
        return manifest

    def wrong(self, *more):
        code, said = self.run_tool("check", self.out, *more)
        self.assertEqual(code, 1, said)
        return said

    def test_a_staged_component_starts_and_passes(self):
        self.assertEqual(self.stage()[0], 0)
        code, said = self.run_tool("check", self.out)
        self.assertEqual((code, "PASS" in said), (0, True), said)
        names = [os.path.relpath(p, self.out) for p in tool.files_of(self.out)]
        self.assertFalse([n for n in names if "pip" in n or n.endswith(".pyc")], names)
        with open(os.path.join(self.out, "voice-component.json")) as f:
            manifest = json.load(f)
        self.assertEqual(manifest["program"], "python/bin/python3.12")
        self.assertIn("worker/engines.py", [one["path"] for one in manifest["startFiles"]])

    def test_nothing_is_written_over(self):
        self.write("out/mine.txt", "keep me")
        code, said = self.stage()
        self.assertNotEqual(code, 0)
        self.assertIn("nothing is written over", said)
        self.assertEqual(os.listdir(self.out), ["mine.txt"])

    def test_changed_foreign_and_launcher_files_are_named(self):
        self.stage()
        with open(os.path.join(self.out, "worker", "worker.py"), "a") as f:
            f.write("# another worker\n")
        os.symlink("/usr/bin/true", os.path.join(self.out, "worker", "lib", "listen", "away"))
        self.write("out/Start Local voice.command", "echo")
        self.write("out/python/pyvenv.cfg", "home = /Users/somebody/python/bin\n")
        self.write("out/worker/lib/copy/made_up/__pycache__/a.py312.nbi", "code numba made")
        said = self.wrong()
        for part in ("worker/worker.py is missing or is not the file", "is a link to outside", "Start Local voice.command does not belong", "names /Users/", "a.py312.nbi does not belong"):
            self.assertIn(part, said)

    def test_a_program_that_does_not_work_is_named(self):
        self.write("ffmpeg", "#!/bin/sh\nexit 1\n", True)
        self.write("ffprobe", "#!/bin/sh\necho 9\n", True)
        self.write("runtime/bin/python3.12", "#!/bin/sh\nexit 1\n", True)
        self.stage()
        said = self.wrong()
        for part in ("The runtime does not start", "FFmpeg did not", "FFprobe did not", "The helper to speak", "The helper to copy", "The helper to listen"):
            self.assertIn(part, said)

    def test_a_program_linked_to_homebrew_is_told(self):
        listing = "/x/ffmpeg:\n\t/opt/homebrew/lib/libavcodec.dylib (compatibility version 63.0.0)\n\t@rpath/libx.dylib (compat)\n\t/usr/lib/libSystem.B.dylib (compat)\n\t/usr/local/lib/libz.dylib (compat)\n"
        self.assertEqual(tool.linked_outside(listing), ["/opt/homebrew/lib/libavcodec.dylib", "/usr/local/lib/libz.dylib"])

    def test_unsigned_files_are_told_and_signed_ones_pass(self):
        self.stage()
        part = os.path.join(self.out, "worker", "lib", "speak", "made_up", "part.so")
        program = os.path.join(self.out, "bin", "echo")
        shutil.copyfile("/bin/echo", program); os.chmod(program, 0o755)
        for path in (part, program):
            subprocess.run(["/usr/bin/codesign", "--remove-signature", path], capture_output=True)
        self.assertIn("is not signed", self.wrong("--signed"))
        code, said = self.run_tool("sign", self.out, "--identity", "-")
        self.assertEqual(code, 0, said)
        code, said = self.run_tool("check", self.out, "--signed")
        self.assertEqual((code, "the programs were not started" in said), (0, True), said)
        given = subprocess.run(["/usr/bin/codesign", "-d", "--entitlements", "-", "--xml", program], capture_output=True).stdout
        self.assertIn(b"com.apple.security.inherit", given)
        with open(program, "ab") as f:
            f.write(b"x")
        self.assertIn("was changed afterwards", self.wrong("--signed"))

    def test_every_ready_made_voice_has_its_own_speaker(self):
        voices = engines()
        with open(os.path.join(ROOT, "src", "TrStudio.Engine", "Domain", "Voice", "PresetVoiceCatalog.cs"), encoding="utf-8") as f:
            ids = re.findall(r'VoiceId = "([^"]+)"', f.read())
        said = {one: voices.voice_of(one)[0].split("'")[0] for one in ids}
        self.assertEqual((len(ids), len(set(said.values()))), (5, 5), said)
        self.assertEqual(voices.voice_of("hi-meera"), voices.voice_of("hi-meera"))
        self.assertIn("Rohit", voices.voice_of("ravi")[0])

    @unittest.skipUnless(importlib.util.find_spec("numpy"), "needs numpy: run it with a Python that has the voice libraries")
    def test_every_line_is_kept_equally_loud(self):
        import numpy as np
        voices, t = engines(), np.arange(24000, dtype=np.float32) / 24000
        pause = np.zeros(24000, dtype=np.float32)
        def heard(a):
            out = np.frombuffer(voices.to_pcm(a), dtype="<i2").astype(np.float32) / 32767
            spoken = out[:24000]
            return round(float(20 * np.log10(np.sqrt(np.mean(spoken * spoken)))), 1), float(np.abs(out).max())
        tone = np.sin(2 * np.pi * 220 * t).astype(np.float32)
        said = [heard(np.concatenate([loud * tone, pause])) for loud in (0.02, 0.2, 1.6)]
        self.assertEqual([one[0] for one in said], [-20.0, -20.0, -20.0])
        peaks = heard(np.where(np.arange(24000) % 2400 < 4, 1.5, 0.01 * tone).astype(np.float32))[1]
        self.assertLessEqual(max([peaks, *(one[1] for one in said)]), 0.892)
        self.assertLess(heard(0.002 * tone)[1], 0.003)  # near-silence is not made loud
        self.assertEqual(voices.to_pcm(np.zeros(0, dtype=np.float32)), b"")

    # The package for one Mac: FFmpeg and FFprobe stay where Homebrew put them, and only when that was asked for in so many words.

    def test_only_the_two_exact_paths_of_homebrew_are_known(self):
        self.assertEqual((tool.THIS_MAC, engines().THIS_MAC), (THIS_MAC, THIS_MAC))

    def test_the_setting_is_never_there_by_accident(self):
        code, said = self.run_tool(*self.parts())
        self.assertNotEqual(code, 0)
        self.assertIn("--ffmpeg", said)
        self.assertFalse(os.path.exists(self.out))
        code, said = self.run_tool(*self.parts(), "--ffmpeg", f"{self.work}/ffmpeg")
        self.assertNotEqual(code, 0)
        code, said = self.run_tool(*self.parts(), MINI, "--ffmpeg", "/usr/local/bin/ffmpeg", "--ffprobe", "/usr/local/bin/ffprobe")
        self.assertNotEqual(code, 0)
        self.assertIn("instead of", said)
        for short in ("--this-mac", "--this"):
            self.assertNotEqual(self.run_tool(*self.parts(), short)[0], 0)
        self.assertFalse(os.path.exists(self.out))
        self.assertEqual(self.stage()[0], 0)
        self.assertFalse({"programs", "onlyForThisMac"} & set(self.manifest()))

    @unittest.skipUnless(all(os.path.exists(path) for path in THIS_MAC.values()), "Homebrew's FFmpeg is not on this Mac")
    def test_the_real_homebrew_programs_are_used_where_they_are(self):
        code, said = self.run_tool(*self.parts(), MINI)
        self.assertEqual(code, 0, said)
        manifest = self.manifest()
        self.assertEqual((manifest["programs"], manifest["onlyForThisMac"]), (THIS_MAC, True))
        self.assertEqual([one["path"] for one in manifest["startFiles"]], ["python/bin/python3.12", "worker/worker.py", "worker/engines.py"])
        self.assertFalse(os.path.exists(os.path.join(self.out, "bin")))
        code, said = self.run_tool("check", self.out, MINI)
        self.assertEqual((code, "PASS" in said), (0, True), said)

    def test_the_setting_needs_the_flag_and_the_flag_the_setting(self):
        self.made_up_homebrew()
        code, said = self.in_process("check", self.out, MINI)
        self.assertEqual((code, "PASS" in said), (0, True), said)
        for more in ([], ["--signed"]):
            code, said = self.in_process("check", self.out, *more)
            self.assertEqual((code, "made for one Mac" in said), (1, True), said)
        shutil.rmtree(self.out)
        self.assertEqual(self.stage()[0], 0)
        for more in ([], ["--signed"]):
            said = self.wrong(MINI, *more)
            self.assertIn("carries its own FFmpeg", said)

    def test_any_other_path_is_refused(self):
        self.made_up_homebrew()
        right = self.manifest()["programs"]
        for programs, only in (({**right, "ffmpeg": "/usr/local/bin/ffmpeg"}, True), ({"ffmpeg": right["ffmpeg"]}, True), ({**right, "sox": "/usr/bin/true"}, True), (right, False), (right, None), ("ffmpeg", True), (None, True)):
            self.manifest(programs=programs, onlyForThisMac=only)
            for more in ([], [MINI], [MINI, "--signed"]):
                code, said = self.in_process("check", self.out, *more)
                self.assertEqual((code, "other programs than the two" in said), (1, True), (programs, only, more, said))

    def test_a_missing_program_of_homebrew_is_named(self):
        self.made_up_homebrew()
        os.chmod(os.path.join(self.work, "ffprobe"), 0o644)
        os.remove(os.path.join(self.work, "ffmpeg"))
        for more in ([], ["--signed"]):
            code, said = self.in_process("check", self.out, MINI, *more)
            self.assertEqual(code, 1, said)
            for name in THIS_MAC:
                self.assertIn(os.path.join(self.work, name) + " is not there or cannot be started", said)
        shutil.rmtree(self.out)
        code, said = self.in_process(*self.parts(), MINI)
        self.assertEqual(code, 1, said)
        self.assertFalse(os.path.exists(self.out))

    def test_a_homebrew_program_that_does_not_work_is_named(self):
        self.write("ffmpeg", "#!/bin/sh\nexit 1\n", True)
        self.write("ffprobe", "#!/bin/sh\necho 9\n", True)
        self.made_up_homebrew()
        code, said = self.in_process("check", self.out, MINI)
        self.assertEqual((code, "FFmpeg did not" in said, "FFprobe did not" in said), (1, True, True), said)

    def homebrew_linked(self, name):
        """A real program that wants a library of Homebrew and looks for more there, as Homebrew's own FFmpeg does."""
        path = os.path.join(self.work, name)
        subprocess.run(["/usr/bin/clang", "-x", "c", "-", "-Wl,-headerpad_max_install_names", "-o", path], input=b"int main(void) { return 0; }", capture_output=True, check=True)
        subprocess.run(["/usr/bin/install_name_tool", "-change", "/usr/lib/libSystem.B.dylib", "/opt/homebrew/lib/libx.dylib", "-add_rpath", "/opt/homebrew/lib", path], capture_output=True, check=True)
        return path

    def test_the_default_still_refuses_programs_linked_to_homebrew(self):
        self.homebrew_linked("ffmpeg")
        self.assertEqual(self.stage()[0], 0)
        said = self.wrong()
        self.assertIn("bin/ffmpeg needs /opt/homebrew/lib/libx.dylib", said)
        self.assertIn("bin/ffmpeg looks for libraries in /opt/homebrew/lib", said)

    def test_with_the_setting_every_other_check_is_as_strict(self):
        self.made_up_homebrew()
        shutil.copyfile(self.homebrew_linked("linked.so"), os.path.join(self.out, "worker", "lib", "speak", "made_up", "linked.so"))
        os.symlink("/usr/bin/true", os.path.join(self.out, "worker", "lib", "listen", "away"))
        self.write("out/Start Local voice.command", "echo")
        self.write("out/worker/lib/copy/a.pth", "import os\n")
        self.write("out/python/setup.cfg", "prefix = /opt/homebrew/bin/ffmpeg\n")
        self.write("out/bin/ffmpeg", FFMPEG, True)
        with open(os.path.join(self.out, "worker", "engines.py"), "a") as f:
            f.write("# /opt/homebrew/bin/python3\n")
        self.manifest(version="1.0 of /Users/somebody")
        code, said = self.in_process("check", self.out, MINI)
        self.assertEqual(code, 1, said)
        for part in ("linked.so needs /opt/homebrew/lib/libx.dylib", "linked.so looks for libraries in /opt/homebrew/lib", "is a link to outside", "Start Local voice.command does not belong", "a.pth does not belong",
                     "python/setup.cfg names /opt/homebrew", "worker/engines.py names /opt/homebrew", "worker/engines.py is missing or is not the file", "voice-component.json names /Users/", "bin/ffmpeg is there as well"):
            self.assertIn(part, said)

    def test_the_manifest_must_name_every_file_that_starts(self):
        self.assertEqual(self.stage()[0], 0)
        self.manifest(startFiles=[one for one in self.manifest()["startFiles"] if one["path"] != "bin/ffprobe"])
        self.assertIn("does not name every file that starts", self.wrong())

    def test_the_worker_takes_the_ffmpeg_the_manifest_says(self):
        voice, ran = engines(), []
        os.makedirs(self.out)
        manifest = os.path.join(self.out, "voice-component.json")
        self.write("elsewhere/ffmpeg", FFMPEG, True)
        done = types.SimpleNamespace(returncode=0, stdout=b"sound", stderr=b"")

        def ask(head):
            with open(manifest, "w") as f:
                f.write(head if isinstance(head, str) else json.dumps(head))
            return voice.ffmpeg(self.out, ["-i", "x"], b"")

        self.write("out/bin/ffmpeg", FFMPEG, True)
        mini = {"programs": THIS_MAC, "onlyForThisMac": True}
        with mock.patch.dict(os.environ, {"PATH": os.path.join(self.work, "elsewhere"), "FFMPEG": "/usr/bin/true", "IMAGEIO_FFMPEG_EXE": "/usr/bin/true"}), \
                mock.patch.object(voice.subprocess, "run", lambda command, **_: ran.append(command[0]) or done), mock.patch.object(voice.os, "access", lambda *_: True):
            self.assertEqual(ask({"name": "trstudio-voice"}), b"sound")
            self.assertEqual(ask(mini), b"sound")
            self.assertEqual(ran, [os.path.join(self.out, "bin", "ffmpeg"), "/opt/homebrew/bin/ffmpeg"])
            for wrong in ({**mini, "programs": {**THIS_MAC, "ffmpeg": "/usr/local/bin/ffmpeg"}}, {**mini, "programs": {**THIS_MAC, "ffmpeg": "ffmpeg"}}, {"programs": THIS_MAC}, {"onlyForThisMac": True}, {**mini, "onlyForThisMac": "yes"}, {**mini, "programs": None}, [], "not json"):
                with self.assertRaisesRegex(ValueError, "manifest"):
                    ask(wrong)
            os.remove(manifest)
            with self.assertRaisesRegex(ValueError, "manifest"):
                voice.ffmpeg(self.out, [], b"")
        self.assertEqual(len(ran), 2)
        with mock.patch.object(voice.os, "access", lambda *_: False), self.assertRaisesRegex(FileNotFoundError, "/opt/homebrew/bin/ffmpeg"):
            ask(mini)

    # Signing.

    def signed_with(self, *arguments):
        """The codesign commands of a signing, without an identity: nothing is really signed."""
        ran = []
        with mock.patch.object(tool, "run", lambda command, **_: ran.append(command) or types.SimpleNamespace(returncode=0, stdout=b"", stderr=b"")):
            code, said = self.in_process("sign", self.out, *arguments)
        return code, said, ran

    def test_signing_asks_the_time_server_unless_it_is_told_not_to(self):
        self.assertEqual(self.stage()[0], 0)
        code, said, ran = self.signed_with("--identity", "Apple Development: Somebody (ABCDE12345)")
        self.assertEqual((code, len(ran)), (0, 1), said)
        self.assertIn("--timestamp", ran[0])
        code, said, ran = self.signed_with("--identity", "Apple Development: Somebody (ABCDE12345)", "--no-timestamp")
        self.assertEqual((code, len(ran)), (0, 1), said)
        self.assertIn("--timestamp=none", ran[0])
        self.assertNotIn("--timestamp", ran[0])
        code, said, ran = self.signed_with("--identity", "Developer ID Application: Somebody (ABCDE12345)", "--no-timestamp")
        self.assertEqual((code, ran, "only for a development identity" in said), (1, [], True), said)

    def test_only_the_runtime_may_run_code_it_made_itself(self):
        """Numba needs it, so the runtime gets it; FFmpeg and torch's own program do not, and a signature with more or less than that is refused."""
        self.assertEqual(self.stage()[0], 0)
        runtime, other = os.path.join(self.out, "python", "bin", "python3.12"), os.path.join(self.out, "bin", "echo")
        for path in (runtime, other):
            shutil.copyfile("/bin/echo", path); os.chmod(path, 0o755)
        self.assertEqual(self.run_tool("sign", self.out, "--identity", "-")[0], 0)
        code, said = self.run_tool("check", self.out, "--signed")
        self.assertEqual(code, 0, said)
        given = [subprocess.run(["/usr/bin/codesign", "-d", "--entitlements", "-", "--xml", path], capture_output=True).stdout for path in (runtime, other)]
        self.assertEqual([b"allow-unsigned-executable-memory" in one for one in given], [True, False])
        self.assertFalse([one for one in given if b"allow-jit" in one or b"com.apple.security.inherit" not in one])
        right = self.write("right.plist", given[0].decode())
        subprocess.run(["/usr/bin/codesign", "--force", "--sign", "-", "--options", "runtime", "--entitlements", right, other], capture_output=True, check=True)
        self.assertIn("bin/echo has the wrong permissions", self.wrong("--signed"))

    def test_signing_keeps_the_setting_and_refuses_another_one(self):
        self.made_up_homebrew()
        before = self.manifest()
        self.assertEqual(self.in_process("sign", self.out, "--identity", "-", "--no-timestamp")[0], 0)
        self.assertEqual(self.manifest(), before)
        code, said = self.in_process("check", self.out, "--signed", MINI)
        self.assertEqual((code, "PASS" in said), (0, True), said)
        self.manifest(programs={**before["programs"], "ffmpeg": "/usr/local/bin/ffmpeg"})
        code, said, ran = self.signed_with("--identity", "-")
        self.assertEqual((code, ran), (1, []), said)

    # What goes in.

    def test_what_the_packaging_list_leaves_out_stays_out(self):
        for name in ("gradio/a.py", "gradio-6.8.0.dist-info/METADATA", "pre_commit/a.py", "cfgv.py", "cfgv-3.5.0.dist-info/METADATA", "gradients/a.py", "pip-26.3.dist-info/METADATA", "onnx/bin/checker.py", "made_up/gradio/a.py"):
            self.write("copy/" + name, "")
        for name in ("torch_shm_manager", "protoc", "protoc-3.13.0.0"):
            self.write("speak/torch/bin/" + name, "#!/bin/sh\n", True)
        self.write("speak/torch/include/a.h", "")
        self.write("speak/made_up-1.0.dist-info/direct_url.json", '{"url": "file:///Users/somebody/made_up"}')
        self.write("speak/made_up-1.0.dist-info/sboms/made_up.json", '{"built": "/Users/builder"}')
        self.write("speak/made_up-1.0.dist-info/LICENSE", "free")
        self.assertEqual(self.stage()[0], 0)
        inside = lambda *names: sorted(os.listdir(os.path.join(self.out, "worker", "lib", *names)))
        self.assertEqual((inside("copy"), inside("copy", "made_up"), inside("copy", "onnx")), (["gradients", "made_up", "onnx"], ["__init__.py", "gradio"], []))
        self.assertEqual((inside("speak", "torch"), inside("speak", "torch", "bin"), inside("speak", "made_up-1.0.dist-info")), (["bin"], ["torch_shm_manager"], ["LICENSE"]))
        code, said = self.run_tool("check", self.out)
        self.assertEqual(code, 0, said)

    def test_of_the_runtime_only_the_one_program_goes_in(self):
        for name in ("bin/pip3", "bin/pydoc3.12", "bin/python3.12-config", "include/python3.12/Python.h", "share/man/a.1", "lib/pkgconfig/a.pc", "lib/libtcl9.0.dylib", "lib/tk9.0/a.tcl", "lib/python3.12/lib-dynload/_tkinter.cpython-312-darwin.so",
                     "lib/python3.12/site-packages/pip-26.3.dist-info/METADATA", "lib/python3.12/tomllib/a.py", "lib/python3.12/threading.py"):
            self.write("runtime/" + name, "")
        os.symlink("python3.12", os.path.join(self.work, "runtime", "bin", "python3"))
        self.assertEqual(self.stage()[0], 0)
        top = os.path.join(self.out, "python")
        self.assertEqual([os.path.relpath(path, top) for path in tool.files_of(top)], ["bin/python3.12", "lib/thing.py", "lib/python3.12/threading.py", "lib/python3.12/tomllib/a.py"])

    def test_the_builders_folders_are_taken_out_of_the_copy_only(self):
        """A library that looks for others in a builder's folder, twice, and one that is called by the builder's file name."""
        for name, more in (("rpaths.so", ["-Wl,-rpath,/Users/builder/lib", "-Wl,-rpath,/opt/homebrew/lib", "-Wl,-rpath,@loader_path/lib"]), ("named.so", ["-Wl,-install_name,build-out/lib_named_binary.so"])):
            subprocess.run(["/usr/bin/clang", "-dynamiclib", "-x", "c", "-", "-Wl,-headerpad_max_install_names", *more, "-o", os.path.join(self.work, "speak", "made_up", name)], input=b"int one(void) { return 1; }", capture_output=True, check=True)
        before = {name: tool.sha(os.path.join(self.work, "speak", "made_up", name)) for name in ("rpaths.so", "named.so")}
        self.assertEqual(self.stage()[0], 0)
        code, said = self.run_tool("check", self.out)
        self.assertEqual(code, 0, said)
        self.assertEqual(before, {name: tool.sha(os.path.join(self.work, "speak", "made_up", name)) for name in before})
        copy = os.path.join(self.out, "worker", "lib", "speak", "made_up", "rpaths.so")
        self.assertIn("@loader_path/lib", subprocess.run(["/usr/bin/otool", "-l", copy], capture_output=True, text=True).stdout)
        self.assertEqual(subprocess.run(["/usr/bin/codesign", "--verify", "--strict", copy]).returncode, 0)


if __name__ == "__main__":
    unittest.main(verbosity=2)
