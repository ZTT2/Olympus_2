# Olympus sync service: deployment runbook

How to run the Olympus multi-user sync service on one Linux VM (OLY-19 §13 option 2, decision D143; deployment D207).
For whoever looks after the server. The app side (connecting computers, joining, conflicts) is in
`docs/user-guide/multi-user-sync.md`.

## What runs

| Container | Job | Open to |
|---|---|---|
| `caddy` | HTTPS for your domain (Let's Encrypt certificate, renewed automatically); plain HTTP only redirects | the internet, ports 80 and 443 |
| `sync` | the sync service: accounts, devices, records, stored files | Caddy only (internal network, no internet) |
| `volume-init` | runs once at start: gives the data volume to the service's own user | nothing |
| `litestream` | copies every change to the row store to object storage within ~10 seconds | your bucket |
| `blobs-backup` | copies new stored files and the nightly row-store copies to the same storage once a night | your bucket |

Everything the service keeps is in the `olympus-sync_sync-data` volume: `rows.db` (records, accounts, access log),
`blobs/` (stored files by hash), `backups/` (nightly copies of `rows.db`, newest 7) and `refresh.key`.

## Before you start (yours to do)

1. **A Linux VM under a BAA**, US region: Azure or AWS, 2 vCPU, 4 GB memory, Ubuntu 24.04 LTS. Disk: at least twice the
   practice's current `Assets` folder, plus 20 GB. Turn on the provider's disk encryption.
2. **A DNS name** (for example `sync.yourpractice.com`) with an A record pointing at the VM's public address.
3. **Firewall:** open 80 and 443 to everyone, 22 (SSH) only from your own address. Nothing else.
4. **A bucket (S3) or container (Azure Blob)** for backups, in the same region, private, encryption at rest on
   (the default for both), versioning on. Credentials limited to that bucket: get, put, list, and delete only under
   `olympus-sync/rows` (Litestream removes its own snapshots after 30 days).

## First deployment

```bash
# on the VM, as a user in the docker group
sudo apt-get update && sudo apt-get install -y docker.io docker-compose-v2 git
git clone https://github.com/ZTT2/Olympus_2.git olympus && cd olympus/deploy
cp .env.example .env && chmod 600 .env && nano .env      # fill in every value; see the comments
docker compose up -d --build
docker compose ps                                         # all "Up", sync "(healthy)"; volume-init "Exited (0)"
```

Then, from your own computer: `bash deploy/check-tls.sh sync.yourpractice.com` must end with `TLS CHECK PASSED`.

**Set up the first administrator** from the Olympus app on the computer that holds the real data: Administration ›
Multi-user Sync › Set Up Server, with the server address and the `SYNC_SETUP_SECRET` from `.env`, then *Upload This
Computer's Records*. Afterwards empty `SYNC_SETUP_SECRET` in `.env` and run `docker compose up -d sync`, so the set-up
door is shut.

## Every day: nothing. Every week: a look

```bash
cd ~/olympus/deploy
docker compose ps                                # all Up, sync healthy
docker compose logs --since 24h sync | grep -E "warn|fail|refused" -i
docker compose logs --since 24h blobs-backup     # ends with "backup: done"
docker compose logs --since 24h litestream | tail
```

A warning like `Account … had 2 change(s) refused as forbidden in Units` means an account tried to change something it
may not (D206). One now and then is a client app out of step; many from one account are worth asking about. The same
attempts are counted in the access log (`AccessLog.Refused`).

## Backups

| What | Where | How often | Kept |
|---|---|---|---|
| Row store (`rows.db`) | bucket `…/olympus-sync/rows` (Litestream) | continuously, ~10 s behind | 30 days, any point in time |
| Row store, nightly copy | VM `backups/` and bucket `…/row-store-copies` | daily | 7 on the VM; the bucket keeps all (versioning) |
| Stored files (`blobs/`) | bucket `…/olympus-sync/blobs` | nightly, `BACKUP_HOUR_UTC` | all; files are never overwritten there |

`refresh.key` is not backed up on purpose: a restored service makes a new one and every computer keeps syncing (its
next token refresh starts a new chain). Stored files no record has used for 90 days are removed from the VM (D203),
never from the bucket.

## Disaster recovery (the VM or its disk is lost)

On a new VM set up as in *First deployment*, with the same `.env`, but **before** `docker compose up`:

```bash
cd ~/olympus/deploy
docker compose build
docker compose run --rm volume-init
docker compose run --rm --no-deps litestream restore -config /etc/litestream.yml -o /data/rows.db /data/rows.db
docker compose run --rm --no-deps -v olympus-sync_sync-data:/restore blobs-backup --restore
docker compose up -d
```

Point the DNS name at the new VM if its address changed, then run `check-tls.sh`.

**What a restore loses, and why it needs care (known gap, architecture §12).** The computers can't yet tell that the
service was restored, so:

- *Files* uploaded after the last nightly file copy are not in the bucket. The computers that uploaded them believe the
  service has them and won't send them again; other computers will show them as missing.
- *Records* the service accepted in the last seconds before the loss (Litestream is ~10 s behind) are gone from it, and
  the computers that sent them believe they were accepted. Worse, the service numbers new changes again from the
  restored point, and a computer that had already pulled past that number skips them without noticing.
- Restoring to an earlier point (`-timestamp`) makes both gaps larger, so don't, unless the latest data is damaged.

Until the service tells computers it was restored (the planned fix: a restore marker in `/sync/hello` that makes each
computer pull everything again and re-check its files), treat a restore as an incident: keep the restored service
stopped (`docker compose stop caddy`, so no computer can reach it) and ask the developer for the recovery steps before
any computer syncs again. Keep the gap small: the bucket copy of stored files runs nightly (`BACKUP_HOUR_UTC`); a shorter
schedule is a one-line change in `backup-blobs.sh` if the pilot shows it is needed.

## Restore drill (every 3 months; once before the pilot)

Never on the live server: it deletes the data volume. Two ways:

- **On a laptop** with Docker: the rehearsal in `deploy/rehearsal/` runs the whole stack with a local stand-in for the
  bucket and does a full drill (`bash rehearsal/drill.sh`, see its header). It proves the procedure, not your bucket.
- **Against the real bucket**: a scratch VM with a copy of `.env` in which the bucket keys are **read-only** keys (never
  the live ones) and `LITESTREAM_REPLICA_URL` and `BACKUP_PREFIX` point somewhere else for anything the drill writes.
  Run the *Disaster recovery* restore lines, then start only the service and Caddy
  (`docker compose up -d sync caddy`), never `litestream` or `blobs-backup`: two servers writing to one replica path
  spoil it. Sign in from a test computer, check a few records and files, then delete the scratch VM.

Write the date and the result in the pilot log.

## Upgrading

```bash
cd ~/olympus && git pull && cd deploy
docker compose build sync && docker compose up -d
docker compose ps && bash check-tls.sh sync.yourpractice.com     # from your own computer
```

The service adds new columns to `rows.db` by itself; it never removes any. To go back, `git checkout` the previous
version and run the same two commands. When the app's catalogue version goes up, raise `SYNC_MINIMUM_APP_VERSION` only
after every computer runs the new app.

## A lost or stolen computer

1. In the app on any administrator's computer: Administration › Multi-user Sync › Devices › **Revoke** the device. Its
   tokens stop working at once; it can't sync again without signing in.
2. If the account's password may be known, give it a new temporary password on the service: an administrator's
   `POST /admin/accounts/{user uid}/password` sets it and signs the account out on every device (the person chooses a
   new password at the next sign-in). The app has no button for this yet (multi-user-sync-plan.md, Later), so for now
   it is a request with an administrator's token; or revoke each of the account's devices as in step 1.
3. The computer's own database is encrypted with its device key (D148); without Windows sign-in it can't be opened.

## A lost recovery key

The recovery key unlocks one computer's local database when its device key is gone (a new Windows profile, a repaired
disk). The server can't recover it. If a computer's database can't be unlocked and its recovery key is lost: everything
it had synced is safe on the server. Set the computer up again (new Olympus installation), connect and **Join**; it pulls
everything. Only changes it had not yet sent are lost. Revoke its old device.

## Changing secrets

- Bucket keys: create the new key, put it in `.env`, `docker compose up -d litestream blobs-backup`, delete the old key.
- `SYNC_SETUP_SECRET`: only needed to set up an empty server; keep it empty otherwise.
- The TLS certificate renews itself; Caddy keeps it in the `caddy-data` volume.

## Files here

| File | What |
|---|---|
| `docker-compose.yml` | the containers above |
| `Dockerfile`, `Dockerfile.dockerignore`, `healthcheck.sh` | the service image (non-root, read-only file system) |
| `Caddyfile` | HTTPS, HSTS, request size limit, address forwarding |
| `litestream.yml` | the row-store replica |
| `backup-blobs.sh` | nightly copy and `--restore` of stored files |
| `.env.example` | every setting, with comments |
| `check-tls.sh` | the TLS-only check, run from outside |
| `hipaa-review-checklist.md` | for the human HIPAA review before real patient data |
| `rehearsal/` | the whole stack on one computer with a local bucket stand-in, and the restore drill |
