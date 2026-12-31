#!/usr/bin/env bash
# Cartoon reels (docs/mockups/cartoon-reels.html). The mockup marks its making and ready boxes as other states, so the mockup
# comparison is made on the screen as it first opens, with no cartoon: without a second word this adds nothing.
# `bash tests/verify/seed/cartoon-reels.sh <address> ready` adds one made-up cartoon with its scenes, its film and the box that makes
# one scene again, to look at those states in light and dark mode. Idempotent. Reads only TF_BASE (default http://localhost:5099).
set -euo pipefail
BASE="${1:-${TF_BASE:-http://localhost:5099}}"
if [ "${2:-}" = "ready" ]; then
  curl -sf -X POST "$BASE/test/seed/cartoon-reels?userId=4242" -o /dev/null
  echo "seeded cartoon-reels on $BASE"
else
  echo "cartoon-reels: compared as it first opens, nothing added"
fi
