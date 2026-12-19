# Olympus.SyncService: deployment note

The multi-user sync service (design OLY-19 section 10). Not part of the desktop app.

## Configuration keys (section `Sync`)

Set them in `appsettings.json`, or as environment variables with `__` for the colon (`Sync__SetupSecret`).

| Key | Default | Meaning |
|---|---|---|
| `Sync:DataFolder` | `data` | Row store, blobs and backups. |
| `Sync:SetupSecret` | unset | Secret for the one-time first administrator, at least 32 characters. While unset or shorter, `POST /admin/bootstrap` is refused (403 `setup_disabled`) and a warning is logged. |
| `Sync:TrustedProxies` | empty | Addresses of the reverse proxies whose `X-Forwarded-For` header is believed (`Sync:TrustedProxies:0`, `:1` ...). Empty: the header is ignored. An entry that is not an IP address is warned about; entries given but none valid stop the service starting. The start-up log says which client-address source is in effect. |
| `Sync:BackupIntervalHours`, `Sync:BackupsToKeep` | 24, 7 | Nightly row-store backup; 0 hours turns it off. |
| `Sync:CommonsOperatorKey` | unset | The benchmark commons operator's key (experimental, B3.34), at least 32 characters. While unset or shorter, every `/commons` path answers 404. |

## First administrator

1. Set `Sync:SetupSecret` to a long random value and start the service on an empty data folder.
2. `POST /admin/bootstrap` with the header `X-Setup-Secret: <the secret>` and a JSON body `{"username": "...", "password": "..."}` (password at least 8 characters).
3. Once any account exists the endpoint answers 409 and nothing else happens. Remove the secret from the configuration afterwards if you like; it is not needed again.

## Benchmark commons (experimental)

Off unless `Sync:CommonsOperatorKey` is set. It keeps its own `commons.db` beside the row store (never synced, not in the access log); a
failure there answers 503 on the commons paths only. Every `/commons` path allows 30 requests per address in 10 minutes.

1. **Enrol a practice:** `POST /commons/practices` with the header `X-Commons-Admin-Key: <operator key>` and a JSON body
   `{"name": "Practice name"}` (at most 4 KB; larger answers 413). The answer `{"practiceId": "...", "key": "..."}` shows the
   practice's key once; only its SHA-256 is kept, so pass the key to the practice's administrator straight away (they enter it in
   Administration › Practice › Benchmark Commons). Past 1,000 practices the answer is 409 `commons_full`.
2. **Revoke a practice:** `DELETE /commons/practices/{practiceId}` with the same header. Its key stops working and every value it sent is
   deleted (204; 404 when there is no such practice).
3. A lost key cannot be shown again: revoke the practice and enrol it anew.

The operator key does nothing else: it cannot contribute or read. A practice reads only the other practices' values, each practice weighing
the same, and a cell shows only with 5 other practices, 10 units, no practice over half and 10 units from everyone but the largest
(quartiles only below 20 units). Values over 1,000,000 are refused, and values over 100 times the other practices' median are dropped.

## Passwords stay on the server

The service keeps its own password hash per account (`Accounts.PasswordHash`) for signing in to the service. It never
sends a hash to a client and never takes one from a client's synced data: `Users.Password` (and `Users.PasswordResetFlag`) is local only in the sync
catalogue (decision Q20, 28 Nov 2026), so signing in on a new installation needs the server.

## Patient data

Patient data stays anonymised (D28) in what the service stores and logs, with one exception: a fetal dose request (`FetalDoseRequests`,
D385, approved 2026-12-19) carries the patient's MRN, name and birth date and the answer letter (a PDF) while the practice setting
`FetalDosePatientDetails` is on (the default). Only the account that asked and staff pull that row. History, conflict and deleted copies of it
never keep those values or the letter, only the letter's SHA-256 and who answered (`FetalDoseWriteCheck.WithoutPatient`); only the live row does.
With the setting off the service refuses the patient columns from every account, and turning it off clears them from every stored request (a new
version, so every computer pulls the cleared row). Nobody, administrators included, moves a request to another account or request, and an
answered letter changes only with a new answer date. The service can't read the letter PDF: while the setting is off the app sends a letter that
names only the site's reference.

## Email bridge files

