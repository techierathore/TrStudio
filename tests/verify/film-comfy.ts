import * as http from 'http';
import * as fs from 'fs';
import { execFileSync } from 'child_process';

// The stand-in ComfyUI for film shots (Cartoon reels and Episodes), on a free port of this computer. It records every workflow and
// answers with a made-up picture, clip or tune. It refuses a workflow that names a picture or sound it was never given.

export type Graph = Record<string, { class_type: string; inputs: any }>;

export const of = (g: Graph, type: string) => Object.values(g).filter((n) => n.class_type === type).map((n) => n.inputs);
export const words = (g: Graph) => of(g, 'CLIPTextEncode').map((i) => i.text).filter(Boolean) as string[];
export const address = (s: http.Server) => `http://127.0.0.1:${(s.address() as any).port}`;
export const listen = (s: http.Server) => new Promise<void>((ok) => s.listen(0, '127.0.0.1', () => ok()));
const raw = (req: http.IncomingMessage) => new Promise<Buffer>((ok) => { const c: Buffer[] = []; req.on('data', (d) => c.push(d)); req.on('end', () => ok(Buffer.concat(c))); });
export const read = async (req: http.IncomingMessage) => JSON.parse((await raw(req)).toString('utf8') || '{}');

// Every line gets a tone of its own, so the sound in a workflow tells which words it says.
export const tone = (said: string) => { const f = 200 + [...said].reduce((n, c) => n + c.charCodeAt(0), 0) / 10; return Buffer.from(Int16Array.from({ length: 48000 }, (_, i) => 8000 * Math.sin((i * 2 * Math.PI * f) / 16000)).buffer); };
export function wav(pcm: Buffer) {
  const h = Buffer.alloc(44);
  h.write('RIFF'); h.writeUInt32LE(36 + pcm.length, 4); h.write('WAVEfmt ', 8); h.writeUInt32LE(16, 16); h.writeUInt16LE(1, 20); h.writeUInt16LE(1, 22);
  h.writeUInt32LE(16000, 24); h.writeUInt32LE(32000, 28); h.writeUInt16LE(2, 32); h.writeUInt16LE(16, 34); h.write('data', 36); h.writeUInt32LE(pcm.length, 40);
  return Buffer.concat([h, pcm]);
}

/** Points the film's ComfyUI, the voice and the speech check at a spec's own stand-ins and every other address at nothing; gives back what was set before. */
export async function pointAt(request: any, comfy: http.Server, voice?: http.Server, speech?: http.Server): Promise<Record<string, string>> {
  const before: Record<string, string> = await (await request.post('/test/addresses/snapshot')).json();
  if (!before['Film:Writer']?.includes('/test/film-fixture')) throw new Error('the film must be written by the test host\'s stand-in writer');
  const nothing = 'http://127.0.0.1:9/';
  const set = Object.fromEntries(Object.keys(before).map((key) => [key, key === 'Film:Writer' ? before[key] : key === 'Film:Comfy' ? address(comfy)
    : /SpeechCheck/i.test(key) && speech ? address(speech) : /LocalVoice/i.test(key) && voice ? address(voice) : nothing]));
  if (!('Film:Comfy' in set)) throw new Error('the film\'s ComfyUI address cannot be set');
  if (!(await request.post('/test/addresses/restore', { data: set })).ok()) throw new Error('the stand-in addresses were not taken');
  return before;
}

