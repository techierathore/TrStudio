#!/usr/bin/env bash
# Sample data for Episodes (docs/mockups/episodes.html): one part being made (call 1 done, call 2 being made)
# and one finished part whose video plays on the screen. Idempotent. Reads only TF_BASE (default http://localhost:5099).
set -euo pipefail
BASE="${1:-${TF_BASE:-http://localhost:5099}}"
# The paid video model the mockup draws is offered only with Venice connected (a fake key, kept masked).
curl -sf -X POST "$BASE/test/seed/admin-registry" -o /dev/null
curl -sf -X POST "$BASE/test/seed/episodes" -o /dev/null
curl -sf -X POST "$BASE/test/seed/comfy-servers" -o /dev/null
echo "seeded episodes on $BASE"
