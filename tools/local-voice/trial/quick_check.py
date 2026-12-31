# Transcribe + median F0 for every wav in a folder (argument 1).
import glob, sys, librosa, numpy as np
from faster_whisper import WhisperModel
m = WhisperModel("large-v3", device="cpu", compute_type="int8")
for f in sorted(glob.glob(sys.argv[1] + "/*.wav")):
    y, sr = librosa.load(f, sr=16000)
    segs, _ = m.transcribe(y, language="hi", beam_size=5, temperature=0.0, condition_on_previous_text=False)
    f0, _, _ = librosa.pyin(y, fmin=60, fmax=400, sr=sr); f0 = f0[~np.isnan(f0)]
    print(f.split("/")[-1], round(len(y) / sr, 2), round(float(np.median(f0)), 1), " ".join(s.text for s in segs))
