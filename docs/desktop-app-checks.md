# Checking work in the running app — Desktop only

Read this only when `CLAUDE.md` §5 sends you here: you are about to run the dev build to
check behaviour the tests can't reach. The rules on when to run the app, how to launch it
and the standing sign-in permission are in `CLAUDE.md` §5; this file holds the detail.

## Getting Olympus in front

- Launch from Rider's Run button (just left of the bug icon, top right). The computer-use
  `open_application` call can start a second copy of Olympus, so don't use it on Olympus.
- If an access approval leaves the desktop in front of Olympus, stop and re-run from Rider.
- If PowerToys Command Palette, Notepad or the desktop sits in front: click into Olympus,
  or call `open_application` on Rider.
- Close the app when the check is done, so the next command-line build isn't locked.

## Test accounts

Dev database, no forced password change; the shared password is in the working notes
(`claude/olympus-working-notes.md`, not in this repo).

| Username | Access |
|---|---|
| `test.physicist` | Physicist |
| `client.provtest` | Prov Test |
| `client.pic` | Providence Imaging Center |
| `client.both` | both sites |
| `client.none` | no sites |

## Demonstration data

Admin › Demonstration Data adds 17 DEMO- units, 11 reference models and about 67 completed
tests, plus test equipment, signatures, follow-ups, QC, dosimetry, contacts, calendar
tasks, shielding designs and verifications. Remove deletes exactly those.
