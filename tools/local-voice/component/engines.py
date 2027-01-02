"""The three engines of TrStudio's own voice, each loaded from files that are on this Mac already. Nothing here downloads.

speak   Indic Parler-TTS   preset voices          files: the model's folder, and its description tokenizer in description-tokenizer/ or where the app's list says
copy    Chatterbox         the voice of a sample  files: the folder ChatterboxMultilingualTTS.from_local reads
listen  faster-whisper     speech to text         files: a CTranslate2 folder
"""
import hashlib, json, os, re, subprocess, tempfile, unicodedata, wave
from difflib import SequenceMatcher

SAME_AT = 0.85
# The only programs outside the component that a manifest may name, and only a package made for one Mac does (package/packaging.json).
THIS_MAC = {"ffmpeg": "/opt/homebrew/bin/ffmpeg", "ffprobe": "/opt/homebrew/bin/ffprobe"}


def load(role, engine, folder, files, component):
    made = {("speak", "parler"): Parler, ("copy", "chatterbox"): Chatterbox, ("listen", "faster-whisper"): Whisper}.get((role, engine))
    if made is None:
        raise ValueError(f"{engine} is not an engine to {role}")
    if any(not os.path.exists(path) for path in files.values()):
        raise FileNotFoundError("a file of the model is not here")
    return made(folder, component, files)


def device(torch):
    return "mps" if torch.backends.mps.is_available() else "cpu"


def sentences(text, longest=220):
    """The text in pieces that can be spoken one after the other, so the first sound comes early and an interrupt takes effect."""
    out = []
    for part in re.findall(r"[^।॥.!?\n]+[।॥.!?]*", text):
        part = part.strip()
        while len(part) > longest:
            cut = max(part.rfind(mark, 40, longest) for mark in (",", ";", " "))
            cut = cut if cut > 0 else longest
            out.append(part[:cut + 1].strip()); part = part[cut + 1:].strip()
        if re.search(r"\w", part):
            out.append(part)
    return out or [text.strip()]


def to_pcm(samples):
    """Sound as the app takes it. The models speak one line softly and the next one too loudly, so every line gets the same loudness here, before anything is cut off."""
    import numpy as np
    return (np.clip(level(np.asarray(samples, dtype=np.float32).reshape(-1)), -1, 1) * 32767).astype("<i2").tobytes()


