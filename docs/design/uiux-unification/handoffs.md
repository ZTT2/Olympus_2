# UI/UX unification: handoff notes

One section per worktree. A worker that stops before its page is finished writes here: what is done, what is half-done, the exact next step, and any trap. The next worker reads its section first.

## uix-test-suites (Test Suites)

- **TST-09, left for the Site Workspace hand-off.** The Try draft on unit side sheet is done (scope chip, modality only, recent first). Not done: after the trial run, name the unit with **Open in Site Workspace** (S9). Next step once the SWS hand-off exists: in `SuiteDraftViewModel.CloseTrySheet` (`ViewModels/Designer/SuiteDraftViewModel.TryOnUnit.cs`) keep the chosen `Units` and, when the trial dialog closes, offer a toast or a line in the frame's message with the hand-off command for that unit.
- **TST-05, not started.** Partial re-evaluation. Today every edit re-validates the whole draft after 300 ms (`SuiteDraftViewModel` validation pause) and recomputes every test's sample (`SuiteSampleResults`). Next step: use `SuiteFormulaGraph` to find the edited test and its readers, recompute only those samples, validate the edited test at once and the whole suite on save and publish (Publish already calls `EnsureValidated`), and show a "checking" pill on outline rows still waiting. Trap: `EnsureValidated` is relied on before every screen change (D129), so whole-suite validation must still run there.
