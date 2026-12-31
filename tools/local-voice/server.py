"""Local voice server: Indic Parler-TTS (Apache 2.0) on this Mac. localhost:8190 (this machine only), one request at a time.

GET  /health -> {"model": ..., "ready": bool, "device": ..., "error": ...}
POST /speak  {"text", "language", "voice", "seed"?} -> audio/wav
             headers: X-Audio-Seconds, X-Generation-Seconds, X-Voice-Key, X-Voice-Speaker, X-Seed
             with "sampleBase64" the line is spoken in that sample's voice by clone_server.py (Chatterbox, BRD-338), which this
             server passes it to; {"free": true} alone asks that program to let go of its memory.
A voice key always gives the same voice: its settings (speaker name, description, seed) are made once and
kept in <data>/voices/<key>.json.
"""
import hashlib, io, json, os, re, sys, threading, time, urllib.error, urllib.request
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer

HOST, PORT = "localhost", int(os.environ.get("LV_PORT", "8190"))
REPO = os.environ.get("LV_PARLER_REPO", "RXD03/indic-parler-tts")  # ungated Apache-2.0 copy of ai4bharat/indic-parler-tts
DATA = os.environ.get("LV_DATA", os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "data", "local-voice"))
VOICES = os.path.join(DATA, "voices")
MAX_BODY = 48 * 1024 * 1024  # a line with a 15 second voice sample as base64
CLONE = "http://localhost:" + os.environ.get("LV_CLONE_PORT", "8193")  # the sample-copying program beside this one

STATE = {"ready": False, "error": None, "device": None}
LOCK = threading.Lock()  # one synthesis at a time; others wait their turn
MODEL = {}

SPEAKERS = {  # Hindi named speakers of the model card
    ("f", "young"): "Divya", ("f", "old"): "Rani", ("m", "young"): "Aman", ("m", "old"): "Rohit"}
PRESETS = {  # characters of the test story; any other key is derived once from the key text
    "meera": ("f", "young", "a 28-year-old Indian woman"),
    "ravi": ("m", "old", "a 62-year-old Indian man"),
}
STYLE = {
    ("f", "young"): "warm and soft, a young woman speaking at a moderate pace",
    ("f", "old"): "calm and a little husky, a middle-aged woman speaking slowly",
    ("m", "young"): "clear and steady, a young man speaking at a moderate pace",
    ("m", "old"): "low and gravelly, an older man speaking slowly and gently"}


def derive_voice(key, who):
    """Settings for a new key, from `who` (the key itself or a short description)."""
    t = who.lower()
    sex = "f" if re.search(r"\b(woman|female|girl|she|mother|daughter|lady|wife)\b", t) else \
          "m" if re.search(r"\b(man|male|boy|he|father|son|gentleman|husband)\b", t) else None
    m = re.search(r"(\d{1,2})[- ]?(?:year|yr)", t)
    age = int(m.group(1)) if m else None
    h = int(hashlib.sha256(key.encode()).hexdigest(), 16)
    if sex is None:
        sex = "f" if h % 2 == 0 else "m"
    if age is None:
        age = 30 if (h >> 1) % 2 == 0 else 60
    return sex, "old" if age >= 45 else "young"


def voice_settings(key, hint):
    safe = re.sub(r"[^a-z0-9_-]+", "-", key.strip().lower()).strip("-")[:60] or "voice"
    path = os.path.join(VOICES, safe + ".json")
    if os.path.exists(path):
        return json.load(open(path, encoding="utf-8")), safe
    if safe in PRESETS:
        sex, age, who = PRESETS[safe]
    else:
        sex, age = derive_voice(key, hint or key)
        who = hint or key
    spk = SPEAKERS[(sex, age)]
    s = {"key": safe, "who": who, "speaker": spk, "seed": int(hashlib.sha256(safe.encode()).hexdigest()[:8], 16),
         "description": f"{spk}'s voice is {STYLE[(sex, age)]}, with very clear audio and almost no background noise."}
    os.makedirs(VOICES, exist_ok=True)
    with open(path, "w", encoding="utf-8") as f:
        json.dump(s, f, ensure_ascii=False, indent=1)
    return s, safe


def load_model():
    try:
        import torch
        from parler_tts import ParlerTTSForConditionalGeneration
        from transformers import AutoTokenizer
        dev = os.environ.get("LV_DEVICE") or ("mps" if torch.backends.mps.is_available() else "cpu")
        m = ParlerTTSForConditionalGeneration.from_pretrained(REPO).to(dev)
        MODEL.update(torch=torch, m=m, dev=dev, tok=AutoTokenizer.from_pretrained(REPO),
                     dtok=AutoTokenizer.from_pretrained(m.config.text_encoder._name_or_path))
        STATE.update(ready=True, device=dev)
        print("model ready on", dev, flush=True)
    except Exception as e:  # report through /health
        STATE["error"] = repr(e)
        print("model load failed:", e, flush=True)


