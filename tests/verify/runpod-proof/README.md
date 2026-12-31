# RunPod proof (BRD-321 to BRD-326)

Files the app's own `--runpod-proof` command reads (src/TrStudio.InProcess/RunPodCommandHost.cs). Nothing here talks to RunPod.

- `models.json`: the models put onto the RunPod computer through TrStudio's installer (folder, file, download address).
- `picture.json`: one picture (512 x 512) in ComfyUI's API format.
- `video.json`: one short clip (33 frames at 16 a second, 480 x 320) in ComfyUI's API format.
