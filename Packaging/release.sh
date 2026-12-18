#!/usr/bin/env bash
# Puts a new Olympus version on the update feed for macOS (D340, docs/updater-plan.md). Run on the Mac.
#
#   ./Packaging/release.sh             # build, pack and upload <Version> from Olympus_2.csproj (osx-arm64)
#   ./Packaging/release.sh --dry-run   # build and pack only; nothing is uploaded
#   ./Packaging/release.sh --smoke-test       # also run the packed app's smoke test first; a failure stops the upload (B3.14)
#   ./Packaging/release.sh --channel pilot    # to the pilot channel ("osx-pilot") only (B3.12)
#   ./Packaging/release.sh --promote          # the pilot's <Version> to everyone, same app bundle, no rebuild (B3.12)
#   ./Packaging/release.sh --show-plan        # print what a run would do and stop: no build, no network
#   (the options combine, in any order)
#
# Needs: the .NET SDK, the AWS CLI signed in as the "olympus" profile, and the vpk tool (installed below if missing).
# Unsigned for now: vpk signs ad hoc; Gatekeeper asks once for the first install (see the plan, "Code signing").
set -euo pipefail

DRY_RUN=0
SMOKE_TEST=0
PROMOTE=0
SHOW_PLAN=0
UPDATE_CHANNEL="everyone"
while [[ $# -gt 0 ]]; do
  case "$1" in
    --dry-run) DRY_RUN=1 ;;
    --smoke-test) SMOKE_TEST=1 ;;
    --promote) PROMOTE=1 ;;
    --show-plan) SHOW_PLAN=1 ;;
    --channel)
      UPDATE_CHANNEL="${2:-}"; shift
      [[ "$UPDATE_CHANNEL" == "everyone" || "$UPDATE_CHANNEL" == "pilot" ]] \
        || { echo "--channel takes everyone or pilot" >&2; exit 2; } ;;
    *) echo "Unknown option $1 (see the top of this script)" >&2; exit 2 ;;
  esac
  shift
done
if [[ $PROMOTE -eq 1 && "$UPDATE_CHANNEL" == "pilot" ]]; then
  echo "--promote puts the pilot version on everyone's channel; leave out --channel pilot." >&2; exit 2
fi

VPK_VERSION="1.2.161"   # keep equal to the Velopack package in Directory.Packages.props
FEED="https://olympus-updates-369523796343.s3.us-east-2.amazonaws.com"   # = AppUpdates.FeedUrl
BUCKET="olympus-updates-369523796343"
AWS_PROFILE_NAME="${AWS_PROFILE_NAME:-olympus}"
BASE_CHANNEL="osx"
PILOT_CHANNEL="$BASE_CHANNEL-pilot"   # = AppUpdateSettings.PilotSuffix
CHANNEL="$BASE_CHANNEL"
[[ "$UPDATE_CHANNEL" == "pilot" ]] && CHANNEL="$PILOT_CHANNEL"
RID="osx-arm64"

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
PROJECT="$ROOT/Olympus_2.csproj"
WORK="$ROOT/artifacts/release-$CHANNEL"
RELEASES="$WORK/releases"
# --promote packs the pilot run's kept app bundle again (same files).
PILOT_WORK="$ROOT/artifacts/release-$PILOT_CHANNEL"

VERSION="$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' "$PROJECT" | head -n 1)"
[[ -n "$VERSION" ]] || { echo "No <Version> in Olympus_2.csproj" >&2; exit 1; }
echo "==> Olympus $VERSION for $RID (channel $CHANNEL)"

if [[ $SHOW_PLAN -eq 1 ]]; then
  echo "    feed index:  $FEED/releases.$CHANNEL.json"
  echo "    work folder: $WORK"
  if [[ $PROMOTE -eq 1 ]]; then
    echo "    promote:     pack $PILOT_WORK/app/Olympus.app again (no build); needs $VERSION on releases.$PILOT_CHANNEL.json"
  else
    echo "    build:       Packaging/publish.sh $RID"
  fi
  echo "    pack:        vpk pack --channel $CHANNEL --outputDir $RELEASES"
  [[ $SMOKE_TEST -eq 1 ]] && echo "    smoke test:  Olympus.app/Contents/MacOS/Olympus_2 --smoke-test $WORK/smoke"
  if [[ $DRY_RUN -eq 1 ]]; then echo "    upload:      none (dry run)"
  else echo "    upload:      s3://$BUCKET (profile $AWS_PROFILE_NAME): packages and Olympus-$CHANNEL-*, then the index files"; fi
  exit 0
