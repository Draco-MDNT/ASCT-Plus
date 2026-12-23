#!/usr/bin/env bash
# Prints the version from the project file, and writes that version's release notes to release-notes.md:
# .github/release-notes/v<version>.md if it exists, otherwise that version's part of CHANGELOG.md.
set -euo pipefail
cd "$(dirname "$0")/.."

version=$(sed -n 's:.*<Version>\([0-9][0-9.]*\)</Version>.*:\1:p' "ASA-Manager/ARK Server Creation Tool.csproj" | head -1)
[ -n "$version" ] || { echo "::error::Couldn't read <Version> from the project file" >&2; exit 1; }

if [ -f ".github/release-notes/v$version.md" ]; then
  cp ".github/release-notes/v$version.md" release-notes.md
else
  tr -d '\r' < CHANGELOG.md | awk -v v="## [$version]" 'index($0, "## [") == 1 { on = (index($0, v) == 1); next } on' > release-notes.md
fi
grep -q '[^[:space:]]' release-notes.md || { echo "::error::No release notes for $version. Add a '## [$version]' part to CHANGELOG.md" >&2; exit 1; }
echo "$version"
