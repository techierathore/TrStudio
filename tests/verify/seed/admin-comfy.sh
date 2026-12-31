#!/usr/bin/env bash
# Sample data for the ComfyUI import and debug screen (docs/mockups/admin-comfy.html): one imported
# workflow, sdxl_portrait.api.json, with versions v1 to v3. v3 is a 12-node SDXL portrait graph whose
# FaceDetailer custom node is not installed, its stored mapping is the four params the table draws
# (prompt, seed, steps, ref_image), and it carries a passing sandbox-smoke verdict (known-good). No
# registry model is created. The owner's real ComfyUI (127.0.0.1:8188) is never reached by a test
# (5 Dec 2026): a second argument, the address of a stand-in ComfyUI (tests/verify/seed/fake-comfy.py), is
# connected so the From ComfyUI card shows Connected as its mockup draws; with none it stays Not connected.
# Idempotent. Reads only TF_BASE (default http://localhost:5099).
set -euo pipefail
BASE="${1:-${TF_BASE:-http://localhost:5099}}"
COMFY="${2:-}"
if [ -n "$COMFY" ]; then
  curl -sf -X POST "$BASE/test/seed/admin-comfy" --data-urlencode "comfy=$COMFY" -G -o /dev/null -X POST
else
  curl -sf -X POST "$BASE/test/seed/admin-comfy" -o /dev/null
fi
curl -sf -X POST "$BASE/test/seed/comfy-servers" -o /dev/null
echo "seeded admin-comfy on $BASE"
