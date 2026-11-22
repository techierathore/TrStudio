#!/usr/bin/env bash
# One verify pass (verify-phase.md steps 1, 3 to 7) for one scope and one phase of TrStudio, on the test
# host at port 5099. Sign-in for the screen tools goes through the test host's stand-in AppManager (any
# email is Admin user 4242; no real account or password is used or printed).
#   bash tests/verify/verify-pass.sh <ui|functional|all> <phase> <started-ISO> [extra-results.json …]
# extra-results: a paid live run's results (tf-verify-tests.sh --filter …), merged in after the browser tests
set -uo pipefail
cd "$(dirname "$0")/../.."
SCOPE="$1"; PHASE="$2"; STARTED="$3"; shift 3; EXTRA=("$@")
BASE=http://localhost:5099
U=.tfcore/utils

bash $U/tf-verify-list.sh TrStudio "$SCOPE" --phase "$PHASE" > "tests/.artifacts/verify/list-$SCOPE-p$PHASE.txt" 2>&1
bash $U/tf-verify-boot.sh stop --port 5099 >/dev/null 2>&1 || true
bash $U/tf-verify-boot.sh start --head web --project tests/TrStudio.TestHost/TrStudio.TestHost.csproj --port 5099 | tail -1
curl -sf -X POST "$BASE/test/sign-in-mode?mode=fake" -o /dev/null

bash $U/tf-verify-tests.sh --base "$BASE" --no-unit | tail -3 || true
bash $U/tf-verify-tests.sh --merge tests/.artifacts/verify/tests-unit.json tests/.artifacts/verify/tests.json | tail -1
for x in ${EXTRA[@]+"${EXTRA[@]}"}; do bash $U/tf-verify-tests.sh --merge tests/.artifacts/verify/tests.json "$x" | tail -1; done

# the browser tests leave their own rows behind (other models, extra assets): the screen and mockup
# checks run on a freshly booted host (a new, empty test library), seeded screen by screen
bash $U/tf-verify-boot.sh stop --port 5099 >/dev/null 2>&1 || true
bash $U/tf-verify-boot.sh start --head web --project tests/TrStudio.TestHost/TrStudio.TestHost.csproj --port 5099 | tail -1
# put the stand-in sign-in in the mode the screen tools use
fake() { curl -sf -X POST "$BASE/test/sign-in-mode?mode=fake" -o /dev/null; }
LOGIN=(--login-path /login --user verify-owner@trstudio.test --password fake-mode-any-password)
fake
bash $U/tf-verify-screens.sh --list tests/.artifacts/verify/list.json --base "$BASE" "${LOGIN[@]}" | tail -1 || true

ROUTES="$(python3 -c "import json;print(','.join(s['route'] for s in json.load(open('tests/.artifacts/verify/list.json'))['screens']))")"
bash $U/tf-assets.sh --base "$BASE" --paths "$ROUTES" --json-out tests/.artifacts/verify/assets.json | tail -1 || true

SCREENS=()
while IFS= read -r line; do SCREENS+=(--screen "$line"); done < <(python3 -c "
import json, os
for s in json.load(open('tests/.artifacts/verify/list.json'))['screens']:
    m = os.path.basename(s.get('mockup') or '').removesuffix('.html')
    if m: print(f\"{m}={s['route']}\")")
fake
bash $U/tf-mockup-parity.sh --base "$BASE" "${SCREENS[@]}" "${LOGIN[@]}" --json-out tests/.artifacts/verify/parity.json | tail -2 || true

bash $U/tf-verify-verdict.sh TrStudio --apply --started "$STARTED" | tail -25
bash $U/tf-verify-emit.sh TrStudio --started "$STARTED" | tail -2
cp tests/.artifacts/verify/parity.json "tests/.artifacts/verify/parity-$SCOPE-p$PHASE.json"
cp docs/.last-verify.json "tests/.artifacts/verify/last-verify-$SCOPE-p$PHASE.json" 2>/dev/null || true
