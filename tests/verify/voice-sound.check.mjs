/* REQ-FN-193: the sound script of TrStudio's own voice, with a made-up browser. No browser, no microphone, no sound, no network.
   Run: node --test tests/verify/voice-sound.check.mjs */
import { test } from "node:test";
import assert from "node:assert/strict";
import { readFile } from "node:fs/promises";

const vScript = await readFile(new URL("../../src/TrStudioUI/Pages/Voice/VoiceTalk.razor.js", import.meta.url), "utf8");
const objSound = await import("data:text/javascript;base64," + Buffer.from(vScript).toString("base64"));

/** A made-up browser. aAsk says how the permission question ends. */
function browser(aAsk = async () => { }) {
  const vWorld = { tracks: [], contexts: [], told: [], listeners: new Map(), page: null };
  class Node { constructor() { this.connected = true; } connect() { } disconnect() { this.connected = false; } }
  class Context {
    constructor(aOptions) { this.sampleRate = aOptions?.sampleRate ?? 48000; this.state = "suspended"; this.currentTime = 0; this.sources = []; vWorld.contexts.push(this); this.destination = {}; }
    async resume() { this.state = "running"; }
    async close() { this.state = "closed"; }
    createMediaStreamSource() { return this.source = new Node(); }
    createScriptProcessor() { return this.node = new Node(); }
    createBuffer(_, aLength, aRate) { return { duration: aLength / aRate, getChannelData: () => new Float32Array(aLength) }; }
    createBufferSource() { const vOne = { connect() { }, start(aAt) { vOne.at = aAt; }, stop() { vOne.stopped = true; } }; this.sources.push(vOne); return vOne; }
  }
  globalThis.window = {
    AudioContext: Context,
    addEventListener: (aName, aCall) => vWorld.listeners.set(aName, aCall),
    removeEventListener: (aName) => vWorld.listeners.delete(aName),
  };
  Object.defineProperty(globalThis, "navigator", {
    configurable: true,
    value: { mediaDevices: { async getUserMedia() { await aAsk(); const vTrack = { readyState: "live", stop() { this.readyState = "ended"; } }; vWorld.tracks.push(vTrack); return { getTracks: () => [vTrack] }; } } },
  });
  vWorld.page = { invokeMethodAsync: async (aName, ...aRest) => { vWorld.told.push([aName, ...aRest]); if (vWorld.gone) throw new Error("the page is gone"); } };
  return vWorld;
}

const released = (aWorld) => aWorld.tracks.every((aTrack) => aTrack.readyState === "ended") && aWorld.contexts.every((aContext) => aContext.state === "closed") && !aWorld.listeners.has("pagehide");
const heard = (aWorld) => aWorld.contexts[0].node.onaudioprocess({ inputBuffer: { getChannelData: () => new Float32Array([0, 0.5, -2]) } });

test("REQ-FN-193 the microphone is not opened before it is started, and gives 16-bit samples", async () => {
  const vWorld = browser();
  const vMicrophone = objSound.openMicrophone(vWorld.page);
  assert.equal(vMicrophone.rate(), 16000);
  assert.equal(vWorld.tracks.length, 0);
  assert.equal(await vMicrophone.start(), "open");
  heard(vWorld);
  assert.deepEqual([...new Int16Array(vWorld.told[0][1].buffer)], [0, 16383, -32767]);
  vMicrophone.stop();
  assert.ok(released(vWorld));
});

test("REQ-FN-193 the microphone is let go on Stop, on Stop pressed twice, when the page goes away, and when the page no longer answers", async () => {
  for (const vHow of ["stop", "twice", "pagehide", "gone"]) {
    const vWorld = browser();
    const vMicrophone = objSound.openMicrophone(vWorld.page);
    await vMicrophone.start();
    assert.ok(vMicrophone.isOpen());
    if (vHow === "pagehide") { vWorld.listeners.get("pagehide")(); }
    else if (vHow === "gone") { vWorld.gone = true; heard(vWorld); await new Promise((aDone) => setTimeout(aDone, 5)); }
    else { vMicrophone.stop(); if (vHow === "twice") vMicrophone.stop(); }
    assert.ok(released(vWorld), vHow);
    assert.ok(!vMicrophone.isOpen(), vHow);
  }
});