def level(a, target=0.1, most=0.891, longest_gain=10.0):
    """The same loudness for every line: the spoken parts at -20 dB, no peak above -1 dB. Near-silence stays as it is, so noise is never made loud."""
    import numpy as np
    if a.size == 0:
        return a
    peak, blocks = float(np.abs(a).max()), np.array_split(a, max(1, a.size // 1024))
    power = np.array([float(np.mean(b * b)) for b in blocks])
    if peak < 0.005:
        return a
    spoken = power[power > power.max() / 100]  # pauses do not count: 20 dB below the loudest part is not speech
    return a * min(target / float(np.sqrt(spoken.mean())), most / peak, longest_gain)


def program(component, name):
    """Where the manifest says FFmpeg or FFprobe is: in the component's bin folder, or the one allowed place outside it. PATH and settings are never asked."""
    try:
        with open(os.path.join(component, "voice-component.json"), encoding="utf-8") as f:
            manifest = json.load(f)
    except (OSError, ValueError) as e:
        raise ValueError(f"the component has no usable manifest: {type(e).__name__}")
    if not isinstance(manifest, dict):
        raise ValueError("the component has no usable manifest")
    path = os.path.join(component, "bin", name)
    if "programs" in manifest or "onlyForThisMac" in manifest:
        if manifest.get("programs") != THIS_MAC or manifest.get("onlyForThisMac") is not True:
            raise ValueError("the manifest names another FFmpeg than the ones TrStudio may use")
        path = THIS_MAC[name]
    if not os.access(path, os.X_OK):
        raise FileNotFoundError(f"{path} is not there or cannot be started")
    return path


def ffmpeg(component, arguments, data):
    """Runs the component's FFmpeg; it belongs to this helper's group and ends with it."""
    done = subprocess.run([program(component, "ffmpeg"), "-hide_banner", "-loglevel", "error", "-nostdin", *arguments], input=data, stdout=subprocess.PIPE, stderr=subprocess.PIPE)
    if done.returncode != 0:
        raise ValueError("the sound could not be read: " + done.stderr.decode("utf-8", "replace")[:200])
    return done.stdout


def paced(component, pcm, rate, speed):
    speed = min(2.0, max(0.5, float(speed or 1)))
    if abs(speed - 1) < 0.01:
        return pcm
    shape = ["-f", "s16le", "-ar", str(rate), "-ac", "1"]
    return ffmpeg(component, [*shape, "-i", "pipe:0", "-filter:a", f"atempo={speed}", *shape, "pipe:1"], pcm)


def sound_file(component, data, rate):
    """A recording of any kind as a one-channel WAV file; the caller removes it."""
    fd, source = tempfile.mkstemp(suffix=".sound")
    with os.fdopen(fd, "wb") as f:
        f.write(data)
    try:
        # From a file and not a pipe: an M4A recording keeps its index at the end.
        pcm = ffmpeg(component, ["-i", source, "-f", "s16le", "-ar", str(rate), "-ac", "1", "pipe:1"], None)
    finally:
        os.remove(source)
    fd, path = tempfile.mkstemp(suffix=".wav"); os.close(fd)
    with wave.open(path, "wb") as w:
        w.setnchannels(1); w.setsampwidth(2); w.setframerate(rate); w.writeframes(pcm)
    return path


SPEAKERS = {("f", "young"): "Divya", ("f", "old"): "Rani", ("m", "young"): "Aman", ("m", "old"): "Rohit"}
PRESETS = {"meera": ("f", "young"), "ravi": ("m", "old")}
# Voice studio's ready-made voices: each has a speaker of its own, so choosing another voice is really another voice.
NAMED = {"en-aria": ("Mary", ("f", "young")), "en-ravi": ("Thoma", ("m", "old")), "hi-meera": ("Divya", ("f", "young")), "hi-arjun": ("Rohit", ("m", "young")), "hinglish-zoya": ("Rani", ("f", "young"))}
STYLE = {
    ("f", "young"): "warm and soft, a young woman speaking at a moderate pace",
    ("f", "old"): "calm and a little husky, a middle-aged woman speaking slowly",
    ("m", "young"): "clear and steady, a young man speaking at a moderate pace",
    ("m", "old"): "low and gravelly, an older man speaking slowly and gently"}


def voice_of(key, hint=None):
    """(description, seed) of a voice key. The same key gives the same voice, as the earlier voice server gave it."""
    safe = re.sub(r"[^a-z0-9_-]+", "-", key.strip().lower()).strip("-")[:60] or "voice"
    name = None
    if safe in NAMED:
        name, kind = NAMED[safe]
    elif safe in PRESETS:
        kind = PRESETS[safe]
    else:
        who, number = (hint or key).lower(), int(hashlib.sha256(key.encode()).hexdigest(), 16)
        sex = "f" if re.search(r"\b(woman|female|girl|she|mother|daughter|lady|wife)\b", who) else "m" if re.search(r"\b(man|male|boy|he|father|son|gentleman|husband)\b", who) else None
        years = re.search(r"(\d{1,2})[- ]?(?:year|yr)", who)
        age = int(years.group(1)) if years else 30 if (number >> 1) % 2 == 0 else 60
        kind = (sex or ("f" if number % 2 == 0 else "m"), "old" if age >= 45 else "young")
    name = name or SPEAKERS[kind]
    return f"{name}'s voice is {STYLE[kind]}, with very clear audio and almost no background noise.", int(hashlib.sha256(safe.encode()).hexdigest()[:8], 16)


class Parler:
    def __init__(self, folder, component, files=None):
        import torch
        from parler_tts import ParlerTTSForConditionalGeneration
        from transformers import AutoTokenizer
        # The second word list comes from another source, so in a folder of the Hugging Face tools it stands beside the model and not in it.
        listed = (files or {}).get("description-tokenizer/tokenizer.json")
        words = os.path.dirname(listed) if listed else os.path.join(folder, "description-tokenizer")
        if not os.path.isdir(words):
            raise FileNotFoundError("the model has no description-tokenizer folder")
        self.torch, self.dev, self.component = torch, device(torch), component
        self.model = ParlerTTSForConditionalGeneration.from_pretrained(folder, local_files_only=True).to(self.dev)
        self.words, self.about = AutoTokenizer.from_pretrained(folder, local_files_only=True), AutoTokenizer.from_pretrained(words, local_files_only=True)

    def speak(self, head, sample, check):
        from transformers import StoppingCriteria, StoppingCriteriaList

        class Stop(StoppingCriteria):
            def __call__(self, ids, scores, **more):
                check()  # leaves the generation at the next step when it was cancelled
                return ids.new_zeros(ids.shape[0], dtype=torch.bool)

        torch = self.torch
        description, seed = voice_of(head["voice"], head.get("who"))
        about = self.about(description, return_tensors="pt").to(self.dev)
        for text in [head["text"]] if head.get("whole") else sentences(head["text"]):
            check()
            torch.manual_seed(int(head["seed"]) if head.get("seed") is not None else seed)
            words = self.words(text, return_tensors="pt").to(self.dev)
            made = self.model.generate(input_ids=about.input_ids, attention_mask=about.attention_mask, prompt_input_ids=words.input_ids,
                                       prompt_attention_mask=words.attention_mask, stopping_criteria=StoppingCriteriaList([Stop()]))
            rate = self.model.config.sampling_rate
            yield paced(self.component, to_pcm(made.cpu().float().numpy()), rate, head.get("speed")), rate


class Chatterbox:
    def __init__(self, folder, component, files=None):
        import torch
        from chatterbox.mtl_tts import ChatterboxMultilingualTTS
        self.torch, self.component = torch, component
        self.model = ChatterboxMultilingualTTS.from_local(folder, device(torch))

    def speak(self, head, sample, check):
        if not sample:
            raise ValueError("there is no sample to copy")
        path = sound_file(self.component, sample, 24000)
        try:
            for text in [head["text"]] if head.get("whole") else sentences(head["text"]):
                check()
                self.torch.manual_seed(int(head["seed"]) if head.get("seed") is not None else 1234)
                made = self.model.generate(text, language_id=(head.get("language") or "hi").strip().lower()[:2], audio_prompt_path=path, exaggeration=0.5, cfg_weight=0.5)
                yield paced(self.component, to_pcm(made.cpu().numpy()), self.model.sr, head.get("speed")), self.model.sr
        finally:
            os.remove(path)


def words(text):
    """The words of a line, without punctuation, nukta and case differences, so spellings of the same sound match."""
    t = unicodedata.normalize("NFC", text or "").replace("\u093c", "")
    t = re.sub(r"[।॥.,?!…:;\"'“”‘’\-—()\[\]]", " ", t)
    return [w for w in t.lower().split() if w]


def compared(line, heard):
    a, b = words(line), words(heard)
    ratio = SequenceMatcher(None, a, b).ratio() if a or b else 1.0
    la, lb = "".join(a), "".join(b)
    letters = SequenceMatcher(None, la, lb).ratio() if la or lb else 1.0
    return {"heard": heard, "match": round(ratio * 100), "same": bool((not a and not b) or ratio >= SAME_AT), "letters": round(letters * 100)}


def timed(segments, offset=0.0):
    return [[w.word.strip(), round(w.start + offset, 2), round(w.end + offset, 2)] for s in segments for w in (s.words or [])]


def pieces(a, step=1600, loud_at=0.012):
    """The stretches of sound between pauses of 0.3 seconds, as sample positions (step = 0.1 second)."""
    import numpy as np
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


class Whisper:
    def __init__(self, folder, component, files=None):
        from faster_whisper import WhisperModel
        self.component = component
        self.model = WhisperModel(folder, device="cpu", compute_type="int8", local_files_only=True)

    @staticmethod
    def spoken(language):
        # Hinglish is Hindi with English words in it; Whisper knows it as Hindi.
        return {"hinglish": "hi"}.get((language or "").lower(), (language or "").lower()[:2] or None)

    @staticmethod
    def to_16k(pcm, rate):
        import numpy as np
        if rate == 16000:
            return pcm
        a = np.frombuffer(pcm, dtype="<i2").astype(np.float32)
        count = int(len(a) * 16000 / rate)
        return np.interp(np.linspace(0, len(a), count, endpoint=False), np.arange(len(a)), a).astype("<i2").tobytes() if count else b""

    def hear(self, pcm, language, check):
        import numpy as np
        a = np.frombuffer(pcm, dtype="<i2").astype(np.float32) / 32768.0
        segments, info = self.model.transcribe(a, language=self.spoken(language), beam_size=5, vad_filter=False, condition_on_previous_text=False)
        out = []
        for s in segments:
            check()
            out.append(s.text.strip())
        return " ".join(out).strip(), info.language

    def compare(self, sound, text, language, by_piece, check):
        import numpy as np
        path = sound_file(self.component, sound, 16000)
        try:
            with wave.open(path) as w:
                a = np.frombuffer(w.readframes(w.getnframes()), dtype=np.int16).astype(np.float32) / 32768.0
        finally:
            os.remove(path)
        segments = []
        for s in self.model.transcribe(a, language=language or None, beam_size=5, vad_filter=False, word_timestamps=by_piece)[0]:
            check(); segments.append(s)
        result = compared(text, " ".join(s.text.strip() for s in segments).strip())
        if by_piece:
            said, times = [], []
            for start, stop in pieces(a):
                check()
                part = list(self.model.transcribe(a[start:stop], language=language or None, beam_size=5, vad_filter=False, word_timestamps=True, condition_on_previous_text=False,
                                                  compression_ratio_threshold=None, no_speech_threshold=None, log_prob_threshold=None)[0])
                said += [s.text.strip() for s in part]; times += timed(part, start / 16000)
            result.update(times=timed(segments), heardPieces=" ".join(said).strip(), timesPieces=times)
        return result
