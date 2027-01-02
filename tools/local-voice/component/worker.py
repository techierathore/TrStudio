"""TrStudio's own voice helper. The app starts it, talks to it over this program's input and output, and ends it. It opens no port,
reads no settings of the user and never uses the network. It cannot be used by hand: without the app's greeting it ends.

A frame is one line of JSON and then as many bytes as its "bytes" says. The app asks with an "id"; every answer carries that id and the
last one has "last": true. The work itself (speaking, copying a voice, listening) is in engines.py; this file only talks and ends in time.
"""
import array, json, os, queue, signal, sys, threading, time

NAME, PROTOCOL = "trstudio-voice", 1
HERE = os.path.dirname(os.path.abspath(__file__))
MOST_BYTES, LONGEST_LINE, MOST_SOUND = 96 * 1024 * 1024, 4 * 1024 * 1024, 16000 * 2 * 60 * 30


class Cancelled(Exception):
    """The app no longer wants the answer."""


def end(code=0):
    """Ends this helper and everything it started, now."""
    try:
        if os.getpgrp() == os.getpid():
            os.killpg(os.getpid(), signal.SIGKILL)
    finally:
        os._exit(code)


class Job:
    def __init__(self, talk, head, data):
        self.talk, self.head, self.data, self.id = talk, head, data, head.get("id")
        self.stopped, self.sound = threading.Event(), queue.Queue()

    def check(self):
        if self.stopped.is_set():
            raise Cancelled()

    def answer(self, kind, data=b"", last=False, **more):
        self.talk.send({"id": self.id, "kind": kind, "last": last, **more}, data)


class Talk:
    def __init__(self, source, sink):
        self.source, self.sink, self.lock = source, sink, threading.Lock()

    def send(self, head, data=b""):
        head["bytes"] = len(data)
        with self.lock:
            self.sink.write(json.dumps(head, ensure_ascii=False).encode("utf-8") + b"\n")
            self.sink.write(data)
            self.sink.flush()

    def read(self):
        line = self.source.readline(LONGEST_LINE)
        if not line.endswith(b"\n"):
            return None
        head = json.loads(line)
        count = int(head.get("bytes") or 0)
        if count < 0 or count > MOST_BYTES:
            return None
        data = self.source.read(count) if count else b""
        return (head, data) if len(data) == count else None


