# One-time: reference clips (distinct Hindi text, ~8 s each) from Indic Parler-TTS, used by Chatterbox as voice references.
import os, sys, torch, soundfile as sf
sys.path.insert(0, os.path.dirname(__file__))
from parler_tts import ParlerTTSForConditionalGeneration
from transformers import AutoTokenizer
REPO = os.environ.get("LV_PARLER_REPO", "RXD03/indic-parler-tts")
out = sys.argv[1]; os.makedirs(out, exist_ok=True)
R = {
 "meera": ("Divya's voice is warm and soft, a young woman speaking at a moderate pace, with very clear audio and almost no background noise.",
           "बाबा, मैं आज सुबह ही पहुँची हूँ। रास्ते में बहुत भीड़ थी, लेकिन अब सब ठीक है।"),
 "ravi": ("Rohit's voice is low and gravelly, an older man speaking slowly and gently, with very clear audio and almost no background noise.",
          "बेटी, चाय पी लो। यह दुकान बरसों से यहीं है, और हर शाम मैं यहीं बैठता हूँ।"),
}
m = ParlerTTSForConditionalGeneration.from_pretrained(REPO).to("mps")
tok = AutoTokenizer.from_pretrained(REPO); dtok = AutoTokenizer.from_pretrained(m.config.text_encoder._name_or_path)
for k, (d, t) in R.items():
    torch.manual_seed(1234)
    di = dtok(d, return_tensors="pt").to("mps"); pi = tok(t, return_tensors="pt").to("mps")
    g = m.generate(input_ids=di.input_ids, attention_mask=di.attention_mask, prompt_input_ids=pi.input_ids, prompt_attention_mask=pi.attention_mask)
    a = g.cpu().float().numpy().squeeze(); sf.write(f"{out}/ref_{k}.wav", a, m.config.sampling_rate); print(k, len(a)/m.config.sampling_rate)
