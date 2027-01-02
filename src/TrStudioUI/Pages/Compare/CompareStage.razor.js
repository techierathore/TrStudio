/* REQ-UI-217, REQ-FN-065: two results moved as one. Pictures share one zoom and one middle; clips share one clock, one play button and
   one soundtrack. The presses are handled here, in the press itself, because a web view starts sound only from a real press. */
const stages = new WeakMap();
const near = 0.12;

export function attach(stage) {
  if (!stage || stages.has(stage)) return;
  const state = { sound: "A", zoom: 1, x: 50, y: 50, playing: false, frame: 0, off: new AbortController() };
  stages.set(stage, state);
  const on = (type, run, capture) => stage.addEventListener(type, run, { signal: state.off.signal, capture: !!capture });
  on("click", (event) => {
    const button = event.target.closest("[data-cmp-act]");
    if (button && stage.contains(button)) act(stage, state, button.dataset.cmpAct, button.dataset.cmpValue);
  });
  on("input", (event) => {
    if (event.target.matches("[data-cmp-seek]")) seek(stage, state, Number(event.target.value));
    if (event.target.matches("[data-cmp-zoom]")) zoom(stage, state, Number(event.target.value));
  });
  // Media events do not bubble, so they are caught on the way down; a clip that arrives later joins at the shared time.
  on("loadedmetadata", (event) => {
    if (!event.target.matches("video[data-cmp-clip]")) return;
    hush(stage, state);
    event.target.currentTime = Math.min(clock(stage), event.target.duration || 0);
    show(stage, state);
  }, true);
  on("ended", () => { if (clips(stage).every((clip) => clip.ended || clip.paused)) stop(stage, state); }, true);
  on("seeked", () => show(stage, state), true);
  on("pointerdown", (event) => drag(stage, state, event));
  hush(stage, state);
  zoom(stage, state, 1);
  show(stage, state);
}

export function detach(stage) {
  const state = stages.get(stage);
  if (!state) return;
  cancelAnimationFrame(state.frame);
  state.off.abort();
  stages.delete(stage);
}

const clips = (stage) => [...stage.querySelectorAll("video[data-cmp-clip]")].filter((clip) => clip.readyState > 0);
const lengthOf = (clip) => (Number.isFinite(clip.duration) ? clip.duration : 0);
const leader = (stage) => clips(stage).sort((one, two) => lengthOf(two) - lengthOf(one))[0];
const clock = (stage) => leader(stage)?.currentTime ?? 0;

function act(stage, state, name, value) {
  if (name === "play") state.playing ? stop(stage, state) : play(stage, state);
  if (name === "replay") { seek(stage, state, 0); play(stage, state); }
  if (name === "sound") { state.sound = value; hush(stage, state); }
  if (name === "zoom") zoom(stage, state, value === "fit" ? 1 : state.zoom * (value === "in" ? 1.5 : 1 / 1.5));
  if (name === "move") move(stage, state, { left: [-10, 0], right: [10, 0], up: [0, -10], down: [0, 10] }[value]);
}

async function play(stage, state) {
  const all = clips(stage);
  if (!all.length) return;
  const lead = leader(stage);
  if (lead.currentTime >= lengthOf(lead) - 0.05) seek(stage, state, 0);
  hush(stage, state);
  state.playing = true;
  show(stage, state);
  const begin = () => Promise.all(all.filter((clip) => lead.currentTime < lengthOf(clip) - 0.02).map((clip) => clip.play()));
  try {
    await begin();
  } catch {
    // The web view refused sound: the clips still play together, and the sound buttons say that it is off.
    state.sound = "off";
    hush(stage, state);
    try { await begin(); } catch { return stop(stage, state); }
  }
  follow(stage, state);
}

function stop(stage, state) {
  state.playing = false;
  cancelAnimationFrame(state.frame);
  clips(stage).forEach((clip) => clip.pause());
  show(stage, state);
}

function follow(stage, state) {
  cancelAnimationFrame(state.frame);
  const step = () => {
    if (!state.playing) return;
    const now = clock(stage);
    for (const clip of clips(stage)) {
      if (!clip.ended && !clip.seeking && now < lengthOf(clip) && Math.abs(clip.currentTime - now) > near) clip.currentTime = now;
    }
    show(stage, state);
    state.frame = requestAnimationFrame(step);
  };
  state.frame = requestAnimationFrame(step);
}

function seek(stage, state, seconds) {
  for (const clip of clips(stage)) clip.currentTime = Math.min(seconds, Math.max(0, lengthOf(clip) - 0.001));
  if (state.playing) clips(stage).forEach((clip) => { if (clip.paused && seconds < lengthOf(clip)) clip.play().catch(() => {}); });
  show(stage, state, seconds);
}

function hush(stage, state) {
  stage.querySelectorAll("video[data-cmp-clip]").forEach((clip) => { clip.muted = clip.dataset.cmpClip !== state.sound; });
  stage.querySelectorAll('[data-cmp-act="sound"]').forEach((button) => button.setAttribute("aria-pressed", String(button.dataset.cmpValue === state.sound)));
}

function zoom(stage, state, value) {
  state.zoom = Math.min(8, Math.max(1, value));
  if (state.zoom === 1) { state.x = 50; state.y = 50; }
  place(stage, state);
}

function move(stage, state, by) {
  state.x = Math.min(100, Math.max(0, state.x + by[0]));
  state.y = Math.min(100, Math.max(0, state.y + by[1]));
  place(stage, state);
}

function place(stage, state) {
  stage.style.setProperty("--cmp-zoom", state.zoom);
  stage.style.setProperty("--cmp-x", `${state.x}%`);
  stage.style.setProperty("--cmp-y", `${state.y}%`);
  const slider = stage.querySelector("[data-cmp-zoom]");
  if (slider) slider.value = state.zoom;
  const text = stage.querySelector("[data-cmp-zoom-text]");
  if (text) text.textContent = `${Math.round(state.zoom * 100)}%`;
}

function drag(stage, state, event) {
  const frame = event.target.closest("[data-cmp-picture]");
  if (!frame || state.zoom === 1) return;
  event.preventDefault();
  const box = frame.getBoundingClientRect();
  const from = { left: event.clientX, top: event.clientY, x: state.x, y: state.y };
  const over = new AbortController();
  window.addEventListener("pointermove", (now) => {
    state.x = from.x;
    state.y = from.y;
    move(stage, state, [((from.left - now.clientX) / (box.width * (state.zoom - 1))) * 100, ((from.top - now.clientY) / (box.height * (state.zoom - 1))) * 100]);
  }, { signal: over.signal });
  for (const end of ["pointerup", "pointercancel"]) window.addEventListener(end, () => over.abort(), { signal: over.signal });
}

function show(stage, state, at) {
  const longest = Math.max(0, ...clips(stage).map(lengthOf));
  const now = at ?? clock(stage);
  const slider = stage.querySelector("[data-cmp-seek]");
  if (slider) {
    slider.max = longest;
    slider.disabled = longest === 0;
    if (document.activeElement !== slider || state.playing) slider.value = now;
  }
  const text = stage.querySelector("[data-cmp-time]");
  if (text) text.textContent = `${now.toFixed(1)} of ${longest.toFixed(1)} s`;
  const button = stage.querySelector('[data-cmp-act="play"]');
  if (button) {
    button.disabled = longest === 0;
    button.textContent = state.playing ? "Pause both" : "Play both";
  }
  const again = stage.querySelector('[data-cmp-act="replay"]');
  if (again) again.disabled = longest === 0;
}