def loudness(pcm):
    samples = array.array("h", pcm[: len(pcm) // 2 * 2])
    return sum(abs(s) for s in samples[::4]) / max(1, len(samples[::4]))


def listen(job, engine):
    """Hears 16 kHz sound as it comes. A sentence is final after a pause; before that its text may still change."""
    language, rate = job.head.get("language"), int(job.head.get("rate") or 16000)
    step, pause, longest, again = 3200, 7, 16000 * 2 * 26, 16000 * 2 * 2  # 0.1 s; 0.7 s; 26 s; a new partial after 2 s
    rest, said, quiet, loud, told, total = b"", b"", 0, False, 0, 0
    heard = language

    def hear(kind):
        nonlocal heard
        text, found = engine.hear(said, language, job.check)
        heard = found or heard
        job.check()
        if text:
            job.answer(kind, text=text, language=heard)

    while True:
        job.check()
        try:
            piece = job.sound.get(timeout=0.1)
        except queue.Empty:
            continue
        if piece is not None:
            total += len(piece)
            if total > MOST_SOUND * max(1, rate / 16000):
                raise ValueError("The recording is too long.")
            rest += engine.to_16k(piece, rate)
        while len(rest) >= step or (piece is None and rest):
            part, rest = rest[:step], rest[step:]
            is_loud = loudness(part) > 250
            quiet = 0 if is_loud else quiet + 1
            loud = loud or is_loud
            said = said + part if loud else part  # one quiet step before the first word is kept
            if loud and (quiet >= pause or len(said) >= longest):
                hear("final")
                said, loud, quiet, told = b"", False, 0, 0
        if piece is None:
            if loud:
                hear("final")
            return
        if loud and len(said) - told >= again and job.sound.empty():
            told = len(said)
            hear("partial")


def take_up(rights):
    """Takes up the app's rights to folders the user chose in the Mac's folder window. This helper is a program of its own, so macOS does not give it the app's
    rights by itself; the app sends a bookmark of each folder, and resolving one starts the right. It is held until this helper ends. True when all were given."""
    if not rights:
        return True
    import base64, ctypes
    cf = ctypes.CDLL("/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation")
    cf.CFDataCreate.restype, cf.CFDataCreate.argtypes = ctypes.c_void_p, [ctypes.c_void_p, ctypes.c_char_p, ctypes.c_long]
    cf.CFURLCreateByResolvingBookmarkData.restype = ctypes.c_void_p
    cf.CFURLCreateByResolvingBookmarkData.argtypes = [ctypes.c_void_p, ctypes.c_void_p, ctypes.c_ulong, ctypes.c_void_p, ctypes.c_void_p, ctypes.c_void_p, ctypes.c_void_p]
    cf.CFURLStartAccessingSecurityScopedResource.restype, cf.CFURLStartAccessingSecurityScopedResource.argtypes = ctypes.c_ubyte, [ctypes.c_void_p]
    given = []
    for right in rights:
        raw = base64.b64decode(right)
        data = cf.CFDataCreate(None, raw, len(raw))
        url = cf.CFURLCreateByResolvingBookmarkData(None, data, (1 << 8) | (1 << 9), None, None, None, None) if data else None
        if url:
            cf.CFURLStartAccessingSecurityScopedResource(url)
        given.append(bool(url))
    return all(given)


def work(role, jobs, loaded):
    import engines
    while True:
        job = jobs.get()
        try:
            job.check()
            op, head = job.head.get("op"), job.head
            if op == "load":
                loaded.clear()
                take_up(head.get("rights"))  # a file that still cannot be read is the load's own error
                loaded["engine"] = engines.load(role, head["engine"], head["folder"], head.get("files") or {}, head.get("component") or HERE)
                job.answer("loaded", last=True)
                continue
            engine = loaded.get("engine")
            if engine is None:
                raise ValueError("No model is loaded.")
            if op == "speak" and role in ("speak", "copy"):
                for pcm, rate in engine.speak(head, job.data, job.check):
                    job.check()
                    job.answer("audio", pcm, rate=rate)
            elif op == "listen" and role == "listen":
                listen(job, engine)
            elif op == "check" and role == "listen":
                job.answer("checked", **engine.compare(job.data, head.get("text") or "", head.get("language"), bool(head.get("pieces")), job.check))
            else:
                raise ValueError("This helper does not do that.")
            job.answer("done", last=True)
        except Cancelled:
            job.answer("cancelled", last=True)
        except BaseException as e:  # the app says it in its own words; the detail is for the log
            job.answer("error", last=True, message="The Local voice could not do that.", detail=f"{type(e).__name__}: {e}"[:300])


def watch(parent):
    """The input closes when the app is gone; this is the second way to notice."""
    while os.getppid() == parent:
        time.sleep(0.5)
    end()


def stay_here(event, _):
    """What is spoken, heard or copied never leaves this Mac: no library in here may look up a name, connect or open a port."""
    if event in ("socket.connect", "socket.bind", "socket.sendto", "socket.sendmsg", "socket.getaddrinfo", "socket.gethostbyname"):
        raise PermissionError("the voice helper has no network")


def main():
    role = sys.argv[sys.argv.index("--role") + 1]
    parent = os.getppid()
    try:
        os.setsid()
    except OSError:
        pass
    # What a library prints may not get between the frames.
    out = os.fdopen(os.dup(1), "wb")
    os.dup2(2, 1)
    sys.path[:0] = [HERE, os.path.join(HERE, "lib", role)]
    sys.addaudithook(stay_here)
    threading.Thread(target=watch, args=(parent,), daemon=True).start()
    talk = Talk(sys.stdin.buffer, out)
    first = talk.read()
    if first is None or first[0].get("op") != "hello" or first[0].get("protocol") != PROTOCOL or first[0].get("parent") != parent:
        end(2)
    talk.send({"id": first[0]["id"], "kind": "hello", "last": True, "name": NAME, "protocol": PROTOCOL, "role": role, "nonce": first[0].get("nonce"), "pid": os.getpid()})
    jobs, open_jobs = queue.Queue(), {}
    threading.Thread(target=work, args=(role, jobs, {}), daemon=True).start()
    while True:
        frame = talk.read()
        if frame is None or frame[0].get("op") == "quit":
            end()
        head, data = frame
        op, target = head.get("op"), open_jobs.get(head.get("target"))
        if op == "cancel":
            if target:
                target.stopped.set()
        elif op == "sound":
            if target:
                target.sound.put(data)
        elif op == "sound-end":
            if target:
                target.sound.put(None)
        else:
            job = Job(talk, head, data)
            open_jobs = {k: v for k, v in list(open_jobs.items())[-20:]}
            open_jobs[job.id] = job
            jobs.put(job)


if __name__ == "__main__":
    try:
        main()
    except BaseException as e:
        print("voice helper:", repr(e), file=sys.stderr, flush=True)
        end(1)
