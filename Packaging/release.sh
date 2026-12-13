#!/usr/bin/env bash
# Puts a new Olympus version on the update feed for macOS (D340, docs/updater-plan.md). Run on the Mac.
#
#   ./Packaging/release.sh             # build, pack and upload <Version> from Olympus_2.csproj (osx-arm64)
#   ./Packaging/release.sh --dry-run   # build and pack only; nothing is uploaded
#
# Needs: the .NET SDK, the AWS CLI signed in as the "olympus" profile, and the vpk tool (installed below if missing).
# Unsigned for now: vpk signs ad hoc; Gatekeeper asks once for the first install (see the plan, "Code signing").
set -euo pipefail

DRY_RUN=0
[[ "${1:-}" == "--dry-run" ]] && DRY_RUN=1

VPK_VERSION="1.2.161"   # keep equal to the Velopack package in Directory.Packages.props
FEED="https://olympus-updates-369523796343.s3.us-east-2.amazonaws.com"   # = AppUpdates.FeedUrl
BUCKET="olympus-updates-369523796343"
AWS_PROFILE_NAME="${AWS_PROFILE_NAME:-olympus}"
CHANNEL="osx"
RID="osx-arm64"

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
PROJECT="$ROOT/Olympus_2.csproj"
WORK="$ROOT/artifacts/release-$CHANNEL"
RELEASES="$WORK/releases"

VERSION="$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' "$PROJECT" | head -n 1)"
[[ -n "$VERSION" ]] || { echo "No <Version> in Olympus_2.csproj" >&2; exit 1; }
echo "==> Olympus $VERSION for $RID (channel $CHANNEL)"

# 1. Stop when the feed already has this version.
if INDEX="$(curl -fsS "$FEED/releases.$CHANNEL.json" 2>/dev/null)"; then
  if grep -q "\"Version\": *\"$VERSION\"" <<<"$INDEX"; then
    echo "The update feed already has $VERSION. Raise <Version> in Olympus_2.csproj first." >&2; exit 1
  fi
else
  echo "    No releases.$CHANNEL.json on the feed yet: this is the first version."
fi

# 2. The vpk tool, at the pinned version.
if [[ "$(dotnet tool list -g | awk '$1=="vpk"{print $2}')" != "$VPK_VERSION" ]]; then
  dotnet tool update -g vpk --version "$VPK_VERSION"
fi
export PATH="$PATH:$HOME/.dotnet/tools"

# 3. Build the .app bundle (publish.sh: Info.plist, the .icns icon).
rm -rf "$WORK"
"$ROOT/Packaging/publish.sh" "$RID"
APP="$ROOT/artifacts/$RID/Olympus.app"
ICON="$APP/Contents/Resources/Olympus.icns"

# 4. The previous version, for the delta package.
vpk download http --url "$FEED" --channel "$CHANNEL" --outputDir "$RELEASES" \
  || echo "    No previous version downloaded: this version ships as a full package only."

# 5. Pack.
ICON_ARGS=()
[[ -f "$ICON" ]] && ICON_ARGS=(--icon "$ICON")
vpk pack --packId Olympus --packVersion "$VERSION" --packDir "$APP" --mainExe Olympus_2 \
  --packTitle Olympus --packAuthors "Olympus Medical Physics" "${ICON_ARGS[@]}" \
  --channel "$CHANNEL" --runtime "$RID" --outputDir "$RELEASES"

if [[ $DRY_RUN -eq 1 ]]; then
  echo "==> Dry run: packed in $RELEASES; nothing uploaded."; exit 0
fi

# 6. Upload this version's files and the installer first, the index files last.
upload() {
  aws s3 cp "$1" "s3://$BUCKET/$(basename "$1")" --profile "$AWS_PROFILE_NAME" --cache-control "$2" --only-show-errors
  echo "    upload $(basename "$1")"
}
for f in "$RELEASES"/*; do
  name="$(basename "$f")"
  case "$name" in
    "releases.$CHANNEL.json"|"assets.$CHANNEL.json"|RELEASES*) ;;
    "Olympus-$CHANNEL-"*) upload "$f" "no-cache" ;;
    *"$VERSION"*) upload "$f" "public, max-age=31536000, immutable" ;;
  esac
done
for name in "assets.$CHANNEL.json" "releases.$CHANNEL.json"; do
  [[ -f "$RELEASES/$name" ]] && upload "$RELEASES/$name" "no-cache"
done

echo "==> Olympus $VERSION is on the update feed."
echo "    First install on a new Mac: $FEED/Olympus-$CHANNEL-Setup.pkg"
