# Olympus Backlog

Living list of bugs, layout errors and wanted changes. Written by the user, triaged and
worked by agents. Finished items live in [backlog-archive.md](backlog-archive.md).

## How to use this file (agents: read this block first)

1. **Read only the sections you need.** `grep -n "^### " docs/backlog.md` lists every entry.
   Read **Inbox** and **Open**; read **Parked** only when asked.
2. **Triage the Inbox.** Turn each raw line into a full entry under **Open** (next free ID
   for its Kind, e.g. `LAY-015`). Keep the user's wording in `Observed` / `Expected`.
   **Never invent expected behaviour, acceptance or repro steps**: if a mandatory field is
   unknown, put the question in `Notes` as `ASK:` and leave `Status: inbox`.
3. **Name things with the glossary** (`glossary.md`): `Area` is a glossary section name,
   `Where` uses exact on-screen labels. Locate code with `grep` on those labels.
4. **Plan from Open.** Group entries by `Area` and `Depends`, size each with the
   `CLAUDE.md` §0c tiers (`Size`), and propose batches. Do not start work the user has not
   asked for. Several entries touching the same file belong in one batch.
5. **Update `Status` as you go**; never delete an entry. On the green build set
   `Status: fixed (<short hash>)`. Only the user sets `verified`.
6. **Archive:** when an entry is `verified` (or `wontfix`), move the whole entry to
   `docs/backlog-archive.md` (newest first) in the same commit as the change.
7. **Keep it small.** Append or edit only the affected entries; never reflow the file.

### Entry format

```md
### LAY-014 · Settings: Save button clipped at 1280 px width
- Kind: BUG | LAY | CHG | ADD | REM
- Status: inbox | open | planned | in-progress | fixed (hash) | verified | parked | wontfix
- Priority: P1 blocks work · P2 annoying · P3 polish
- Area: <glossary section, e.g. Accounts and access>
- Where: <page › tab › control, exact on-screen labels>
- Observed: <what happens now>
- Expected: <what should happen; for ADD/CHG the wanted behaviour and why>
- Repro: <numbered steps, or "always">
- Evidence: <screenshot path, log line, build/commit>
- Acceptance: <checkable: how we know it is done>
- Size: small | medium | large      (agent fills in)
- Depends: <IDs>
- Notes: <decisions, rejected ideas, `ASK:` questions for the user>
```

- **Kinds:** `BUG` broken behaviour · `LAY` layout or visual error · `CHG` change something
  that exists · `ADD` new feature · `REM` remove something. ID = Kind + 3-digit number,
  numbered per Kind, never reused.
- **Mandatory:** Kind, Status, Where, and Observed (BUG/LAY) or Expected (CHG/ADD/REM).
  Everything else may be blank; blank is better than guessed.
- **Priority** defaults to P2 when unstated.

---

## Inbox

Raw notes, no format needed. One line each; add a screenshot path if you have one.

<!-- e.g. - login screen: button overlaps footer at small window  (C:\shots\login.png) -->

## Open

Ordered by priority, then ID.

### LAY-001 · EXAMPLE (delete this entry once a real one exists): Save button clipped
- Kind: LAY
- Status: open
- Priority: P2
- Area: App structure
- Where: Dialog › Unit editor › Save button
- Observed: At a 1280 px wide window the Save button is cut off at the right edge.
- Expected: Save is fully visible and reachable at 1280 px.
- Repro: 1. Resize the window to 1280 px. 2. Equipment Manager › Add unit.
- Evidence:
- Acceptance: Save and Cancel fully visible at 1280 px and at maximised size.
- Size: small
- Depends:
- Notes:

## Parked / won't do

One line each with the reason, e.g. `- ADD-004 · Dark-mode logo: parked until OLY-31 lands`.
