"""REQ-NFR-030 / REQ-FN-166: the TrStudio helper (tools/trstudio-worker/worker.py), run for real on this machine.
Run: python3 -I tests/verify/test_trstudio_worker.py
The addresses below are this test's fixtures only; the helper reads them from the settings file it is given."""
import json, os, socket, subprocess, sys, tempfile, threading, time, unittest, urllib.error, urllib.request
from http.server import SimpleHTTPRequestHandler, ThreadingHTTPServer

HERE = os.path.dirname(os.path.abspath(__file__))
WORKER = os.path.join(HERE, "..", "..", "tools", "trstudio-worker", "worker.py")
LOOP = "127.0.0.1"  # fixture


def free_port():
    s = socket.socket(); s.bind((LOOP, 0)); p = s.getsockname()[1]; s.close(); return p


class Helper(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.tmp = tempfile.mkdtemp(prefix="worker-test-", dir=os.path.join(HERE, "..", ".artifacts", "tmp"))
        cls.models = os.path.join(cls.tmp, "models"); os.makedirs(os.path.join(cls.models, "checkpoints"))
        open(os.path.join(cls.models, "checkpoints", "a.safetensors"), "wb").write(b"x")
        # a file to download, served by a small local server
        cls.files = os.path.join(cls.tmp, "files"); os.makedirs(cls.files)
        cls.payload = os.urandom(3 * 1024 * 1024 + 17)
        open(os.path.join(cls.files, "tiny-upscaler.pth"), "wb").write(cls.payload)
        handler = lambda *a, **k: SimpleHTTPRequestHandler(*a, directory=cls.files, **k)
        SimpleHTTPRequestHandler.log_message = lambda *a: None
        cls.fileport = free_port()
        cls.fileserver = ThreadingHTTPServer((LOOP, cls.fileport), handler)
        threading.Thread(target=cls.fileserver.serve_forever, daemon=True).start()
        cls.port = free_port()
        cls.key = "k" * 40
        cls.settings = os.path.join(cls.tmp, "settings.json")
        json.dump({"listen": [LOOP], "port": cls.port, "allow": [LOOP + "/32"], "key": cls.key, "comfyModels": cls.models,
                   "voice": "", "speechCheck": ""}, open(cls.settings, "w"))
        cls.proc = subprocess.Popen([sys.executable, "-I", WORKER, "--settings", cls.settings], stderr=subprocess.DEVNULL)
        cls.base = "http://%s:%d" % (LOOP, cls.port)
        for _ in range(50):
            try:
                socket.create_connection((LOOP, cls.port), timeout=0.2).close(); break
            except OSError:
                time.sleep(0.1)

    @classmethod
    def tearDownClass(cls):
        cls.proc.kill(); cls.fileserver.shutdown()

    def call(self, path, body=None, key=None, method=None):
        req = urllib.request.Request(self.base + path, data=json.dumps(body).encode() if body is not None else None, method=method)
        if key is not None:
            req.add_header("X-TrStudio-Key", key)
        if body is not None:
            req.add_header("Content-Type", "application/json")
        try:
            with urllib.request.urlopen(req, timeout=10) as r:
                return r.status, json.loads(r.read())
        except urllib.error.HTTPError as e:
            return e.code, json.loads(e.read())

    def test_refused_without_key(self):
        code, body = self.call("/health")
        self.assertEqual(code, 401); self.assertIn("key", body["error"])

    def test_refused_with_wrong_key(self):
        self.assertEqual(self.call("/health", key="wrong")[0], 401)

    def test_refused_from_network_not_allowed(self):
        s = json.load(open(self.settings)); s["allow"] = ["10.255.255.0/24"]; s["port"] = free_port()  # fixture network
        other = os.path.join(self.tmp, "other.json"); json.dump(s, open(other, "w"))
        p = subprocess.Popen([sys.executable, "-I", WORKER, "--settings", other], stderr=subprocess.DEVNULL)
        try:
            time.sleep(1.0)
            req = urllib.request.Request("http://%s:%d/health" % (LOOP, s["port"]), headers={"X-TrStudio-Key": self.key})
            with self.assertRaises(urllib.error.HTTPError) as c:
                urllib.request.urlopen(req, timeout=5)
            self.assertEqual(c.exception.code, 403)
        finally:
            p.kill()

    def test_health_reports_machine_and_models(self):
        code, body = self.call("/health", key=self.key)
        self.assertEqual(code, 200)
        self.assertIn("chip", body["machine"])
        self.assertEqual(body["modelFolders"]["checkpoints"], 1)
        self.assertIn("voice", body)

    def test_download_lands_in_the_models_folder(self):
        url = "http://%s:%d/tiny-upscaler.pth" % (LOOP, self.fileport)
        code, body = self.call("/models/downloads", {"url": url, "folder": "upscale_models"}, key=self.key)
        self.assertEqual(code, 202)
        for _ in range(100):
            st = self.call("/models/downloads/" + body["id"], key=self.key)[1]
            if st["state"] in ("done", "failed"):
                break
            time.sleep(0.1)
        self.assertEqual(st["state"], "done", st)
        self.assertEqual(st["bytes"], len(self.payload))
        self.assertEqual(open(os.path.join(self.models, "upscale_models", "tiny-upscaler.pth"), "rb").read(), self.payload)
        self.assertIn("tiny-upscaler.pth", self.call("/models/upscale_models", key=self.key)[1]["files"])
        # the same file again is refused, not overwritten
        self.assertEqual(self.call("/models/downloads", {"url": url, "folder": "upscale_models"}, key=self.key)[0], 409)

    def test_folder_escape_refused(self):
        code, _ = self.call("/models/downloads", {"url": "http://x/y.bin", "folder": "../etc"}, key=self.key)
        self.assertEqual(code, 400)


if __name__ == "__main__":
    unittest.main(verbosity=2)
