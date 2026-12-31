"""Sample-copying voice server: Chatterbox Multilingual on this Mac (BRD-338, REQ-UI-184). localhost:8193 (this machine only).

It is called by server.py (the Local voice), never by TrStudio directly: POST /speak there with "sampleBase64" comes here.

GET  /health -> {"model": ..., "ready": bool, "loaded": bool, "error": ...}   ready = the program is installed and can load
POST /speak  {"text", "language", "sampleBase64", "seed"?} -> audio/wav in the sample's voice
             headers: X-Audio-Seconds, X-Generation-Seconds, X-Seed
POST /free   -> {"freed": true}   lets go of the model, so the video program has the memory

The model is loaded on the first line, not at start, because it and the video program do not need the memory at the same time.
The sample is written to a temporary file for the one line and removed after it; nothing is kept.
"""
import base64, gc, importlib.util, io, json, os, sys, tempfile, threading, time
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer

HOST, PORT = "localhost", int(os.environ.get("LV_CLONE_PORT", "8193"))
MAX_BODY = 48 * 1024 * 1024  # a 15 second sample as base64
MODEL_NAME = "chatterbox-multilingual"

LOCK = threading.Lock()  # one line at a time; others wait their turn
MODEL = {}
STATE = {"error": None if importlib.util.find_spec("chatterbox") else "Chatterbox is not installed (bash tools/local-voice/setup.sh trial)"}


def model():
    if "m" not in MODEL:
        import torch
        from chatterbox.mtl_tts import ChatterboxMultilingualTTS
        dev = os.environ.get("LV_DEVICE") or ("mps" if torch.backends.mps.is_available() else "cpu")
        MODEL.update(torch=torch, m=ChatterboxMultilingualTTS.from_pretrained(device=dev))
        print("voice copier ready on", dev, flush=True)
    return MODEL["torch"], MODEL["m"]


def free():
    with LOCK:
        had = MODEL.pop("m", None) is not None
        torch = MODEL.pop("torch", None)
        gc.collect()
        if torch is not None and torch.backends.mps.is_available():
            torch.mps.empty_cache()
    return had


def synth(text, language, sample, seed):
    import soundfile as sf
    fd, path = tempfile.mkstemp(suffix=".wav" if sample[:4] == b"RIFF" else ".mp3")
    try:
        with os.fdopen(fd, "wb") as f:
            f.write(sample)
        torch, m = model()
        torch.manual_seed(seed)
        t = time.time()
        w = m.generate(text, language_id=language, audio_prompt_path=path, exaggeration=0.5, cfg_weight=0.5)
        a = w.squeeze().cpu().numpy()
        buf = io.BytesIO(); sf.write(buf, a, m.sr, format="WAV", subtype="PCM_16")
        return buf.getvalue(), len(a) / m.sr, time.time() - t
    finally:
        try: os.remove(path)
        except OSError: pass


class H(BaseHTTPRequestHandler):
    def log_message(self, *a):
        pass

    def _json(self, code, obj):
        b = json.dumps(obj, ensure_ascii=False).encode("utf-8")
        self.send_response(code); self.send_header("Content-Type", "application/json; charset=utf-8")
        self.send_header("Content-Length", str(len(b))); self.end_headers(); self.wfile.write(b)

    def do_GET(self):
        if self.path.rstrip("/") == "/health":
            return self._json(200, {"model": MODEL_NAME, "ready": STATE["error"] is None, "loaded": "m" in MODEL, "error": STATE["error"]})
        self._json(404, {"error": "not found"})

    def do_POST(self):
        path = self.path.rstrip("/")
        try:
            n = int(self.headers.get("Content-Length", "0"))
            if n < 0 or n > MAX_BODY:
                return self._json(400, {"error": "body too large"})
            req = json.loads(self.rfile.read(n).decode("utf-8") or "{}")
        except Exception:
            return self._json(400, {"error": "bad request"})
        if path == "/free":
            return self._json(200, {"freed": True, "had": free()})
        if path != "/speak":
            return self._json(404, {"error": "not found"})
        try:
            text = (req.get("text") or "").strip()
            sample = base64.b64decode(req.get("sampleBase64") or "")
            seed = int(req.get("seed") if req.get("seed") is not None else 1234)
        except Exception:
            return self._json(400, {"error": "bad request"})
        if not text or not sample:
            return self._json(400, {"error": "text and sampleBase64 are required"})
        if len(text) > 1000:
            return self._json(400, {"error": "text too long (max 1000 characters)"})
        if STATE["error"]:
            return self._json(503, {"error": STATE["error"]})
        try:
            with LOCK:
                wav, audio_s, gen_s = synth(text, (req.get("language") or "hi").strip().lower()[:2], sample, seed)
        except Exception as e:
            return self._json(500, {"error": repr(e)})
        self.send_response(200); self.send_header("Content-Type", "audio/wav"); self.send_header("Content-Length", str(len(wav)))
        self.send_header("X-Audio-Seconds", f"{audio_s:.3f}"); self.send_header("X-Generation-Seconds", f"{gen_s:.3f}"); self.send_header("X-Seed", str(seed))
        self.end_headers(); self.wfile.write(wav)


if __name__ == "__main__":
    srv = ThreadingHTTPServer((HOST, PORT), H)
    print(f"voice copier on http://{HOST}:{PORT} (loads its model on the first line)", flush=True)
    srv.serve_forever()
