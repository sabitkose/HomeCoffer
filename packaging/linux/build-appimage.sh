#!/usr/bin/env bash
# Builds an AppImage from a self-contained linux-x64 publish folder.
# Usage: build-appimage.sh <publish-dir> <output-file>
# Needs rsvg-convert (librsvg). Uses appimagetool from PATH, or the one named in $APPIMAGETOOL;
# in CI the workflow downloads it first.
set -euo pipefail

publish="$(realpath "$1")"
output="$(realpath -m "$2")"
here="$(cd "$(dirname "$0")" && pwd)"
work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT

appdir="$work/HomeCoffer.AppDir"
mkdir -p "$appdir/usr/bin"
cp -r "$publish"/. "$appdir/usr/bin/"
cp "$here/HomeCoffer.desktop" "$appdir/HomeCoffer.desktop"

rsvg-convert -w 256 "$here/../../assets/logo.svg" -o "$appdir/homecoffer.png"

cat > "$appdir/AppRun" <<'R'
#!/bin/sh
HERE="$(dirname "$(readlink -f "$0")")"
exec "$HERE/usr/bin/HomeCoffer.Desktop" "$@"
R
chmod +x "$appdir/AppRun" "$appdir/usr/bin/HomeCoffer.Desktop"

tool="${APPIMAGETOOL:-$(command -v appimagetool || true)}"
if [ -z "$tool" ]; then
  echo "appimagetool not found: put it on PATH or set APPIMAGETOOL" >&2
  exit 1
fi
ARCH=x86_64 "$tool" --appimage-extract-and-run "$appdir" "$output"
