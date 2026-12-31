import json, sys, time, resource, os
import torch, soundfile as sf
from parler_tts import ParlerTTSForConditionalGeneration
from transformers import AutoTokenizer
REPO = os.environ.get("LV_PARLER_REPO", "RXD03/indic-parler-tts")
out = sys.argv[1]; dev = sys.argv[2] if len(sys.argv) > 2 else "mps"
lines = json.load(open(os.path.join(os.path.dirname(__file__), "lines.json")))
DESC = {
 "meera": "Divya's voice is warm and soft, a young woman speaking at a moderate pace, with very clear audio and almost no background noise.",
 "ravi": "Rohit's voice is low and gravelly, an older man speaking slowly and gently, with very clear audio and almost no background noise.",
}
t0 = time.time()
m = ParlerTTSForConditionalGeneration.from_pretrained(REPO).to(dev)
tok = AutoTokenizer.from_pretrained(REPO)
dtok = AutoTokenizer.from_pretrained(m.config.text_encoder._name_or_path)
print("load s", round(time.time() - t0, 1), flush=True)
res = []
for l in lines:
    torch.manual_seed(1234)
    d = dtok(DESC[l["voice"]], return_tensors="pt").to(dev)
    p = tok(l["text"], return_tensors="pt").to(dev)
    t = time.time()
    try:
        g = m.generate(input_ids=d.input_ids, attention_mask=d.attention_mask,
                       prompt_input_ids=p.input_ids, prompt_attention_mask=p.attention_mask)
        a = g.cpu().float().numpy().squeeze()
        sec = time.time() - t
        fn = f"{out}/parler_{l['id']}_{l['voice']}.wav"
        sf.write(fn, a, m.config.sampling_rate)
        res.append({"id": l["id"], "file": fn, "gen_s": round(sec, 2), "audio_s": round(len(a) / m.config.sampling_rate, 2)})
    except Exception as e:
        res.append({"id": l["id"], "error": repr(e)})
    print(res[-1], flush=True)
res.append({"peak_rss_mb": round(resource.getrusage(resource.RUSAGE_SELF).ru_maxrss / 1e6)})
json.dump(res, open(f"{out}/parler_run.json", "w"), indent=1)
print(res[-1])
