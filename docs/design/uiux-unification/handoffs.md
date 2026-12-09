# UI/UX unification: handoff notes

One section per worktree. A worker that stops before its page is finished writes here: what is done, what is half-done, the exact next step, and any trap. The next worker reads its section first.

## Equipment Manager (uix-equipment-manager)
- Done: EQM-01/02/03/05/06/08/09/10 (unit register, filter bar, bulk changes, status words, footer order, Ctrl+N). Left: EQM-07 (testing screen virtualisation), EQM-04 blocked on the hub.
- Hand-off: register rows call the existing `SiteWorkspaceNavigator.Open(siteId, unitId)` (no stub). The lead rewires it to the hub's "Open in Site Workspace" API (tab/row/sheet + return chip) in one place: `IEquipmentRegisterHost.OpenInSiteWorkspace` in `ViewModels/EquipmentManagerViewModel.Register.cs`.
- Older site view (site band, units pane, unit tabs, testing dialog) is untouched and reachable via the row menu "Show Unit Tabs" / All Sites returns to the register. Delete it (and the guide's site-view sections) once the hub has SWS-02..04 (EQM-04).
- F2 opens the old unit editor dialog; swap to the hub's unit side sheet when it exists. Ctrl+Enter (open site in hub) not bound: `KeyMap.OpenInHubOrConfirm` is still reserved.
- `UnitStatusWord` (Models/Testing) is meant to be shared by the hub and Dashboard lists (S5 words).
