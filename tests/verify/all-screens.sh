#!/usr/bin/env bash
# Every screen of the app (all 22 mockups, not one phase's list) on the test host: seeds each screen's
# sample data, signs in through the test host's stand-in AppManager (any email is Admin
# user 4242; no real account or password) and runs tf-verify-screens.sh over them all.
# Owner run of 21 Nov 2026, point 6: verify on every screen, because the type floor touches them all.
#   bash tests/verify/all-screens.sh [base-url]        default http://localhost:5099
set -euo pipefail
cd "$(dirname "$0")/../.."
BASE="${1:-http://localhost:5099}"
OUT=tests/.artifacts/verify
mkdir -p "$OUT"

python3 - "$OUT/list-all.json" <<'PY'
import json, sys
screens = [
    ("Login", "/login", "login"), ("Register", "/register", "register"),
    ("Forgot password", "/forgot-password", "forgot-password"), ("Setup required", "/setup-required", "setup-required"),
    ("Avatar studio", "/avatar", "avatar-studio"), ("Character library", "/avatar/characters", "character-library"),
    ("Image studio", "/image", "image-studio"), ("Voice studio", "/voice", "voice-studio"),
    ("Video studio", "/video", "video-studio"), ("Prompt studio", "/prompt-studio", "prompt-studio"),
    ("Gallery", "/gallery", "gallery"), ("Projects", "/projects", "projects"), ("Comparison", "/compare", "compare"),
    ("Library", "/library", "library"), ("Account", "/account", "account"),
    ("Admin hardware", "/admin/setup/hardware", "admin-hardware"), ("Admin ops", "/admin/ops", "admin-ops"),
    ("Admin sources", "/admin/sources", "admin-sources"), ("Admin models", "/admin/models", "admin-models"),
    ("Admin registry", "/admin/registry", "admin-registry"), ("Admin comfy", "/admin/comfy/import", "admin-comfy"),
    ("Admin policy", "/admin/policy", "admin-policy"),
    ("Admin provider", "/admin/registry/provider/venice", "admin-provider"),
    ("Compare pictures", "/compare/pictures", "compare-pictures"), ("Compare video", "/compare/video", "compare-video"),
]
out = {"app": "TrStudio", "screens": [
    {"name": n, "route": r, "mockup": f"docs/mockups/{m}.html", "key": m, "rows": [], "nav": []} for n, r, m in screens]}
json.dump(out, open(sys.argv[1], "w"), indent=1)
PY

curl -sf -X POST "$BASE/test/sign-in-mode?mode=fake" -o /dev/null
for s in tests/verify/seed/*.sh; do bash "$s" "$BASE" >/dev/null 2>&1 || echo "seed $(basename "$s") failed"; done

# The stand-in AppManager (mode fake) signs any email in as Admin user 4242; no real account is used.
USER_EMAIL="verify-owner@trstudio.test"
bash .tfcore/utils/tf-verify-screens.sh --list "$OUT/list-all.json" --base "$BASE" \
  --login-path /login --user "$USER_EMAIL" --password "fake-mode-any-password" "${@:2}"