test("REQ-FN-193 Stop pressed while the Mac still asks for permission lets the microphone go as soon as it is given", async () => {
  let vAnswer;
  const vWorld = browser(() => new Promise((aDone) => { vAnswer = aDone; }));
  const vMicrophone = objSound.openMicrophone(vWorld.page);
  const vStarting = vMicrophone.start();
  vMicrophone.stop();
  vAnswer();
  assert.equal(await vStarting, "closed");
  assert.equal(vWorld.tracks.length, 1);
  assert.ok(released(vWorld));
  assert.equal(await vMicrophone.start(), "closed");
  assert.equal(vWorld.tracks.length, 1);
});

test("REQ-FN-193 a refused, a missing and an unplugged microphone are told apart and leave nothing open", async () => {
  for (const [vName, vSaid] of [["NotAllowedError", "refused"], ["NotFoundError", "missing"]]) {
    const vWorld = browser(async () => { throw Object.assign(new Error("no"), { name: vName }); });
    assert.equal(await objSound.openMicrophone(vWorld.page).start(), vSaid);
    assert.ok(released(vWorld));
  }
  const vWorld = browser();
  await objSound.openMicrophone(vWorld.page).start();
  vWorld.tracks[0].onended();
  assert.deepEqual(vWorld.told, [["OnMicrophoneLost"]]);
  assert.ok(released(vWorld));
});

test("REQ-FN-193 speech is played in order, stop is silent at once, and the end is told once", async () => {
  const vWorld = browser();
  const vSpeaker = objSound.openSpeaker(vWorld.page);
  await vSpeaker.add(new Uint8Array(2400), 24000);
  await vSpeaker.add(new Uint8Array(2400), 24000);
  const [vFirst, vSecond] = vWorld.contexts[0].sources;
  assert.ok(Math.abs(vSecond.at - vFirst.at - 0.05) < 1e-9);
  vSpeaker.finish();
  assert.deepEqual(vWorld.told, []);
  vFirst.onended(); vSecond.onended();
  assert.deepEqual(vWorld.told, [["OnSpoken"]]);
  await vSpeaker.add(new Uint8Array(2400), 24000);
  vSpeaker.stop();
  assert.ok(vWorld.contexts[0].sources[2].stopped);
  assert.equal(vWorld.told.length, 1);
  vSpeaker.close();
  await vSpeaker.add(new Uint8Array(2400), 24000);
  assert.equal(vWorld.contexts[0].sources.length, 3);
});

test("REQ-FN-193 a clip is really played, says where it is, and a player that refuses says so", async () => {
  const vWorld = browser();
  let vAudio, vRefuse = false;
  globalThis.Audio = class { constructor() { vAudio = this; this.calls = new Map(); this.paused = true; } addEventListener(aName, aCall) { this.calls.set(aName, aCall); } async play() { if (vRefuse) throw new Error("no"); this.paused = false; } pause() { this.paused = true; } removeAttribute() { this.src = ""; } load() { } };
  const vClip = objSound.openClip(vWorld.page);
  assert.equal(await vClip.play("data:audio/wav;base64,AA==", 1.5), true);
  assert.equal(vAudio.currentTime, 1.5);
  vAudio.calls.get("timeupdate")();
  assert.deepEqual(vWorld.told, [["OnClipMoved", 1.5, true]]);
  vRefuse = true;
  assert.equal(await vClip.play("data:audio/wav;base64,AA==", 0), false);
  vClip.close();
  assert.ok(vAudio.paused && vAudio.src === "");
});