The mail server settings (MSG.20) are in `mail-settings.json` in the data folder; the SMTP and IMAP passwords in it are
encrypted with keys in the data folder's `keys/` folder. Both are owner-only on Unix; on Windows keep the data folder
private. The backups copy only `rows.db`, so neither file is in a backup: after a restore on a new server, an administrator
types the mail passwords again (Administration › Multi-user sync › Mail server).

An administrator can point the mail server at any host and port, and the test email then connects to it. That is
accepted: only administrators can change the mail server, and each change is in the mail log.

Replies are posted only when the reply mailbox's own mail server verified the sender: an `Authentication-Results` header
with its id (the **Verifying server** setting, for example `mx.google.com`) shows a DMARC pass, or a DKIM pass for the
sender's domain. Headers with any other id are the sender's own text and do not count. With no verifying server set, or a
mail server that writes no id, every reply is held for staff, who post it after a check.

## Reverse proxy (recommended)

**Calendar feeds (BRD.19):** the address `/calendar/feed/{secret}.ics` is itself the secret. The service keeps the secret out of
its own logs; configure the proxy the same way: turn its access log off for `location /calendar/feed/` (nginx `access_log off;`,
Caddy `log_skip`), or log that location without the path.

Run the service behind a reverse proxy that terminates TLS (nginx, Caddy, IIS ARR), and keep the service itself bound to
the proxy's network only. The service throttles password guessing per account (5 failures in 15 minutes) and per client
address (20 in 15 minutes; IPv6 addresses count per /64): after that the 6th attempt for an account must wait 2 seconds, the next 4, 8 ... up to 300 seconds, and attempts inside the wait get HTTP 429 with a `Retry-After`. The wait only drops back after 15 minutes without an attempt, so a patient attacker stays at 300 seconds. Refusal
happens before the password is checked, so a correct password during a back-off is also refused until the wait is over.
Accounts are never locked permanently; counters are in memory and start empty after a restart.

Refresh tokens form a chain whose key is the file `refresh.key` in the data folder (random, created on first run, owner-only on Unix; on Windows keep the data folder private). Back it up with the data folder; if it is lost a new one is made, tokens already issued still work, but replays of them are no longer detected.

For the address limit to see the real client, list the proxy's address in `Sync:TrustedProxies` and make the proxy set
`X-Forwarded-For` (it must overwrite, not append to, a value sent by the client). By default one hop is expected: list the proxy that connects to the service. With several proxies in a chain, list every one of them; the header is read from the right through the listed proxies and the first address that is not listed is the client, so anything a client invents to the left is never believed. Without a trusted proxy the service uses
the connection's own address; if a proxy is in front but not listed, every user shares the proxy's address and the
20-per-address limit would throttle everyone at once.

**Expiring links (Q87, Q91):** `/link`, `/link/open`, `/link/file` and `/link/answer` are for people without an account. Everything
else of the service still needs a sign-in. They are off until an administrator turns on *Staff can make expiring links* in the app.

- The secret of a link stands after the `#` of the address and goes in the body of a POST, so no log of the service or the proxy has
  it. Do not log request bodies. The service stores only its SHA-256.
- A link ends on its end date (30 days at most), when it is revoked or answered, when the setting goes off, when its maker can't sign
  in, when its record is deleted, changed, resolved or moved, and after a restore. Every refusal is the same page (404);
  only a second Send within two minutes after an accepted answer gets a page of its own (409: an answer was received).
- A report link names the change number (`Seq`) that its PDF was made from. Another one is refused with 409 `record_changed`.
- Limits, in memory: 120 requests in 15 minutes for each address, 60 for each link, 10 unknown secrets for each address. An answer is
  at most 10 MB, one at a time for each link and 4 for the service, with half a minute plus the time for 32 KB a second.
- At most 200 answers with 100 MB of files wait for a decision. No answer is taken when the volume would have less than 1 GB left,
  with the nightly copies counted.
- Proxy: allow bodies of 11 MB on `/link/answer`, and keep the headers of the service (CSP, `no-store`, `no-referrer`) as they are.

## Refresh tokens: clients must not retry

Using a refresh token that was already replaced revokes that device (a stolen copy, or a client that refreshed twice), and there is no grace period: two refreshes with the same token at the same time revoke the device too. A client must therefore refresh single-flight (one refresh at a time, every request waiting for the same result) and must never retry a refresh automatically, for example after a timeout where it may not know whether the server processed it; it should sign in again instead.
