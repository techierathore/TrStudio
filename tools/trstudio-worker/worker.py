"""TrStudio helper: lets TrStudio on another Mac use this machine's ComfyUI models folder,
the Local voice and the speech check (BRD-316, BRD-317, BRD-318). Python standard library only.

Every value comes from the helper's own settings file (default ~/.trstudio-worker/settings.json, or --settings PATH):
the addresses it listens on, its port, the networks it answers, the key, the ComfyUI models folder, and where the Local voice and the speech check answer on this machine. Nothing is read from the
environment and no address is built in. install.sh writes the file; edit it and restart the helper to change it.

Every call must carry the key in the X-TrStudio-Key header, and come from a network listed in "allow".
"""
import argparse, hmac, ipaddress, json, os, platform, re, secrets, shutil, subprocess, sys, threading, time, uuid
import urllib.error, urllib.request
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer

VERSION = "1.0"
MAX_BODY = 200 * 1024 * 1024
FOLDER_NAME = re.compile(r"^[A-Za-z0-9_\-]+$")
FILE_NAME = re.compile(r"^[A-Za-z0-9_\-. ()+]+$")

SETTINGS = {}
DOWNLOADS = {}
STATE_LOCK = threading.Lock()


def default_settings_path():
    return os.path.join(os.path.expanduser("~"), ".trstudio-worker", "settings.json")


def load_settings(path):
    with open(path, "r", encoding="utf-8") as f:
        s = json.load(f)
    missing = [k for k in ("listen", "port", "allow", "key") if not s.get(k)]
    if missing:
        raise SystemExit("The settings file %s lacks: %s. Run install.sh again." % (path, ", ".join(missing)))
    if len(s["key"]) < 24:
        raise SystemExit("The key in %s is too short (at least 24 characters)." % path)
    s["allow_nets"] = [ipaddress.ip_network(n, strict=False) for n in s["allow"]]
    for k in ("comfyModels", "work"):
        if s.get(k):
            s[k] = os.path.expanduser(s[k])
    s.setdefault("work", os.path.join(os.path.dirname(os.path.abspath(path)), "work"))
    os.makedirs(s["work"], exist_ok=True)
    return s


# ---------- what this machine holds ----------

def run(cmd, timeout=10):
    try:
        return subprocess.run(cmd, capture_output=True, text=True, timeout=timeout).stdout.strip()
    except Exception:
        return ""


def machine():
    chip = run(["sysctl", "-n", "machdep.cpu.brand_string"]) or platform.processor() or platform.machine()
    mem = run(["sysctl", "-n", "hw.memsize"])
    disk_root = SETTINGS.get("comfyModels") or SETTINGS["work"]
    try:
        free = shutil.disk_usage(disk_root).free
    except OSError:
        free = 0
    return {"name": platform.node(), "chip": chip, "memoryGb": round(int(mem) / 1024 ** 3) if mem.isdigit() else None,
            "freeDiskGb": round(free / 1024 ** 3, 1)}


def get_json(url, timeout=3):
    try:
        with urllib.request.urlopen(url, timeout=timeout) as r:
            return json.loads(r.read().decode("utf-8"))
    except Exception as e:
        return {"ready": False, "error": "does not answer at %s (%s)" % (url, e.__class__.__name__)}


def model_counts():
    root = SETTINGS.get("comfyModels")
    if not root or not os.path.isdir(root):
        return None
    counts = {}
    for name in sorted(os.listdir(root)):
        p = os.path.join(root, name)
        if os.path.isdir(p):
            counts[name] = sum(1 for _, _, files in os.walk(p) for f in files if not f.startswith(".") and not f.endswith(".partial"))
    return counts


def health():
    voice = get_json(SETTINGS["voice"].rstrip("/") + "/health") if SETTINGS.get("voice") else {"ready": False, "error": "not set in the helper's settings"}
    check = get_json(SETTINGS["speechCheck"].rstrip("/") + "/health") if SETTINGS.get("speechCheck") else {"ready": False, "error": "not set in the helper's settings"}
    return {"helper": VERSION, "machine": machine(),
            "voice": voice, "speechCheck": check,
            "comfyModels": SETTINGS.get("comfyModels") or None, "modelFolders": model_counts()}


# ---------- model downloads ----------

