#!/usr/bin/env bash
# Sample data for Compare video (docs/mockups/compare-video.html): four connected video models and one comparison
# of the test user whose three clips are made but not yet rated (the screen opens it on load).
# Idempotent. Reads only TF_BASE (default http://localhost:5099).
set -euo pipefail
BASE="${1:-${TF_BASE:-http://localhost:5099}}"
curl -sf -X POST "$BASE/test/seed/compare-video" -o /dev/null
echo "seeded compare-video on $BASE"
