// The sound and the keys of the Chat page. It opens no address: the microphone's sound goes to the app, and the app's sound is played here.

const pieceSeconds = 0.2;
let microphone = null;
let player = null;

/** Turns the browser's samples into 16-bit samples at the asked rate, taking the middle of the samples that fall together. */
export function toPcm16(samples, fromRate, toRate) {
    const step = fromRate / toRate;
    const out = new Int16Array(Math.floor(samples.length / step));
    for (let i = 0; i < out.length; i++) {
        const start = Math.floor(i * step);
        const end = Math.max(start + 1, Math.min(samples.length, Math.floor((i + 1) * step)));
        let sum = 0;
        for (let j = start; j < end; j++) sum += samples[j];
        const value = Math.max(-1, Math.min(1, sum / (end - start)));
        out[i] = Math.round(value < 0 ? value * 32768 : value * 32767);
    }
    return out;
}

/** Turns 16-bit little-endian bytes into the browser's samples. */
export function fromPcm16(bytes) {
    const view = new DataView(bytes.buffer, bytes.byteOffset, bytes.byteLength);
    const out = new Float32Array(Math.floor(bytes.byteLength / 2));
    for (let i = 0; i < out.length; i++) out[i] = view.getInt16(i * 2, true) / 32768;
    return out;
}

/** Starts the microphone. Gives null when it runs, else "refused", "missing" or "failed". */
export async function startMicrophone(listener, sampleRate) {
    stopMicrophone();
    // Without this the window cannot use any microphone; that says nothing about whether there is one.
    if (!navigator.mediaDevices?.getUserMedia) return "failed";
    let stream;
    try {
        stream = await navigator.mediaDevices.getUserMedia({ audio: { channelCount: 1, echoCancellation: true, noiseSuppression: true }, video: false });
    } catch (error) {
        return error?.name === "NotAllowedError" || error?.name === "SecurityError" ? "refused" : error?.name === "NotFoundError" ? "missing" : "failed";
    }
    try {
        const context = new AudioContext();
        const source = context.createMediaStreamSource(stream);
        const node = context.createScriptProcessor(4096, 1, 1);
        const own = { stream, context, held: [], count: 0, listener, sampleRate };
        node.onaudioprocess = event => {
            if (microphone !== own) return;
            const samples = toPcm16(event.inputBuffer.getChannelData(0), context.sampleRate, sampleRate);
            own.held.push(samples);
            own.count += samples.length;
            if (own.count >= sampleRate * pieceSeconds) send(own);
        };
        source.connect(node);
        // It must be connected to run; it writes silence, so nothing is heard back.
        node.connect(context.destination);
        microphone = own;
        await context.resume();
        return null;
    } catch {
        stream.getTracks().forEach(track => track.stop());
        microphone = null;
        return "failed";
    }
}

/** Ends the microphone and gives the last piece of sound. The system's microphone sign goes off. */
export function stopMicrophone() {
    const own = microphone;
    microphone = null;
    if (!own) return Promise.resolve();
    own.stream.getTracks().forEach(track => track.stop());
    own.context.close();
    return send(own);
}

function send(own) {
    if (own.count === 0) return Promise.resolve();
    const all = new Int16Array(own.count);
    let at = 0;
    for (const part of own.held) {
        all.set(part, at);
        at += part.length;
    }
    own.held = [];
    own.count = 0;
    return own.listener.invokeMethodAsync("OnSound", new Uint8Array(all.buffer));
}

/** Plays a piece of sound after the pieces before it. */
export function play(bytes, sampleRate) {
    if (bytes.length < 2) return;
    player ??= { context: new AudioContext(), next: 0, playing: new Set() };
    const own = player;
    const samples = fromPcm16(bytes);
    const buffer = own.context.createBuffer(1, samples.length, sampleRate);
    buffer.copyToChannel(samples, 0);
    const source = own.context.createBufferSource();
    source.buffer = buffer;
    source.connect(own.context.destination);
    own.next = Math.max(own.next, own.context.currentTime + 0.02);
    source.start(own.next);
    own.next += buffer.duration;
    own.playing.add(source);
    source.onended = () => {
        own.playing.delete(source);
        if (own.playing.size === 0) own.done?.();
    };
}

/** Ends when everything has been played. */
export function playedOut() {
    const own = player;
    return !own || own.playing.size === 0 ? Promise.resolve() : new Promise(resolve => { own.done = resolve; });
}

/** Silence, now. */
export function stopPlaying() {
    const own = player;
    player = null;
    if (!own) return;
    own.playing.forEach(source => { source.onended = null; source.stop(); });
    own.playing.clear();
    own.done?.();
    own.context.close();
}

/** Enter sends, Shift and Enter makes a new line. While letters are still being put together (Hindi and others), Enter belongs to the keyboard. */
export function sendOnEnter(box, buttonId) {
    box?.addEventListener("keydown", event => {
        if (event.key !== "Enter" || event.shiftKey || event.isComposing || event.keyCode === 229) return;
        event.preventDefault();
        document.getElementById(buttonId)?.click();
    });
}

/** Shows the newest words, unless the reader has scrolled up. */
export function showNewest(thread) {
    if (thread && thread.scrollHeight - thread.scrollTop - thread.clientHeight < 160) thread.scrollTop = thread.scrollHeight;
}
