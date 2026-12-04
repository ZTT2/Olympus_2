#!/bin/sh
# Nightly copy of the sync service's stored files and its nightly row-store copies to object storage (Stage 5, D212).
# Stored files never change once written (content-addressed), so "copy --immutable" only adds new ones and refuses to
# overwrite; the service's 90-day clean-up never deletes anything here. The access-log exports (D226) go to access-log/ the
# same way, and each one the bucket holds is stamped in /data/access-log/copied/ for the service. Settings come from .env
# through docker-compose.yml.
set -eu

case "$BACKUP_KIND" in
  s3)
    export RCLONE_CONFIG_DEST_TYPE=s3 RCLONE_CONFIG_DEST_ENV_AUTH=true
    export RCLONE_CONFIG_DEST_PROVIDER="${RCLONE_CONFIG_DEST_PROVIDER-AWS}"   # the rehearsal's local stand-in says "Other"
    # Server-side encryption on every object (AES256) unless the setting is given empty (only the local rehearsal does).
    export RCLONE_CONFIG_DEST_REGION="${AWS_REGION:-us-east-1}"
    export RCLONE_CONFIG_DEST_SERVER_SIDE_ENCRYPTION="${RCLONE_CONFIG_DEST_SERVER_SIDE_ENCRYPTION-AES256}" ;;
  azure)
    export RCLONE_CONFIG_DEST_TYPE=azureblob RCLONE_CONFIG_DEST_ACCOUNT="$AZURE_STORAGE_ACCOUNT" RCLONE_CONFIG_DEST_KEY="$AZURE_STORAGE_KEY" ;;
  *)
    echo "BACKUP_KIND must be s3 or azure, not '$BACKUP_KIND'" >&2; exit 2 ;;
esac

target="dest:$BACKUP_BUCKET/$BACKUP_PREFIX"

run_once() {
  failed=0
  echo "$(date -u +%FT%TZ) backup: stored files"
  if [ -d /data/blobs ]; then
    rclone copy /data/blobs "$target/blobs" --immutable --exclude "*.partial" --checksum --transfers 4 --log-level NOTICE || failed=1
  fi
  echo "$(date -u +%FT%TZ) backup: nightly row-store copies"
  if [ -d /data/backups ]; then   # absent until the service's first nightly copy
    rclone copy /data/backups "$target/row-store-copies" --exclude "*.tmp" --log-level NOTICE || failed=1
  fi
  echo "$(date -u +%FT%TZ) backup: access-log exports"
  if [ -d /data/access-log ]; then   # absent until the service's first export (D226)
    # Never overwritten once in the bucket (--immutable). Only after a copy that succeeded is each file the bucket now
    # holds stamped in copied/: the service removes a month's rows from the row store only when its stamp is there.
    if rclone copy /data/access-log "$target/access-log" --immutable --checksum --exclude "copied/**" --exclude "*.tmp" --log-level NOTICE; then
      # Each stamp holds the MD5 the bucket reports for its object: the service trusts it only when it equals its own file's.
      rclone lsf "$target/access-log" --files-only --include "access-log-*.jsonl.gz" --format "ph" --hash MD5 --separator ";" | while IFS=";" read -r name md5; do
        if [ -n "$name" ]; then echo "$md5" > "/data/access-log/copied/$name"; fi
      done || failed=1
    else
      failed=1
    fi
  fi
  if [ "$failed" -ne 0 ]; then echo "$(date -u +%FT%TZ) backup: FAILED" >&2; return 1; fi
  echo "$(date -u +%FT%TZ) backup: done"
}

if [ "${1:-}" = "--once" ]; then run_once; exit $?; fi

# Restore drill / disaster recovery: stored files back into a data volume mounted at /restore (deploy/README.md).
if [ "${1:-}" = "--restore" ]; then
  [ -d /restore ] || { echo "mount the data volume at /restore" >&2; exit 2; }
  mkdir -p /restore/blobs
  rclone copy "$target/blobs" /restore/blobs --checksum --transfers 8 --log-level NOTICE
  chown -R 1654:1654 /restore/blobs
  echo "$(date -u +%FT%TZ) restore: stored files copied back"
  exit 0
fi

# Once at start, then every day at BACKUP_HOUR_UTC. A failed run is logged and tried again the next day.
run_once || echo "backup failed; trying again at the next run" >&2
while true; do
  now=$(date -u +%s)
  next=$(date -u -d "$(date -u +%F) ${BACKUP_HOUR_UTC}:00:00" +%s 2>/dev/null || echo $((now + 86400)))
  [ "$next" -le "$now" ] && next=$((next + 86400))
  sleep $((next - now))
  run_once || echo "backup failed; trying again tomorrow" >&2
done
