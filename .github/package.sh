#!/usr/bin/env bash
# Builds ASCT+ and makes ASCTPlus.zip, the file the in-app updater downloads. Used by the workflows in .github/workflows.
set -euo pipefail
cd "$(dirname "$0")/.."

project="ASA-Manager/ARK Server Creation Tool.csproj"
out="ASCT-release"
rm -rf "$out" ASCTPlus.zip

dotnet publish "$project" -c Release -r win-x64 --self-contained false -o "$out" ${EXTRA_BUILD_ARGS:-}

# The phone page lives in a "web" folder next to ASCT+
mkdir -p "$out/web"
for f in index.html manifest.webmanifest icon-180.png icon-512.png; do cp "ASA-Manager/Web/$f" "$out/web/"; done

# Never ship personal settings, debug files or the test PC's update setting
rm -f "$out"/*.pdb "$out/ASCTGlobalConfig.json" "$out/test-channel.txt"

for f in "ARK Server Creation Tool.exe" "ARK Server Creation Tool.dll" "web/index.html"; do
  [ -f "$out/$f" ] || { echo "::error::$f is missing from the build"; exit 1; }
done

(cd "$out" && 7z a -tzip -bso0 ../ASCTPlus.zip ./*)
ls -l ASCTPlus.zip
