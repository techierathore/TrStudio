#!/usr/bin/env bash
# Chooses which TechieRag TrStudio builds with (ADR-079, BRD-373), and says which is in use.
#
#   bash tools/techierag-source.sh             says which TechieRag the next build takes
#   bash tools/techierag-source.sh local       puts the switch file there: the newest local packages of ../TechieRag
#   bash tools/techierag-source.sh published   takes the switch file away: the published packages, as before
#   bash tools/techierag-source.sh --version   prints the local version the build takes (used by Directory.Build.targets)
#
# The switch is the git-ignored file techierag-local.switch in the TrStudio folder; Directory.Build.props reads it.
# "local" also makes sure the pre-commit check (tools/techierag-commit-check.sh) is in this copy's pre-commit hook,
# so a local version can never be committed. Nothing in ../TechieRag is written.
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
SWITCH="$ROOT/techierag-local.switch"
FEED="$(cd "$ROOT/.." && pwd)/TechieRag/nupkg/local"
PUBLISHED="$(sed -n 's:.*<TechieRagPublishedVersion>\(.*\)</TechieRagPublishedVersion>.*:\1:p' "$ROOT/Directory.Build.props" | head -1)"

local_version() {
  # The rule the build uses too (Directory.Build.targets asks --version): the newest version in the local folder whose
  # TechieRag and TechieRag.Media packages are both there. TechieRag's counter (last-local-number.txt) names the last
  # number reserved, and a pack that failed or stopped reserves one without making packages, so the files decide.
  local f v
  [[ -d "$FEED" ]] || return 1
  for f in "$FEED"/TechieRag.[0-9]*-local.*.nupkg; do
    [[ -f "$f" ]] || continue
    v="${f##*/TechieRag.}"; v="${v%.nupkg}"
    [[ "$v" =~ ^[0-9]+\.[0-9]+\.[0-9]+-local\.[0-9]+$ ]] || continue
    [[ -f "$FEED/TechieRag.Media.$v.nupkg" ]] && echo "$v"
  done | sort -V | tail -1
}

install_guard() {
  # Adds one line to this copy's pre-commit hook, once; the hook's own lines stay as they are.
  local hooks="$ROOT/.git/hooks" line='[ ! -f tools/techierag-commit-check.sh ] || bash tools/techierag-commit-check.sh || exit 1   # TrStudio ADR-079: no local TechieRag in a commit'
  [[ -d "$hooks" ]] || return 0
  if [[ ! -f "$hooks/pre-commit" ]]; then
    printf '#!/usr/bin/env bash\n%s\n' "$line" > "$hooks/pre-commit"; chmod +x "$hooks/pre-commit"
    echo "Pre-commit check added: .git/hooks/pre-commit"
  elif ! grep -q 'techierag-commit-check.sh' "$hooks/pre-commit"; then
    { head -1 "$hooks/pre-commit"; echo "$line"; tail -n +2 "$hooks/pre-commit"; } > "$hooks/pre-commit.new"
    chmod +x "$hooks/pre-commit.new"; mv "$hooks/pre-commit.new" "$hooks/pre-commit"
    echo "Pre-commit check added to .git/hooks/pre-commit"
  fi
}

say() {
  if [[ -f "$SWITCH" ]]; then
    local v; v="$(local_version || true)"
    if [[ -z "$v" ]]; then
      echo "TechieRag in use: none found (local switch is there, but $FEED has no local version). Run: bash tools/techierag-source.sh published"
      return 1
    fi
    echo "TechieRag in use: $v (local, from $FEED)"
  else
    echo "TechieRag in use: $PUBLISHED (published)"
  fi
}

case "${1:-}" in
  "") say ;;
  --version)
    # For the build: the local version only, or exit 1 when there is none.
    v="$(local_version || true)"; [[ -n "$v" ]] || exit 1; echo "$v" ;;
  local)
    v="$(local_version || true)"
    if [[ -z "$v" ]]; then
      echo "NOT CHANGED: no local TechieRag packages in $FEED. Make them in TechieRag first."; exit 1
    fi
    printf 'local\n' > "$SWITCH"
    install_guard
    say ;;
  published)
    rm -f "$SWITCH"
    say ;;
  *) echo "Usage: bash tools/techierag-source.sh [local|published]"; exit 2 ;;
esac
