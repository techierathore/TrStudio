# Speech-to-text check (faster-whisper large-v3, language hi) + CER vs script + median F0.
import json, sys, os, re, unicodedata, glob
import numpy as np, librosa
from faster_whisper import WhisperModel
d = sys.argv[1]
lines = {l["id"]: l for l in json.load(open(os.path.join(os.path.dirname(__file__), "lines.json")))}
def norm(s):
    s = unicodedata.normalize("NFC", s).replace("़", "")  # drop nukta
    s = re.sub(r"[^\w\s]|_", "", s)                              # punctuation (danda is not \w)
    s = s.replace("ँ", "ं")                                       # chandrabindu ~ anusvara
    return re.sub(r"\s+", "", s)                                 # spaces: CER on letters only
def lev(a, b):
    p = list(range(len(b) + 1))
    for i, x in enumerate(a, 1):
        c = [i]
        for j, y in enumerate(b, 1): c.append(min(p[j] + 1, c[j - 1] + 1, p[j - 1] + (x != y)))
        p = c
    return p[-1]
m = WhisperModel("large-v3", device="cpu", compute_type="int8")
rows = []
for f in sorted(glob.glob(f"{d}/*_[0-9]_*.wav")):
    mo = re.match(r".*/(parler|chatterbox)_(\d)_(\w+)\.wav", f)
    model, i, voice = mo.group(1), int(mo.group(2)), mo.group(3)
    y, sr = librosa.load(f, sr=16000)
    segs, _ = m.transcribe(y, language="hi", beam_size=5, temperature=0.0, condition_on_previous_text=False)
    hyp = " ".join(s.text.strip() for s in segs)
    ref = lines[i]["text"]; r, h = norm(ref), norm(hyp)
    cer = lev(r, h) / max(1, len(r))
    f0, vf, _ = librosa.pyin(y, fmin=60, fmax=400, sr=sr)
    f0 = f0[~np.isnan(f0)]
    rows.append({"model": model, "id": i, "voice": voice, "ref": ref, "heard": hyp, "cer": round(cer, 3),
                 "f0_median_hz": round(float(np.median(f0)), 1) if len(f0) else None, "audio_s": round(len(y) / sr, 2)})
    print(rows[-1], flush=True)
json.dump(rows, open(f"{d}/scores.json", "w"), ensure_ascii=False, indent=1)
