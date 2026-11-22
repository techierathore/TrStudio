#!/usr/bin/env bash
# Runs last of the seeds (they run in file-name order): the Gallery seed once more, which moves the sample tiles
# back above anything a later screen's seed (Library, Video studio, Voice studio …) added, so the grid opens as
# docs/mockups/gallery.html draws it. Idempotent: it adds nothing new. Reads only TF_BASE (default http://localhost:5099).
set -euo pipefail
BASE="${1:-${TF_BASE:-http://localhost:5099}}"
bash "$(dirname "$0")/gallery.sh" "$BASE"
