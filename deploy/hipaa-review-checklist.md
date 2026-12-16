# HIPAA review checklist: Olympus sync service

For the human reviewer before the sync service holds real patient data (OLY-19 §16 Stage 5, rev. 2 U4; D212). Each line
says what to confirm and where the evidence is. Tick it, or write what is missing in *Notes*. This list helps a review;
it is not legal advice and does not replace the practice's own risk analysis.

**Reviewer:** ______________________  **Date:** ____________  **Server:** ______________________

## What reaches the server (read this first)

- Dose-report patient fields **never leave a computer** (board decision D-1 = A; U3): the catalogue marks them local and
  the service refuses any push that carries them (`PushPullTests.Patient_fields_and_local_keys_are_refused`).
- **Artifact image series** (which may come from patient scans, D-7) stay local-only until the BAA is signed and a
  catalogue change lets them sync (OLY-19 §13).
- Everything else that syncs is equipment, QA and shielding data, which may still name staff and sites.

## Checklist

| # | Confirm | Evidence | ✓ | Notes |
|---|---|---|---|---|
| 1 | A signed BAA with the hosting provider covers the VM, its disks and the backup bucket | the BAA; provider's HIPAA-eligible services list (Azure: `azure.md` step 1) | ☐ | |
| 2 | VM and bucket are in a US region | provider console | ☐ | |
| 3 | Encryption at rest: VM disk and backup bucket | provider console (disk encryption; bucket default encryption; Azure: `azure.md` steps 3-5) | ☐ | |
| 4 | Encryption in transit: HTTPS only, TLS 1.2+, HSTS, nothing on plain HTTP but a redirect | `bash deploy/check-tls.sh <domain>` output, dated | ☐ | |
| 5 | Only ports 80 and 443 are open to the internet; SSH limited to named addresses | provider firewall rules | ☐ | |
| 6 | The service has no route to the internet and runs as a non-root user on a read-only file system | `deploy/docker-compose.yml` (`internal` network, `read_only`, `cap_drop`); `docker compose exec sync id` | ☐ | |
| 7 | Unique accounts; no shared logins; the set-up secret is empty after set-up | the accounts list; `.env` | ☐ | |
| 8 | Access control: clients see only their own sites; physicists can't change access levels | `ScopeAndAccountTests`, `AbuseTests` (passing test run, dated) | ☐ | |
| 9 | Sign-in protection: throttling, tokens expire (15 min access, 30-day sliding refresh), reuse of a refresh token revokes the device | `ThrottleTests`, `AuthTests` | ☐ | |
| 10 | A lost device can be revoked and stops at once | runbook *A lost or stolen computer*; `AuthTests.Administrator_CanRevokeAnyDevice…` | ☐ | |
| 11 | Audit: every request is logged with account, device, path, status, tables and row counts, never values; refused changes are counted | `AccessLog` (design §10.2, D211); `OperationsTests`, `AbuseTests` | ☐ | |
| 12 | The audit log can't be skipped: a request whose log row can't be written is refused | `AccessLogFailureTests` | ☐ | |
| 13 | Retention of the access log is decided (HIPAA documentation: 6 years) | decided: 90 days in `rows.db`, then monthly exports kept 6 years in the bucket (D228); runbook *Backups* (the bucket lifecycle rule on `access-log/`, set in the provider console); `AccessLogArchiveTests` | ☐ | |
| 14 | Logs on the VM hold no patient values and no tokens | `docker compose logs` sample; Caddy omits the Authorization header | ☐ | |
| 15 | Integrity: files are stored and fetched by SHA-256 and checked on both ends | D200, `FileTests`, `FileSyncTests` | ☐ | |
| 16 | Backups: continuous row-store replica (30 days), nightly copies, stored files and access-log exports nightly; bucket versioning on | runbook *Backups*; bucket settings | ☐ | |
| 17 | A restore drill was done and worked | runbook *Restore drill*; the dated result | ☐ | |
| 18 | Each computer's own database is encrypted (SQLCipher 4 format) and the recovery key is kept safe | D148; the practice's key storage | ☐ | |
| 19 | Automatic lock on idle computers is set as the practice requires | Administration › Data › Idle Lock on each computer: locks after 15 min without input by default (5–60 min or Off; per computer, not synced); the password or *Sign out instead* lifts it; a running Sim Med scenario holds it (D227); `IdleLockTests` | ☐ | |
| 20 | Someone is named to respond to a security incident, with the provider's breach contact | the practice's incident plan | ☐ | |
| 21 | The practice's risk analysis covers the sync service | the risk analysis document | ☐ | |
| 22 | Pages without an account (expiring links, Q87, Q91) are wanted, and the practice knows who may make links | Off at first; an administrator turns them on in Multi-user Sync. One link opens one signed report (client copy) or asks one service engineer; it ends on its date (30 days at most), by Revoke, with its record, with its maker's account, after one answer, or when the setting goes off. Opens are in the audit trail. `ExpiringLinkTests`, `ExpiringLinkAnswerTests` | ☐ | |

## Open items found while preparing this list

- **Access log retention** (row 13): nothing exports or archives `AccessLog`; it grows in `rows.db` and is backed up with
  it. Decide the retention and whether an export is needed.
- **Automatic sign-out** (row 19): not checked as part of the sync work.
- **Service identity at join** is not pinned to a service-side id (3b security review, Later).
- **A server restore** is now noticed by the computers, which send again what the service lost (D213; runbook
  *Disaster recovery*). Computers that synced after the restored point resume with their resume key (D299); devices
  revoked after the restored point must be revoked again by hand (runbook), and a delete in Litestream's last seconds can
  come back (architecture §12, D213).

**Decision:** ☐ approved for real patient data  ☐ approved with conditions (below)  ☐ not approved

Conditions / signature: ________________________________________________
