import json, sys, time, resource, os
import torch, soundfile as sf
from chatterbox.mtl_tts import ChatterboxMultilingualTTS
out = sys.argv[1]; dev = sys.argv[2] if len(sys.argv) > 2 else "mps"
lines = json.load(open(os.path.join(os.path.dirname(__file__), "lines.json")))
t0 = time.time()
m = ChatterboxMultilingualTTS.from_pretrained(device=dev)
print("load s", round(time.time() - t0, 1), flush=True)
res = []
for l in lines:
    torch.manual_seed(1234)
    t = time.time()
    try:
        w = m.generate(l["text"], language_id="hi", audio_prompt_path=f"{out}/refs/ref_{l['voice']}.wav")
        a = w.squeeze().cpu().numpy(); sec = time.time() - t
        fn = f"{out}/chatterbox_{l['id']}_{l['voice']}.wav"; sf.write(fn, a, m.sr)
        res.append({"id": l["id"], "file": fn, "gen_s": round(sec, 2), "audio_s": round(len(a) / m.sr, 2)})
    except Exception as e:
        import traceback; traceback.print_exc()
        res.append({"id": l["id"], "error": repr(e)})
    print(res[-1], flush=True)
res.append({"peak_rss_mb": round(resource.getrusage(resource.RUSAGE_SELF).ru_maxrss / 1e6)})
json.dump(res, open(f"{out}/chatterbox_run.json", "w"), indent=1); print(res[-1])