def synth(text, voice, seed):
    import numpy as np, soundfile as sf
    torch, m, dev = MODEL["torch"], MODEL["m"], MODEL["dev"]
    s, safe = voice_settings(voice, None)
    use_seed = s["seed"] if seed is None else int(seed)
    torch.manual_seed(use_seed)
    d = MODEL["dtok"](s["description"], return_tensors="pt").to(dev)
    p = MODEL["tok"](text, return_tensors="pt").to(dev)
    t = time.time()
    g = m.generate(input_ids=d.input_ids, attention_mask=d.attention_mask,
                   prompt_input_ids=p.input_ids, prompt_attention_mask=p.attention_mask)
    a = g.cpu().float().numpy().squeeze()
    gen = time.time() - t
    buf = io.BytesIO(); sf.write(buf, a, m.config.sampling_rate, format="WAV", subtype="PCM_16")
    return buf.getvalue(), len(a) / m.config.sampling_rate, gen, s, use_seed


def copies_samples():
    """Whether the sample-copying program beside this one answers and can speak."""
    try:
        with urllib.request.urlopen(CLONE + "/health", timeout=2) as r:
            return bool(json.load(r).get("ready"))
    except Exception:
        return False


class H(BaseHTTPRequestHandler):
    def log_message(self, fmt, *a):
        sys.stderr.write("%s %s\n" % (self.address_string(), fmt % a))

    def _json(self, code, obj):
        b = json.dumps(obj, ensure_ascii=False).encode("utf-8")
        self.send_response(code); self.send_header("Content-Type", "application/json; charset=utf-8")
        self.send_header("Content-Length", str(len(b))); self.end_headers(); self.wfile.write(b)

    def _copy(self, path, raw):
        """Passes a line with a voice sample to the sample-copying program and gives its answer back unchanged."""
        try:
            with urllib.request.urlopen(urllib.request.Request(CLONE + path, data=raw, headers={"Content-Type": "application/json"}), timeout=900) as r:
                body, code, head = r.read(), r.status, r.headers
        except urllib.error.HTTPError as e:
            body, code, head = e.read(), e.code, e.headers
        except Exception as e:
            return self._json(503, {"error": "the sample-copying voice program does not answer: %s" % e})
        self.send_response(code); self.send_header("Content-Type", head.get("Content-Type", "application/json")); self.send_header("Content-Length", str(len(body)))
        for k in ("X-Audio-Seconds", "X-Generation-Seconds", "X-Seed"):
            if head.get(k): self.send_header(k, head[k])
        self.end_headers(); self.wfile.write(body)

    def do_GET(self):
        if self.path.split("?")[0] == "/health":
            return self._json(200, {"model": "indic-parler-tts", "ready": STATE["ready"], "device": STATE["device"], "error": STATE["error"],
                                    "copiesSamples": copies_samples()})
        self._json(404, {"error": "not found"})

    def do_POST(self):
        if self.path.split("?")[0] != "/speak":
            return self._json(404, {"error": "not found"})
        try:
            if "chunked" in (self.headers.get("Transfer-Encoding") or "").lower():
                # .NET's PostAsJsonAsync sends chunks with no Content-Length (first real episode, 2 Dec 2026).
                raw = b""
                while True:
                    size = int(self.rfile.readline().strip().split(b";")[0] or b"0", 16)
                    if size == 0:
                        self.rfile.readline()
                        break
                    raw += self.rfile.read(size); self.rfile.readline()
                    if len(raw) > MAX_BODY:
                        return self._json(400, {"error": "body too large"})
            else:
                n = int(self.headers.get("Content-Length", "0"))
                if n <= 0 or n > MAX_BODY:
                    return self._json(400, {"error": "body missing or too large"})
                raw = self.rfile.read(n)
            req = json.loads(raw.decode("utf-8"))
            if req.get("free") or req.get("sampleBase64"):
                return self._copy("/free" if req.get("free") else "/speak", raw)
            text = (req.get("text") or "").strip(); voice = (req.get("voice") or "").strip()
            if not text or not voice:
                return self._json(400, {"error": "text and voice are required"})
            if len(text) > 1000:
                return self._json(400, {"error": "text too long (max 1000 characters)"})
        except Exception:
            return self._json(400, {"error": "bad request"})
        if not STATE["ready"]:
            return self._json(503, {"error": STATE["error"] or "model still loading"})
        try:
            with LOCK:
                wav, audio_s, gen_s, s, seed = synth(text, voice, req.get("seed"))
        except Exception as e:
            return self._json(500, {"error": repr(e)})
        self.send_response(200); self.send_header("Content-Type", "audio/wav"); self.send_header("Content-Length", str(len(wav)))
        self.send_header("X-Audio-Seconds", f"{audio_s:.3f}"); self.send_header("X-Generation-Seconds", f"{gen_s:.3f}")
        self.send_header("X-Voice-Key", s["key"]); self.send_header("X-Voice-Speaker", s["speaker"]); self.send_header("X-Seed", str(seed))
        self.end_headers(); self.wfile.write(wav)


if __name__ == "__main__":
    threading.Thread(target=load_model, daemon=True).start()
    srv = ThreadingHTTPServer((HOST, PORT), H)
    print(f"local voice server on http://{HOST}:{PORT}", flush=True)
    srv.serve_forever()
