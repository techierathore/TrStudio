"""Speech check server: faster-whisper large-v3 on this Mac (cpu, int8). localhost:8191 (this machine only), one check at a time.

GET  /health -> {"model": "large-v3", "ready": bool, "device": "cpu", "error": ...}
POST /check  {"audioBase64" or "path", "text", "language"?} -> {"heard": ..., "match": 0-100, "same": bool, "letters": 0-100}
             with "pieces": true also {"times": [[word, start, end]], "heardPieces": ..., "timesPieces": [[word, start, end]]}:
             the sound is heard once more pause by pause with Whisper's guard against loops off, so a line said twice is heard
             twice (BRD-341), and every word carries its seconds, so a repeat at the end can be cut.
             `match` is the share of the line's words that were heard, in per cent; `same` is true at 85 or more.
Words are compared as the listener hears them: NFC, nukta removed, punctuation removed, lower case (BRD-297).
The venv's PyAV is too old for faster-whisper's own reader, so ffmpeg turns any sound into 16 kHz mono first.
"""
import base64, json, os, re, subprocess, sys, tempfile, threading, unicodedata, wave
from difflib import SequenceMatcher
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer

import numpy as np

HOST, PORT = "localhost", int(os.environ.get("LV_ASR_PORT", "8191"))
MODEL_NAME = os.environ.get("LV_ASR_MODEL", "large-v3")
SAME_AT = 0.85
MAX_BODY = 64 * 1024 * 1024  # a base64 WAV of a few minutes

STATE = {"ready": False, "error": None}
LOCK = threading.Lock()  # one check at a time; others wait their turn
MODEL = {}


def load_model():
    try:
        from faster_whisper import WhisperModel
        MODEL["m"] = WhisperModel(MODEL_NAME, device="cpu", compute_type="int8")
        STATE["ready"] = True
    except Exception as e:  # reported by /health
        STATE["error"] = repr(e)


def words(text):
    """The words of a line, without punctuation, nukta and case differences (so spellings of the same sound match)."""
    t = unicodedata.normalize("NFC", text or "").replace("़", "")
    t = re.sub(r"[।॥.,?!…:;\"'“”‘’\-—()\[\]]", " ", t)
    return [w for w in t.lower().split() if w]


def compare(line, heard):
    """(match in per cent, same?, letters in per cent) of the heard words against the line's words. The letter score leaves the
    spaces out: a language checked through its nearest one (Bhojpuri as Hindi) is split into words differently (REQ-FN-163)."""
    a, b = words(line), words(heard)
    ratio = SequenceMatcher(None, a, b).ratio() if a or b else 1.0
    same = (not a and not b) or ratio >= SAME_AT
    la, lb = "".join(a), "".join(b)
    letters = SequenceMatcher(None, la, lb).ratio() if la or lb else 1.0
    return round(ratio * 100), bool(same), round(letters * 100)


def audio(path):
    """The sound as 16 kHz mono floats (ffmpeg writes a temporary wav; numpy reads it)."""
    fd, wav_path = tempfile.mkstemp(suffix=".wav"); os.close(fd)
    try:
        subprocess.run(["ffmpeg", "-y", "-loglevel", "error", "-i", path, "-ac", "1", "-ar", "16000", wav_path], check=True)
        with wave.open(wav_path) as w:
            return np.frombuffer(w.readframes(w.getnframes()), dtype=np.int16).astype(np.float32) / 32768.0
    finally:
        try: os.remove(wav_path)
        except OSError: pass


def timed(segments, offset=0.0):
    return [[w.word.strip(), round(w.start + offset, 2), round(w.end + offset, 2)] for s in segments for w in (s.words or [])]


def pieces(a, step=1600, loud_at=0.012):
    """The stretches of sound between pauses of 0.3 seconds, as sample positions (step = 0.1 second)."""
    loud = [float(np.sqrt(np.mean(a[i:i + step] ** 2))) > loud_at for i in range(0, max(0, len(a) - step), step)]
    out, start, quiet = [], None, 0
    for i, is_loud in enumerate(loud + [False] * 4):
        if is_loud:
            start, quiet = (i if start is None else start), 0
        elif start is not None:
            quiet += 1
            if quiet >= 3:
                if i - quiet - start >= 2: out.append((max(0, start * step - 2400), min(len(a), (i - quiet + 1) * step + 2400)))
                start = None
    return out


def check(path, text, language, by_piece=False):
    a = audio(path)
    segments, _ = MODEL["m"].transcribe(a, language=language or None, beam_size=5, vad_filter=False, word_timestamps=by_piece)
    segments = list(segments)
    heard = " ".join(s.text.strip() for s in segments).strip()
    match, same, letters = compare(text, heard)
    result = {"heard": heard, "match": match, "same": same, "letters": letters}
    if by_piece:
        spoken, times = [], []
        for start, end in pieces(a):
            part, _ = MODEL["m"].transcribe(a[start:end], language=language or None, beam_size=5, vad_filter=False, word_timestamps=True,
                                            condition_on_previous_text=False, compression_ratio_threshold=None,
                                            no_speech_threshold=None, log_prob_threshold=None)
            part = list(part)
            spoken += [s.text.strip() for s in part]; times += timed(part, start / 16000)
        result.update(times=timed(segments), heardPieces=" ".join(spoken).strip(), timesPieces=times)
    return result


class H(BaseHTTPRequestHandler):
    def log_message(self, *a):
        pass

    def _json(self, code, obj):
        b = json.dumps(obj, ensure_ascii=False).encode("utf-8")
        self.send_response(code); self.send_header("Content-Type", "application/json; charset=utf-8")
        self.send_header("Content-Length", str(len(b))); self.end_headers(); self.wfile.write(b)

    def do_GET(self):
        if self.path.rstrip("/") == "/health":
            return self._json(200, {"model": MODEL_NAME, "ready": STATE["ready"], "device": "cpu", "error": STATE["error"]})
        self._json(404, {"error": "not found"})

    def do_POST(self):
        if self.path.rstrip("/") != "/check":
            return self._json(404, {"error": "not found"})
        tmp = None
        try:
            n = int(self.headers.get("Content-Length", "0"))
            if n <= 0 or n > MAX_BODY:
                return self._json(400, {"error": "body missing or too large"})
            req = json.loads(self.rfile.read(n).decode("utf-8"))
            text = req.get("text") or ""
            language = (req.get("language") or "").strip() or None
            if req.get("audioBase64"):
                fd, tmp = tempfile.mkstemp(suffix=".audio"); os.close(fd)
                with open(tmp, "wb") as f:
                    f.write(base64.b64decode(req["audioBase64"]))
                path = tmp
            elif req.get("path") and os.path.isfile(req["path"]):
                path = req["path"]
            else:
                return self._json(400, {"error": "audioBase64 or an existing path is required"})
        except Exception:
            return self._json(400, {"error": "bad request"})
        if not STATE["ready"]:
            return self._json(503, {"error": STATE["error"] or "model still loading"})
        try:
            with LOCK:
                result = check(path, text, language, bool(req.get("pieces")))
        except Exception as e:
            return self._json(500, {"error": repr(e)})
        finally:
            if tmp:
                try: os.remove(tmp)
                except OSError: pass
        self._json(200, result)


if __name__ == "__main__":
    threading.Thread(target=load_model, daemon=True).start()
    srv = ThreadingHTTPServer((HOST, PORT), H)
    print(f"speech check server on http://{HOST}:{PORT}", flush=True)
    srv.serve_forever()
