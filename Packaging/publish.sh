#!/usr/bin/env bash
# Builds self-contained Olympus packages for macOS and Linux (run on macOS or Linux).
#
#   ./Packaging/publish.sh                 # builds for the current machine
#   ./Packaging/publish.sh osx-arm64 linux-x64
#
# Supported RIDs: osx-arm64 osx-x64 linux-x64 linux-arm64 win-x64 win-arm64
# Output goes to ./artifacts/<rid>/ (macOS also gets ./artifacts/<rid>/Olympus.app)
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
PROJECT="$ROOT/Olympus_2.csproj"
OUT="$ROOT/artifacts"

default_rid() {
  local arch; arch="$(uname -m)"
  case "$(uname -s)" in
    Darwin) [[ "$arch" == "arm64" ]] && echo osx-arm64 || echo osx-x64 ;;
    Linux)  [[ "$arch" == "aarch64" || "$arch" == "arm64" ]] && echo linux-arm64 || echo linux-x64 ;;
    *) echo "Unsupported host; pass RIDs explicitly" >&2; exit 1 ;;
  esac
}

RIDS=("$@")
[[ ${#RIDS[@]} -eq 0 ]] && RIDS=("$(default_rid)")

for RID in "${RIDS[@]}"; do
  echo "==> Publishing $RID"
  DEST="$OUT/$RID/publish"
  rm -rf "$OUT/$RID"
  dotnet publish "$PROJECT" -c Release -r "$RID" --self-contained true -o "$DEST"

  case "$RID" in
    osx-*)
      APP="$OUT/$RID/Olympus.app"
      mkdir -p "$APP/Contents/MacOS" "$APP/Contents/Resources"
      cp -R "$DEST/." "$APP/Contents/MacOS/"
      cp "$ROOT/Packaging/macOS/Info.plist" "$APP/Contents/Info.plist"
      ICON_PNG="$ROOT/Assets/Icons/Olympus Icon.png"
      if [[ "$(uname -s)" == "Darwin" && -f "$ICON_PNG" ]] && command -v iconutil >/dev/null; then
        ICONSET="$(mktemp -d)/Olympus.iconset"; mkdir -p "$ICONSET"
        for s in 16 32 128 256 512; do
          sips -z $s $s "$ICON_PNG" --out "$ICONSET/icon_${s}x${s}.png" >/dev/null
          sips -z $((s*2)) $((s*2)) "$ICON_PNG" --out "$ICONSET/icon_${s}x${s}@2x.png" >/dev/null
        done
        iconutil -c icns "$ICONSET" -o "$APP/Contents/Resources/Olympus.icns"
      fi
      chmod +x "$APP/Contents/MacOS/Olympus_2"
      # Apple Silicon refuses to run unsigned native code; ad-hoc sign when building on a Mac.
      if [[ "$(uname -s)" == "Darwin" ]]; then
        codesign --force --deep --sign - "$APP"
      else
        echo "    NOTE: run 'codesign --force --deep --sign - Olympus.app' on a Mac before launching."
      fi
      echo "    -> $APP"
      ;;
    linux-*)
      cp "$ROOT/Assets/Icons/Olympus Icon.png" "$DEST/olympus.png"
      cp "$ROOT/Packaging/linux/olympus.desktop" "$DEST/olympus.desktop"
      chmod +x "$DEST/Olympus_2"
      tar -C "$OUT/$RID" -czf "$OUT/olympus-$RID.tar.gz" publish
      echo "    -> $OUT/olympus-$RID.tar.gz"
      ;;
    *)
      echo "    -> $DEST"
      ;;
  esac
done
