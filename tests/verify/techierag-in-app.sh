#!/usr/bin/env bash
# ADR-079, BRD-373: does a built Mac app hold the TechieRag it says it holds, and nothing of another version?
#
#   bash tests/verify/techierag-in-app.sh [app]     default: the Debug app under tests/.artifacts/build
#
# Reads Contents/MonoBundle/techierag-version.txt; requires TechieRag.dll, TechieRag.Media.dll, both native engines and
# h3_shaders.metal by name; then compares each TechieRag file inside the app with the same file
# in that version's package (~/.nuget/packages): every TechieRag*.dll byte for byte; the two native engines byte for byte
# once the code signature is taken off both (the build signs them again), or, when a Release build stripped them and so changed
# their bytes, by their identity: the LC_UUID the linker gave each engine, which stripping and signing keep and every other
# build of the engine has differently; h3_shaders.metal byte for byte.
# Prints PASS or FAIL, one line per file. Writes only a scratch folder under tests/.artifacts/tmp. Starts nothing.
set -uo pipefail
cd "$(dirname "$0")/../.."
APP="${1:-tests/.artifacts/build/bin/TrStudio/debug_net10.0-maccatalyst/TrStudio.app}"
MB="$APP/Contents/MonoBundle"
PKGS="$HOME/.nuget/packages"
[[ -f "$MB/techierag-version.txt" ]] || { echo "FAIL $MB/techierag-version.txt is missing"; exit 1; }
SAYS="$(head -1 "$MB/techierag-version.txt")"
V="$(echo "$SAYS" | awk '{print $2}')"
echo "The app says: $SAYS"
bad=0
# TechieRag.dll and TechieRag.Media.dll must be there by name; any other TechieRag*.dll in the app is checked too.
for need in TechieRag.dll TechieRag.Media.dll libtechierag_sd.dylib libtechierag_h3.dylib h3_shaders.metal; do
  [[ -f "$MB/$need" ]] || { echo "FAIL $need is missing from the app"; bad=1; }
done
for dll in "$MB"/TechieRag*.dll; do
  [[ -f "$dll" ]] || continue
  name="$(basename "$dll" .dll)"; pkg="$PKGS/$(echo "$name" | tr 'A-Z' 'a-z')/$V/lib/net10.0/$name.dll"
  if [[ ! -f "$pkg" ]]; then echo "FAIL $name.dll: no package file $pkg"; bad=1
  elif cmp -s "$dll" "$pkg"; then echo "  ok   $name.dll = $V"
  else
    other="$(for p in "$PKGS/$(echo "$name" | tr 'A-Z' 'a-z')"/*/lib/net10.0/$name.dll; do cmp -s "$dll" "$p" && basename "$(dirname "$(dirname "$(dirname "$p")")")"; done | head -1)"
    echo "FAIL $name.dll is ${other:-another} TechieRag, not $V"; bad=1
  fi
done
NATIVE="$PKGS/techierag.media/$V/runtimes/osx-arm64/native"
SCRATCH="tests/.artifacts/tmp/techierag-in-app"; mkdir -p "$SCRATCH"
# The LC_UUID and processor of each part of an engine; empty when it has none.
identity() { dwarfdump --uuid "$1" 2>/dev/null | awk '/^UUID:/ {print $2, $3}' | sort; }
for lib in libtechierag_sd.dylib libtechierag_h3.dylib; do
  [[ -f "$MB/$lib" ]] || continue
  if [[ ! -f "$NATIVE/$lib" ]]; then echo "FAIL $lib: missing in TechieRag $V's package"; bad=1; continue; fi
  cp "$MB/$lib" "$SCRATCH/app.dylib"; cp "$NATIVE/$lib" "$SCRATCH/pkg.dylib"
  if ! codesign --remove-signature "$SCRATCH/app.dylib" || ! codesign --remove-signature "$SCRATCH/pkg.dylib"; then
    echo "FAIL $lib: the signature could not be taken off for the comparison"; bad=1; continue
  fi
  if cmp -s "$SCRATCH/app.dylib" "$SCRATCH/pkg.dylib"; then echo "  ok   $lib = $V (same bytes once unsigned)"
  elif [[ -n "$(identity "$NATIVE/$lib")" && "$(identity "$MB/$lib")" == "$(identity "$NATIVE/$lib")" ]]; then
    echo "  ok   $lib = $V (same LC_UUID as the package; the bytes differ after a Release build)"
  else
    other="$(for d in "$PKGS"/techierag.media/*/runtimes/osx-arm64/native; do cp "$d/$lib" "$SCRATCH/o.dylib" && codesign --remove-signature "$SCRATCH/o.dylib" 2>/dev/null && cmp -s "$SCRATCH/app.dylib" "$SCRATCH/o.dylib" && basename "$(dirname "$(dirname "$(dirname "$d")")")"; done | head -1)"
    echo "FAIL $lib is ${other:-another} TechieRag, not $V (bytes and LC_UUID differ)"; bad=1
  fi
done
if [[ ! -f "$MB/h3_shaders.metal" ]]; then :
elif cmp -s "$MB/h3_shaders.metal" "$NATIVE/h3_shaders.metal"; then echo "  ok   h3_shaders.metal = $V"
else echo "FAIL h3_shaders.metal differs from TechieRag $V's"; bad=1; fi
if [[ $bad -eq 0 ]]; then echo "PASS every TechieRag file in the app is TechieRag $V"; exit 0; fi
echo "FAIL the app says $SAYS, but its TechieRag files are missing or of another TechieRag (lines above)"; exit 1
