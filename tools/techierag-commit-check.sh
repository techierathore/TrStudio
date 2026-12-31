#!/usr/bin/env bash
# The pre-commit check of ADR-079, BRD-373: a local TechieRag version can never reach git.
# Refuses the commit when the staged files carry the switch file techierag-local.switch, a build's stamp
# (techierag-bundled.txt, techierag-version.txt), or a build file
# (*.props, *.targets, *.csproj, *.slnx, packages.lock.json, nuget.config*, *.yml/*.yaml) names a TechieRag version made
# on this Mac (x.y.z-local.N). Reads only the staged text. Put in the hook by: bash tools/techierag-source.sh local
set -uo pipefail
bad=0
while IFS= read -r f; do
  [[ -n "$f" ]] || continue
  case "$f" in
    techierag-local.switch|*/techierag-local.switch)
      echo "COMMIT REFUSED: $f is the local TechieRag switch; it stays on this Mac (git rm --cached $f)."; bad=1; continue ;;
    techierag-bundled.txt|*/techierag-bundled.txt|techierag-version.txt|*/techierag-version.txt)
      echo "COMMIT REFUSED: $f is what a build wrote about its TechieRag; it stays out of git (git rm --cached $f)."; bad=1; continue ;;
    *.props|*.targets|*.csproj|*.slnx|*packages.lock.json|*nuget.config*|*.yml|*.yaml) ;;
    *) continue ;;
  esac
  hits="$(git show ":$f" 2>/dev/null | grep -nE '[0-9]+\.[0-9]+\.[0-9]+-local\.[0-9]+' || true)"
  if [[ -n "$hits" ]]; then
    echo "COMMIT REFUSED: $f names a local TechieRag version:"
    printf '%s\n' "$hits" | sed 's/^/    /'
    bad=1
  fi
done < <(git diff --cached --name-only --diff-filter=ACMR 2>/dev/null)
if [[ $bad -ne 0 ]]; then
  echo "A local TechieRag is chosen only by the switch file. Put the published version back, then commit."
  exit 1
fi
exit 0