def download_job(dl_id, url, target, token):
    dl = DOWNLOADS[dl_id]
    part = target + ".partial"
    try:
        have = os.path.getsize(part) if os.path.exists(part) else 0
        headers = {"User-Agent": "TrStudio-helper/" + VERSION}
        if token:
            headers["Authorization"] = "Bearer " + token
        if have:
            headers["Range"] = "bytes=%d-" % have
        r = urllib.request.urlopen(urllib.request.Request(url, headers=headers), timeout=60)
        if have and r.status != 206:
            have = 0
        total = r.headers.get("Content-Length")
        dl["total"] = (int(total) + have) if total else None
        dl.update(state="downloading", bytes=have)
        mode = "ab" if have else "wb"
        last_t, last_b = time.time(), have
        with open(part, mode) as f:
            while True:
                if dl.get("cancel"):
                    dl.update(state="cancelled", message="stopped; the part kept so it can resume")
                    return
                chunk = r.read(1024 * 1024)
                if not chunk:
                    break
                f.write(chunk)
                dl["bytes"] += len(chunk)
                now = time.time()
                if now - last_t >= 1:
                    dl["bytesPerSecond"] = int((dl["bytes"] - last_b) / (now - last_t))
                    last_t, last_b = now, dl["bytes"]
        os.replace(part, target)
        dl.update(state="done", message="saved", path=target, bytesPerSecond=0)
    except urllib.error.HTTPError as e:
        dl.update(state="failed", message="the download address answered %s %s" % (e.code, e.reason))
    except Exception as e:
        dl.update(state="failed", message="%s: %s" % (e.__class__.__name__, e))


# ---------- the HTTP side ----------

class Handler(BaseHTTPRequestHandler):
    server_version = "TrStudioHelper/" + VERSION

    def log_message(self, fmt, *a):
        sys.stderr.write("%s %s %s\n" % (time.strftime("%Y-%m-%d %H:%M:%S"), self.client_address[0], fmt % a))

    def send_json(self, code, obj):
        b = json.dumps(obj, ensure_ascii=False).encode("utf-8")
        self.send_response(code)
        self.send_header("Content-Type", "application/json; charset=utf-8")
        self.send_header("Content-Length", str(len(b)))
        self.end_headers()
        self.wfile.write(b)

    def allowed(self):
        try:
            ip = ipaddress.ip_address(self.client_address[0].split("%")[0])
            if ip.version == 6 and ip.ipv4_mapped:
                ip = ip.ipv4_mapped
        except ValueError:
            return self.refuse(403, "address not understood")
        if not any(ip in n for n in SETTINGS["allow_nets"]):
            return self.refuse(403, "this machine's network is not in the helper's allowed networks")
        given = self.headers.get("X-TrStudio-Key") or ""
        if not hmac.compare_digest(given.encode("utf-8"), SETTINGS["key"].encode("utf-8")):
            return self.refuse(401, "the helper's key is missing or wrong")
        return True

    def refuse(self, code, message):
        self.send_json(code, {"error": message})
        return False

    def body(self):
        n = int(self.headers.get("Content-Length") or "0")
        if n <= 0 or n > MAX_BODY:
            raise ValueError("body missing or too large")
        return json.loads(self.rfile.read(n).decode("utf-8"))

    def forward(self, base_key, path, payload):
        base = SETTINGS.get(base_key)
        if not base:
            return self.send_json(503, {"error": "%s is not set in the helper's settings" % base_key})
        data = json.dumps(payload).encode("utf-8")
        req = urllib.request.Request(base.rstrip("/") + path, data=data, headers={"Content-Type": "application/json"})
        try:
            with urllib.request.urlopen(req, timeout=600) as r:
                raw, ctype, code = r.read(), r.headers.get("Content-Type", "application/octet-stream"), r.status
        except urllib.error.HTTPError as e:
            raw, ctype, code = e.read(), e.headers.get("Content-Type", "application/json"), e.code
        except Exception as e:
            return self.send_json(503, {"error": "%s does not answer: %s" % (base_key, e)})
        self.send_response(code)
        self.send_header("Content-Type", ctype)
        self.send_header("Content-Length", str(len(raw)))
        self.end_headers()
        self.wfile.write(raw)

    def do_GET(self):
        if not self.allowed():
            return
        path = self.path.split("?")[0].rstrip("/")
        if path == "/health":
            return self.send_json(200, health())
        if path == "/voice/health":
            return self.send_json(200, get_json(SETTINGS["voice"].rstrip("/") + "/health") if SETTINGS.get("voice") else {"ready": False, "error": "not set"})
        if path == "/speech/health":
            return self.send_json(200, get_json(SETTINGS["speechCheck"].rstrip("/") + "/health") if SETTINGS.get("speechCheck") else {"ready": False, "error": "not set"})
        m = re.match(r"^/models/downloads/([0-9a-f]{32})$", path)
        if m:
            dl = DOWNLOADS.get(m.group(1))
            return self.send_json(200, {k: v for k, v in dl.items() if k != "cancel"}) if dl else self.send_json(404, {"error": "no such download"})
        m = re.match(r"^/models/([A-Za-z0-9_\-]+)$", path)
        if m:
            root = SETTINGS.get("comfyModels")
            d = os.path.join(root or "", m.group(1))
            if not root or not os.path.isdir(d):
                return self.send_json(404, {"error": "no such models folder"})
            return self.send_json(200, {"folder": m.group(1), "files": sorted(f for f in os.listdir(d) if not f.startswith(".") and not f.endswith(".partial"))})
        self.send_json(404, {"error": "not found"})

    def do_POST(self):
        if not self.allowed():
            return
        path = self.path.split("?")[0].rstrip("/")
        try:
            req = self.body()
        except Exception as e:
            return self.send_json(400, {"error": str(e)})
        if path == "/voice/speak":
            return self.forward("voice", "/speak", req)
        if path == "/speech/check":
            if "path" in req:
                return self.send_json(400, {"error": "send the sound as audioBase64; paths of the other machine mean nothing here"})
            return self.forward("speechCheck", "/check", req)
        if path == "/models/downloads":
            root = SETTINGS.get("comfyModels")
            if not root or not os.path.isdir(root):
                return self.send_json(503, {"error": "the ComfyUI models folder is not set in the helper's settings"})
            url, folder, name = req.get("url", ""), req.get("folder", ""), req.get("filename") or os.path.basename(req.get("url", "").split("?")[0])
            if not url.startswith("https://") and not url.startswith("http://"):
                return self.send_json(400, {"error": "the download address must start with http:// or https://"})
            if not FOLDER_NAME.match(folder) or not FILE_NAME.match(name) or name in (".", ".."):
                return self.send_json(400, {"error": "folder or file name not allowed"})
            os.makedirs(os.path.join(root, folder), exist_ok=True)
            target = os.path.join(root, folder, name)
            if os.path.exists(target):
                return self.send_json(409, {"error": "%s is already in %s" % (name, folder)})
            dl_id = uuid.uuid4().hex
            DOWNLOADS[dl_id] = {"id": dl_id, "state": "starting", "folder": folder, "filename": name, "bytes": 0, "total": None, "bytesPerSecond": 0, "message": ""}
            threading.Thread(target=download_job, args=(dl_id, url, target, req.get("token")), daemon=True).start()
            return self.send_json(202, {"id": dl_id})
        self.send_json(404, {"error": "not found"})

    def do_DELETE(self):
        if not self.allowed():
            return
        path = self.path.split("?")[0].rstrip("/")
        m = re.match(r"^/models/downloads/([0-9a-f]{32})$", path)
        if m and m.group(1) in DOWNLOADS:
            DOWNLOADS[m.group(1)]["cancel"] = True
            return self.send_json(200, {"stopping": True})
        self.send_json(404, {"error": "not found"})


