/* The sound side of TrStudio's own voice (REQ-FN-193): a clip that is really played, speech that is played piece by piece, and the microphone.
   The microphone is let go by one function, and everything that can end it calls that function: Stop, an interrupt, the page going away, the
   device going away, a page that no longer answers, and a stop that comes while the Mac is still asking for permission. */

/** Plays a clip through an audio element and tells the page where it is. */
export function openClip(aPage) {
  const vAudio = new Audio();
  let vOpen = true;
  const tell = (aPlaying) => { if (vOpen) aPage.invokeMethodAsync("OnClipMoved", vAudio.currentTime || 0, aPlaying).catch(() => { }); };
  vAudio.addEventListener("timeupdate", () => tell(!vAudio.paused && !vAudio.ended));
  vAudio.addEventListener("ended", () => tell(false));
  vAudio.addEventListener("pause", () => tell(false));
  return {
    async play(aUrl, aFrom) {
      if (vAudio.src !== aUrl) { vAudio.src = aUrl; }
      vAudio.currentTime = aFrom || 0;
      try { await vAudio.play(); return true; } catch { return false; }
    },
    pause() { vAudio.pause(); },
    close() { vOpen = false; vAudio.pause(); vAudio.removeAttribute("src"); vAudio.load(); }
  };
}

/** Plays 16-bit pieces one after the other; stop() is silent at once. */
export function openSpeaker(aPage) {
  const vContext = new (window.AudioContext || window.webkitAudioContext)();
  let vNext = 0, vPlaying = new Set(), vFinished = false, vOpen = true;
  const done = () => { if (vOpen && vFinished && vPlaying.size === 0) { vFinished = false; aPage.invokeMethodAsync("OnSpoken").catch(() => { }); } };
  return {
    async add(aBytes, aRate) {
      if (!vOpen) return;
      if (vContext.state === "suspended") { await vContext.resume(); }
      const vSamples = new Int16Array(aBytes.slice().buffer);
      if (!vOpen || vSamples.length === 0) return;
      const vBuffer = vContext.createBuffer(1, vSamples.length, aRate);
      const vChannel = vBuffer.getChannelData(0);
      for (let i = 0; i < vSamples.length; i++) { vChannel[i] = vSamples[i] / 32768; }
      const vSource = vContext.createBufferSource();
      vSource.buffer = vBuffer;
      vSource.connect(vContext.destination);
      vNext = Math.max(vNext, vContext.currentTime + 0.02);
      vSource.start(vNext);
      vNext += vBuffer.duration;
      vPlaying.add(vSource);
      vSource.onended = () => { vPlaying.delete(vSource); done(); };
    },
    finish() { vFinished = true; done(); },
    stop() {
      vFinished = false; vNext = 0;
      for (const vSource of vPlaying) { vSource.onended = null; try { vSource.stop(); } catch { } }
      vPlaying.clear();
    },
    close() { this.stop(); vOpen = false; vContext.close().catch(() => { }); }
  };
}

/** The microphone. rate() is known before it is opened, so listening can be asked for first and the microphone opened only when it is wanted. */
export function openMicrophone(aPage) {
  let vContext = null, vStream = null, vNode = null, vSource = null, vClosed = false, vLimit = 0;
  const context = () => {
    if (!vContext) {
      const vKind = window.AudioContext || window.webkitAudioContext;
      try { vContext = new vKind({ sampleRate: 16000 }); } catch { vContext = new vKind(); }
    }
    return vContext;
  };
  const release = () => {
    vClosed = true;
    clearTimeout(vLimit);
    window.removeEventListener("pagehide", release);
    if (vNode) { vNode.onaudioprocess = null; try { vNode.disconnect(); } catch { } }
    if (vSource) { try { vSource.disconnect(); } catch { } }
    if (vStream) { for (const vTrack of vStream.getTracks()) { vTrack.onended = null; vTrack.stop(); } }
    if (vContext) { vContext.close().catch(() => { }); }
    vNode = vSource = vStream = vContext = null;
  };
  const lost = () => { const vWas = !vClosed; release(); if (vWas) { aPage.invokeMethodAsync("OnMicrophoneLost").catch(() => { }); } };
  return {
    rate() { return Math.round(context().sampleRate); },
    async start() {
      if (vClosed) return "closed";
      if (!navigator.mediaDevices || !navigator.mediaDevices.getUserMedia) { release(); return "missing"; }
      let vGiven;
      try {
        vGiven = await navigator.mediaDevices.getUserMedia({ audio: { channelCount: 1, echoCancellation: true, noiseSuppression: true }, video: false });
      } catch (vProblem) {
        release();
        return vProblem && (vProblem.name === "NotAllowedError" || vProblem.name === "SecurityError") ? "refused" : "missing";
      }
      vStream = vGiven;
      if (vClosed) { release(); return "closed"; }   // Stop was pressed while the Mac was asking.
      window.addEventListener("pagehide", release);
      for (const vTrack of vStream.getTracks()) { vTrack.onended = lost; }
      const vNow = context();
      if (vNow.state === "suspended") { await vNow.resume(); }
      if (vClosed) { release(); return "closed"; }
      vSource = vNow.createMediaStreamSource(vStream);
      vNode = vNow.createScriptProcessor(4096, 1, 1);
      vNode.onaudioprocess = (aEvent) => {
        const vIn = aEvent.inputBuffer.getChannelData(0), vOut = new Int16Array(vIn.length);
        for (let i = 0; i < vIn.length; i++) { vOut[i] = Math.max(-1, Math.min(1, vIn[i])) * 32767; }
        aPage.invokeMethodAsync("OnSound", new Uint8Array(vOut.buffer)).catch(release);
      };
      vSource.connect(vNode);
      vNode.connect(vNow.destination);
      vLimit = setTimeout(lost, 10 * 60 * 1000);
      return "open";
    },
    isOpen() { return !!vStream && vStream.getTracks().some(aTrack => aTrack.readyState === "live"); },
    stop: release
  };
}
