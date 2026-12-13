# Handoff: multi-user sync, pilot readiness (living document)

**Updated** 12 Dec 2026 by Claude (thread "Finish the sync server for pilot"). Read this first when you pick up sync work.

## State

- **Code: done through Stage 6.** P, 1c, 2-finish, 1d (SQLCipher), 3a, 3b, 4, 5, the restore marker, 6-prep (idle
  lock, access-log retention, service identity), the Stage 6 guide and tooling, and the four risks of 8 Dec are on
  master. Details: `multi-user-sync-plan.md` §5 and §8.
- **Hosting: Azure** (D334). Exact steps for the owner: `deploy/azure.md`. Server runbook: `deploy/README.md`. Pilot
  week and rollout: `deploy/pilot.md`. HIPAA rows: `deploy/hipaa-review-checklist.md`.
- **Encrypted-install rule: off** everywhere (owner, 12 Dec 2026; D334). Service default false, compose passes
  `SYNC_REQUIRE_ENCRYPTED_INSTALLATIONS=false`. Desktops still encrypt their own database (D148).
- **Reviews:** the conflict resolver and the access matrix had Opus-class reviews in Stage 2 and are unchanged since.
  Review them again if either changes.

## Waiting on the owner (nothing in the repository can do these)

1. `deploy/azure.md` steps 1-7: account and BAA evidence, VM, storage account, DNS, Docker.
2. `deploy/README.md` *First deployment* and `check-tls.sh`.
3. `deploy/pilot.md`: the pilot copy, three computers, one week.

## Open, after the pilot

- Immutability for the access-log exports needs its own container (Azure sets the policy per container); the sidecar
  copies everything to one container today.
- Stage 7 (web portal) and 3c/3d (`multi-user-sync-plan.md` §5). The browser client spike lives on the local branch
  `claude/web-client-spike` (not pushed); its rule-off change is already on master through D334.

## Rules that cost time before

- Work in a fresh clone on C: (`C:\Dev\Olympus_2`); the D: drive is flaky. Never touch
  `%APPDATA%\Olympus\Olympus2`.
- Fetch master before the merge; take the next free version (only `Olympus_2.csproj`) and D number then. Another
  thread merges often.
