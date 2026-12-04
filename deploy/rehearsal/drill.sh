#!/bin/bash
# Rehearsal drill (Stage 5, D212). Run from the deploy folder (bash on Linux or Git Bash on Windows) after:
#   docker compose -f docker-compose.yml -f rehearsal/compose.rehearsal.yml --env-file rehearsal/rehearsal.env up -d --build
# Checks TLS in front of the service, puts a record and a file in, backs them up, deletes the data volume, restores it
# the way deploy/README.md "Disaster recovery" says, and checks both came back. Throwaway rehearsal data only: it
# DELETES the data volume, so never point it at a real server.
set -euo pipefail
compose=(env MSYS_NO_PATHCONV=1 docker compose -f docker-compose.yml -f rehearsal/compose.rehearsal.yml --env-file rehearsal/rehearsal.env)
base=https://localhost:8443
secret=$(sed -n 's/^SYNC_SETUP_SECRET=//p' rehearsal/rehearsal.env | tr -d '\r')
check() { if eval "$1"; then echo "ok   $2"; else echo "FAILED: $2" >&2; exit 1; fi; }
api() { curl -sk -X "$1" "$base$2" -H 'Content-Type: application/json' ${3:+-H "Authorization: Bearer $3"} ${4:+--data "$4"}; }
field() { sed -n "s/.*\"$1\":\"\\([^\"]*\\)\".*/\\1/p"; }

# 1. TLS in front, nothing else open
headers=$(curl -sk -D - "$base/health" | tr -d '\r')
check '[[ "$headers" == *" 200"* ]]' 'health answers over HTTPS through Caddy'
check '[[ "${headers,,}" == *"strict-transport-security: max-age="* ]]' 'HSTS header is sent'
check '[[ "${headers,,}" != *$'"'"'\nserver:'"'"'* ]]' 'no Server header'
check '! curl -s --max-time 3 http://127.0.0.1:8080/health >/dev/null' 'the service port 8080 is not published'
check '! curl -sk --max-time 5 --tlsv1.1 --tls-max 1.1 "$base/health" >/dev/null 2>&1' 'TLS 1.1 is refused'

# 2. Data in: an administrator, a site record, a stored file
curl -sk -X POST "$base/admin/bootstrap" -H 'Content-Type: application/json' -H "X-Setup-Secret: $secret" \
  --data '{"username":"drill","password":"drill password 123"}' >/dev/null
login=$(api POST /auth/login '' '{"username":"drill","password":"drill password 123","deviceName":"Drill","databaseEncrypted":true}')
token=$(field accessToken <<<"$login"); device=$(field deviceUid <<<"$login")
check '[[ -n "$token" ]]' 'the administrator signs in'
site=$(od -An -N16 -tx1 /dev/urandom | tr -d ' \n')
now=$(date -u +%Y-%m-%dT%H:%M:%SZ)
push=$(api POST /sync/push "$token" "{\"batchId\":\"$device:1\",\"catalogueVersion\":14,\"changes\":[{\"table\":\"Sites\",\"uid\":\"$site\",\"op\":\"upsert\",\"changedAt\":\"$now\",\"row\":{\"SiteName\":\"Drill site\",\"State\":\"AK\"}}]}")
check '[[ "$push" == *"\"accepted\""* ]]' 'a site record is accepted'
file=$(mktemp); echo "drill file $now" >"$file"
sha=$(sha256sum "$file" | cut -d' ' -f1)
curl -sk -X PUT "$base/files/$sha" -H "Authorization: Bearer $token" --data-binary @- <"$file" >/dev/null
check '[[ "$(api POST /files/check "$token" "{\"hashes\":[\"$sha\"]}")" == *"\"missing\":[]"* ]]' 'a file is stored'

# 3. Backed up: Litestream copies continuously; the nightly file copy is run now
sleep 20
check '"${compose[@]}" exec -T blobs-backup /bin/sh /backup-blobs.sh --once' 'the file backup ran'

marker=$(field restoreId <<<"$(api GET /sync/hello "$token")")

# 4. Disaster: the data volume is gone
"${compose[@]}" stop caddy sync litestream blobs-backup >/dev/null 2>&1
"${compose[@]}" rm -f sync litestream blobs-backup volume-init >/dev/null 2>&1
MSYS_NO_PATHCONV=1 docker volume rm olympus-sync_sync-data >/dev/null
echo 'ok   data volume deleted'

# 5. Restore, as deploy/README.md "Disaster recovery" says
"${compose[@]}" run --rm volume-init >/dev/null 2>&1
check '"${compose[@]}" run --rm --no-deps litestream restore -config /etc/litestream.yml -o /data/rows.db /data/rows.db' 'the row store is restored from Litestream'
check '"${compose[@]}" run --rm --no-deps -v olympus-sync_sync-data:/restore blobs-backup --restore' 'the stored files are copied back'
"${compose[@]}" up -d >/dev/null 2>&1
for _ in $(seq 30); do curl -sk -o /dev/null -w '%{http_code}' "$base/health" | grep -q 200 && break; sleep 2; done

# 6. Both are back
login=$(api POST /auth/login '' '{"username":"drill","password":"drill password 123","deviceName":"Drill 2","databaseEncrypted":true}')
token=$(field accessToken <<<"$login")
check '[[ "$(api GET "/sync/pull?after=0" "$token")" == *"$site"* ]]' 'the site record is back'
back=$(mktemp); curl -sk "$base/files/$sha" -H "Authorization: Bearer $token" -o "$back"
check 'cmp -s "$file" "$back"' 'the stored file is back, byte for byte'
check '[[ -n "$marker" && "$(field restoreId <<<"$(api GET /sync/hello "$token")")" != "$marker" ]]' 'hello carries a new restore marker (D213)'
rm -f "$file" "$back"
echo 'DRILL PASSED'