fi

# 1. Stop when the feed already has this version.
if INDEX="$(curl -fsS "$FEED/releases.$CHANNEL.json" 2>/dev/null)"; then
  if grep -q "\"Version\": *\"$VERSION\"" <<<"$INDEX"; then
    echo "The update feed already has $VERSION. Raise <Version> in Olympus_2.csproj first." >&2; exit 1
  fi
else
  echo "    No releases.$CHANNEL.json on the feed yet: this is the first version."
fi

# 1b. Promote: the pilot channel must have this version, and its app bundle must still be here.
if [[ $PROMOTE -eq 1 ]]; then
  PILOT_INDEX="$(curl -fsS "$FEED/releases.$PILOT_CHANNEL.json" 2>/dev/null || true)"
  grep -q "\"Version\": *\"$VERSION\"" <<<"$PILOT_INDEX" \
    || { echo "The pilot channel does not have $VERSION: release it with --channel pilot first." >&2; exit 1; }
  [[ -d "$PILOT_WORK/app/Olympus.app" && "$(cat "$PILOT_WORK/version.txt" 2>/dev/null)" == "$VERSION" ]] \
    || { echo "The pilot build of $VERSION is not in $PILOT_WORK any more. Release $VERSION to everyone without --promote instead." >&2; exit 1; }
fi

# 2. The vpk tool, at the pinned version.
if [[ "$(dotnet tool list -g | awk '$1=="vpk"{print $2}')" != "$VPK_VERSION" ]]; then
  dotnet tool update -g vpk --version "$VPK_VERSION"
fi
export PATH="$PATH:$HOME/.dotnet/tools"

# 3. Build the .app bundle (publish.sh: Info.plist, the .icns icon); a promote packs the pilot's bundle again instead.
rm -rf "$WORK"
if [[ $PROMOTE -eq 1 ]]; then
  APP="$PILOT_WORK/app/Olympus.app"
else
  "$ROOT/Packaging/publish.sh" "$RID"
  APP="$ROOT/artifacts/$RID/Olympus.app"
  if [[ "$CHANNEL" == "$PILOT_CHANNEL" ]]; then
    # Kept for --promote: publish.sh overwrites artifacts/$RID at the next build.
    mkdir -p "$WORK/app"
    ditto "$APP" "$WORK/app/Olympus.app"
    echo "$VERSION" > "$WORK/version.txt"
  fi
fi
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

# 5b. The smoke test (B3.14): the packed app bundle opens every page on demonstration data in a data folder of its own.
#     A failure stops here: nothing is uploaded.
if [[ $SMOKE_TEST -eq 1 ]]; then
  SMOKE="$WORK/smoke"
  echo "    smoke test: $APP"
  "$APP/Contents/MacOS/Olympus_2" --smoke-test "$SMOKE" &
  SMOKE_PID=$!
  for _ in $(seq 600); do kill -0 "$SMOKE_PID" 2>/dev/null || break; sleep 1; done
  if kill -0 "$SMOKE_PID" 2>/dev/null; then
    kill "$SMOKE_PID"
    echo "The smoke test did not finish within 10 minutes: not published. See $SMOKE." >&2; exit 1
  fi
  wait "$SMOKE_PID" || true
  [[ -f "$SMOKE/smoke-report.txt" ]] && sed 's/^/    /' "$SMOKE/smoke-report.txt"
  grep -q '"Passed": *true' "$SMOKE/smoke-report.json" 2>/dev/null \
    || { echo "The smoke test failed: not published. Report and screenshots: $SMOKE" >&2; exit 1; }
  echo "    smoke test passed."
fi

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