class Server(ThreadingHTTPServer):
    daemon_threads = True

    def __init__(self, address, handler):
        if ":" in address[0]:
            import socket
            self.address_family = socket.AF_INET6
        super().__init__(address, handler)


def main(argv=None):
    global SETTINGS
    ap = argparse.ArgumentParser(description="TrStudio helper")
    ap.add_argument("--settings", default=default_settings_path(), help="the settings file (default ~/.trstudio-worker/settings.json)")
    ap.add_argument("--new-key", action="store_true", help="print a new random key and stop")
    a = ap.parse_args(argv)
    if a.new_key:
        print(secrets.token_urlsafe(32))
        return 0
    SETTINGS = load_settings(a.settings)
    servers = []
    for addr in SETTINGS["listen"]:
        try:
            servers.append(Server((addr, int(SETTINGS["port"])), Handler))
        except OSError as e:
            sys.stderr.write("cannot listen on %s:%s: %s\n" % (addr, SETTINGS["port"], e))
    if not servers:
        sys.stderr.write("the helper could not listen on any address from %s\n" % a.settings)
        return 1
    for s in servers[1:]:
        threading.Thread(target=s.serve_forever, daemon=True).start()
    sys.stderr.write("TrStudio helper %s listening on %s port %s; answering %s\n" % (VERSION, ", ".join(SETTINGS["listen"]), SETTINGS["port"], ", ".join(SETTINGS["allow"])))
    try:
        servers[0].serve_forever()
    except KeyboardInterrupt:
        pass
    return 0


if __name__ == "__main__":
    sys.exit(main())
