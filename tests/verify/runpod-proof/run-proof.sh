#!/usr/bin/env bash
# The RunPod proof (BRD-321 to BRD-326), run only through the app's own code: every RunPod call is made by TrStudio itself
# (TrStudio.app --runpod-proof, --runpod-stop, --runpod-account). This script talks to nothing; it copies the proof's files
# where the sandboxed Debug app may read them, runs the proof, and ALWAYS ends with the app's stop and account check.
# Usage: bash tests/verify/runpod-proof/run-proof.sh <path to the Debug TrStudio executable> <test library name> [<money limit in USD, default 5>]
set -u
APP="$1"; LIB="$2"; MAXUSD="${3:-5}"
ROOT="$(cd "$(dirname "$0")/../../.." && pwd)"
FILES="$ROOT/tests/.artifacts/test-libraries/runpod-proof-files"
mkdir -p "$FILES" && cp "$ROOT"/tests/verify/runpod-proof/*.json "$FILES"/
"$APP" --library "$LIB" --runpod-proof "$FILES" \
  --port-address "https://{pod}-{port}.proxy.runpod.net" \
  --cards "NVIDIA RTX A5000,NVIDIA RTX A4500,NVIDIA GeForce RTX 3090,NVIDIA GeForce RTX 4090,NVIDIA RTX A6000" \
  --image "runpod/comfyui:4.0.0-comfyuiv0.45.0-cuda12.8" --max-usd "$MAXUSD"
CODE=$?
echo "proof exit $CODE"
# Always, even after a failure: the app stops what it started and reads the account.
"$APP" --library "$LIB" --runpod-stop
"$APP" --library "$LIB" --runpod-account
exit $CODE
