# Handoff: multi-user sync, pilot readiness (living document)

**Updated** 13 Dec 2026 by Claude (thread "Finish the sync server for pilot"). Read this first when you pick up sync work.

## State

- **Code: done through Stage 6.** P, 1c, 2-finish, 1d (SQLCipher), 3a, 3b, 4, 5, the restore marker, 6-prep (idle
  lock, access-log retention, service identity), the Stage 6 guide and tooling, and the four risks of 8 Dec are on
  master. Details: `multi-user-sync-plan.md` §5 and §8.
- **Hosting: AWS, live** (D339): `https://sync.olympusmedicalphysics.com`, what exists and how to reach it in `deploy/aws.md`. Azure steps (D334, not used) in `deploy/azure.md`. Server runbook: `deploy/README.md`. Pilot
  week and rollout: `deploy/pilot.md`. HIPAA rows: `deploy/hipaa-review-checklist.md`.
- **Encrypted-install rule: off** everywhere (owner, 12 Dec 2026; D334). Service default false, compose passes
  `SYNC_REQUIRE_ENCRYPTED_INSTALLATIONS=false`. Desktops still encrypt their own database (D148).
- **Reviews:** the conflict resolver and the access matrix had Opus-class reviews in Stage 2 and are unchanged since.
  Review them again if either changes.

## Waiting on the owner (nothing in the repository can do these)

1. Done: the server is built and running (D339).
2. Done 13 Dec: Set Up Server, founding upload (historic equipment data, no dose reports), secret emptied, 4 accounts on the service.
3. `deploy/pilot.md` *Setting up* step 3 onward: laptops and the client computer install from https://olympus-updates-369523796343.s3.us-east-2.amazonaws.com/Olympus-win-Setup.exe (they auto-update), then sign in on the sign-in screen with **Sign in with a sync server** (D346; no local administrator needed).

## Open, after the pilot

- Before real patient data: AWS paid plan and the AWS BAA in AWS Artifact (`deploy/aws.md`). Optional: S3 Object Lock for the access-log exports (needs a new bucket with Object Lock on); the sidecar
  copies everything to one container today.
- Stage 7 (web portal) and 3c/3d (`multi-user-sync-plan.md` §5). The browser client spike lives on the local branch
  `claude/web-client-spike` (not pushed); its rule-off change is already on master through D334.

## Rules that cost time before

- Work in a fresh clone on C: (`C:\Dev\Olympus_2`); the D: drive is flaky. Never touch
  `%APPDATA%\Olympus\Olympus2`.
- Fetch master before the merge; take the next free version (`Olympus_2.csproj` and both strings in `Packaging/macOS/Info.plist`; a test checks they match) and D number then. Another
  thread merges often.
