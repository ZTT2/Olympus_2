# Speed plan (December 2026)

The full plan with measurements is the Claude Doc "Olympus speed plan". This file is the handoff: what was built, how to
measure, and what is left.

## How to measure

Build Release, then run the explicit harness one class at a time:

    dotnet Tests/Olympus_2.Tests/bin/Release/net10.0/Olympus_2.Tests.dll -explicit only -parallel none -diagnostics -class Olympus_2.Tests.Perf.SpeedPlanTests
    dotnet Tests/Olympus.Simulation.Tests/bin/Release/net10.0/Olympus.Simulation.Tests.dll -explicit only -parallel none -diagnostics -class Olympus.Simulation.Tests.Perf.SimRadSpeedTests

`SpeedPlanTests` uses the 3,000-unit stress database: start-up schema step, each main page's open time (total, and the
part left on the UI thread), each Dashboard chart's read, the QC Lens read step by step, DICOM window/level and MPR.
Profile with `dotnet-trace collect --profile dotnet-sampled-thread-time`.

## Built (version 2.108.0)

Numbers are from a 4-core Linux cloud box (2-3x slower than the Windows PC), 3,000 units.

| Area | Change | Before | After |
|---|---|---|---|
| Dashboard | Every read runs on the pool (`Loading.RunHeavy`) | 1.2 s on the UI thread | ~0 ms on the UI thread |
| Dashboard | QC charts counted per day and status in SQL (`DashboardCharts.QcRecords`) | 640 ms | 100 ms |
| QC page | QC Lens and site list read on the pool | 1.1 s on the UI thread | ~0 ms |
| QC page | Last-recorded day per check by index seek, not a GROUP BY over every record | | |
| Equipment Manager | Register extras on the pool; site grid's Units column counted once per change (was sites x units per render) | 554 ms on the UI thread | 62 ms |
| Start-up | `PublishReadyToRun` for published builds (cold JIT was most of start-up) | | |
| Start-up | Launch update check skipped when one found nothing in the last hour (`last-launch-update-check.txt` in the data folder) | up to 3 s | 0 |
| Indexes | `IX_TestSessions_Status`, `IX_QcRecords_Review` (partial), `IX_QcRecords_Unit`, `IX_QcRecords_Date` | | |
| Shielding | A site's verifications in one query instead of one per design | | |
| Drawing | Pens, brushes and typefaces cached in custom-drawn controls (`Controls/DrawingCache.cs`) | | |
| DICOM viewer | Window/level: one 32-bit store per pixel from a lookup table, parallel for large frames, buffer reused per drag step | | 24 ms per step on a 3000 x 3000 frame |
| Sim Rad | Projector exp no longer inlined (AVX-SSE penalty); `FastFloor` in FBP loops. Image bit-identical | mesh head CT 100 s | 40 s |

## Left (Later)

- QC Lens standing of every unit is still ~700 ms (off the UI thread): it reads two weeks of records of every check.
- Equipment Manager's main load stays on the UI thread: `Reveal` needs the lists right after the page opens.
- Failed-results Dashboard charts ~220 ms; Units by Work State ~150 ms (off the UI thread).
- Sim Rad: check the voxel projector for the same exp penalty; mesh ray tracing is the rest of the time.
- List virtualisation sweep: the long lists checked (QC Lens) already virtualise; others not audited.