/** `frame` is the picture every small frame of a silent shot shows; `tune` is only needed once `music` is on. */
export function filmComfy(give: { clip: string; frame: string; tune?: string }) {
  const shots: Graph[] = []; // the workflow of every shot asked for
  const tunes: Graph[] = [];
  const uploads = new Map<string, Buffer>();
  const drawn: { png: Buffer; words: string }[] = []; // every sheet picture made, with what it was asked to show
  const made = new Map<string, { ready: number; outputs: any }>();
  const files = new Map<string, Buffer>(); // what /view gives
  const loaded = (g: Graph, node: string) => uploads.get(g[node].inputs.image ?? g[node].inputs.audio)!;

  function objectInfo() {
    const has = (input: string, ...names: string[]) => ({ input: { required: { [input]: [names.filter((n) => !film.lacks.includes(n))] } } });
    const all: Record<string, any> = {
      UNETLoader: has('unet_name', 'klein4b-distilled.safetensors'), VAELoader: has('vae_name', 'flux2-vae.safetensors'),
      CLIPLoader: has('clip_name', 'qwen_3_4b.safetensors', 't5xxl_fp16.safetensors'),
      CheckpointLoaderSimple: has('ckpt_name', 'ltxv-2b-0.9.8-distilled.safetensors', ...(film.music ? ['ace_step_1.5_turbo_aio.safetensors'] : [])),
      TalkingheadLoadAvatar: {}, TalkingheadSpeak: {}, ...(film.music ? { 'TextEncodeAceStepAudio1.5': {}, 'EmptyAceStep1.5LatentAudio': {} } : {}),
    };
    return Object.fromEntries(Object.entries(all).filter(([node]) => !film.lacks.includes(node)));
  }

  // A shot takes three seconds and gives a clip, and the small frames of a silent one; a sheet picture and a tune are there at once.
  function run(g: Graph) {
    const id = `job-${++film.jobs}`;
    const keep = (name: string, bytes: Buffer, type = 'temp') => { files.set(name, bytes); return { filename: name, subfolder: '', type }; };
    if (of(g, 'SaveVideo').length) {
      shots.push(g);
      const frames = of(g, 'EmptyLTXVLatentVideo').reduce((n, i) => n + i.length - 1, 1);
      const small = g.watch ? Array.from({ length: frames }, (_, i) => keep(`${id}-${i}.png`, fs.readFileSync(give.frame))) : [];
      made.set(id, { ready: Date.now() + 3000, outputs: { watch: { images: small }, save: { images: [keep(`${id}.mp4`, fs.readFileSync(give.clip), 'output')], animated: [true] } } });
    } else if (of(g, 'SaveAudioMP3').length) {
      tunes.push(g);
      made.set(id, { ready: 0, outputs: { save: { audio: [keep(`${id}.mp3`, fs.readFileSync(give.tune!), 'output')] } } });
    } else {
      const color = ((film.jobs * 2654435) % 0xffffff).toString(16).padStart(6, '0');
      const png = execFileSync('ffmpeg', ['-v', 'error', '-f', 'lavfi', '-i', `color=c=0x${color}:s=64x80`, '-frames:v', '1', '-f', 'image2pipe', '-c:v', 'png', '-']);
      drawn.push({ png, words: words(g).join(' ') });
      made.set(id, { ready: 0, outputs: { save: { images: [keep(`${id}.png`, png)] } } });
    }
    return id;
  }

  const server = http.createServer(async (req, res) => {
    const url = new URL(req.url!, 'http://x');
    const json = (o: unknown, status = 200) => { res.statusCode = status; res.setHeader('content-type', 'application/json'); res.end(JSON.stringify(o)); };
    if (url.pathname === '/object_info') return json(objectInfo());
    if (url.pathname === '/system_stats') return json({ system: { ram_total: 64e9, ram_free: 40e9 }, devices: [] });
    if (url.pathname === '/queue') return json({ queue_running: [], queue_pending: [] });
    if (url.pathname === '/free') return json({});
    if (url.pathname === '/upload/image') {
      const body = await raw(req);
      const start = body.indexOf('\r\n\r\n') + 4;
      const end = body.indexOf(Buffer.concat([Buffer.from('\r\n'), body.subarray(0, body.indexOf('\r\n'))]), start);
      const name = /filename="?([^";\r\n]+)/.exec(body.subarray(0, start).toString('latin1'))![1];
      uploads.set(name, body.subarray(start, end));
      return json({ name, subfolder: '', type: 'input' });
    }
    if (url.pathname === '/prompt') {
      const g = (await read(req)).prompt as Graph;
      const missing = [...of(g, 'LoadImage').map((i) => i.image), ...of(g, 'LoadAudio').map((i) => i.audio)].filter((f) => !uploads.has(f));
      return missing.length ? json({ error: { message: `no such input: ${missing}` } }, 400) : json({ prompt_id: run(g) });
    }
    if (url.pathname.startsWith('/history/')) {
      const id = url.pathname.split('/')[2], job = made.get(id);
      return json(job && job.ready <= Date.now() ? { [id]: { status: { status_str: 'success', completed: true, messages: [] }, outputs: job.outputs } } : {});
    }
    const bytes = url.pathname === '/view' ? files.get(url.searchParams.get('filename')!) : undefined;
    res.statusCode = bytes ? 200 : 404; res.end(bytes);
  });

  const film = {
    server, shots, tunes, loaded, jobs: 0,
    music: false, // whether ComfyUI has the tune model
    lacks: [] as string[], // the model files and nodes this ComfyUI does not have
    pictures: (g: Graph) => Object.keys(g).filter((id) => /^picture\d+$/.test(id)).map((id) => loaded(g, id)),
    asked: (png: Buffer) => drawn.find((d) => d.png.equals(png))?.words ?? 'not a picture ComfyUI made',
  };
  return film;
}
