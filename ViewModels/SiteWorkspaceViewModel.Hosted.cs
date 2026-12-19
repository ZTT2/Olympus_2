using System;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;

namespace Olympus_2.ViewModels;

/// <summary>
/// Work that runs inside the hub's record area instead of over another page (SWS-03, SWS-04): the testing screen (Start Test,
/// Open Test, Continue a draft) and the visit survey (Start Visit). The record's header stays, the tabs give way to the hosted
/// screen, and a "Back to …" crumb above it closes it the way its own Close does (asking about unsaved changes). Closing,
/// saving or completing returns to the same record and tab. Other pages can host their large editors here too with
/// <see cref="HostInRecord"/> (the dose report editor, DOS-06).
/// </summary>
public sealed partial class SiteWorkspaceViewModel
{
    /// <summary>The screen shown in the record area (a TestSessionEditorViewModel, a SiteSurveyViewModel, …); null for the tabs.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsHostingEditor), nameof(ShowsTabs), nameof(IsOverview), nameof(IsList), nameof(IsReferenceModel), nameof(IsQc),
        nameof(QcContent), nameof(IsHostedUnitTab))]
    private object? _hostedEditor;

    /// <summary>The hosted screen has its own Back (an editor frame, DOS-06): the crumb above it is hidden.</summary>
    [ObservableProperty] private bool _hostedHasOwnBack;

    /// <summary>The crumb above the hosted screen ("Back to GE Revolution").</summary>
    [ObservableProperty] private string _hostedBackText = string.Empty;

    private Action? _hostedBack;

    /// <summary>A screen is hosted in the record area: the tree, the tabs and the record's actions wait until it closes.</summary>
    public bool IsHostingEditor => HostedEditor is not null;

    /// <summary>The tab row is shown (no hosted screen).</summary>
    public bool ShowsTabs => !IsHostingEditor;

    /// <summary>
    /// Shows <paramref name="editor"/> (a view model the app's view locator finds a view for) in the record area under a
    /// "<paramref name="backText"/>" crumb; the crumb runs <paramref name="back"/>, which must end with <see cref="EndHosting"/>
    /// (directly or through the editor's own close). For DOS-06: the dose report editor in its EditorFrame.
    /// </summary>
    public void HostInRecord(object editor, string backText, Action back, bool ownBack = false)
    {
        _hostedBack = back;
        HostedBackText = backText;
        HostedHasOwnBack = ownBack;
        HostedEditor = editor;
    }

    /// <summary>The hosted screen closed: the record's tabs come back as they were.</summary>
    public void EndHosting()
    {
        _hostedBack = null;
        HostedEditor = null;
    }

    /// <summary>The crumb (and Esc in the screen itself): the hosted screen's own Close.</summary>
    [RelayCommand]
    private void BackFromHosted()
    {
        if (_hostedBack is { } back) back();
        else EndHosting();
    }

    // ------------------------------------------------------------------ Focus mode of the hosted testing screen

    /// <summary>The hosted testing screen is on the shell's Focus mode layer (Focus mode on): the record area shows nothing meanwhile.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(InlineHostedEditor))]
    private bool _hostedOnFocusLayer;

    /// <summary>What the record area shows: the hosted screen, unless Focus mode moved it onto the shell's layer.</summary>
    public object? InlineHostedEditor => HostedOnFocusLayer ? null : HostedEditor;

    partial void OnHostedEditorChanged(object? oldValue, object? newValue)
    {
        if (oldValue is TestSessionEditorViewModel old)
        {
            old.PropertyChanged -= OnHostedEditorPropertyChanged;
            FocusLayer.Shared.Clear(old);
        }

        if (newValue is TestSessionEditorViewModel editor) editor.PropertyChanged += OnHostedEditorPropertyChanged;
        SyncHostedFocus();
        OnPropertyChanged(nameof(InlineHostedEditor));
    }

    private void OnHostedEditorPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(TestSessionEditorViewModel.IsFocusMode) or nameof(TestSessionEditorViewModel.CanUseFocusMode)) SyncHostedFocus();
    }

    /// <summary>Focus mode on in the hosted testing screen: the screen moves onto the shell's layer; off: it comes back here.</summary>
    private void SyncHostedFocus()
    {
        var focused = HostedEditor is TestSessionEditorViewModel { IsFocusMode: true, CanUseFocusMode: true };
        if (focused) FocusLayer.Shared.Show(HostedEditor!);
        else FocusLayer.Shared.Clear(HostedEditor);
        HostedOnFocusLayer = focused;
    }

    /// <summary>The testing screen of the hub's tests (UnitTestingViewModel.EditorHost): shown in the record area, under the record.</summary>
    private void HostTestEditor(TestSessionEditorViewModel? editor)
    {
        if (editor is null)
        {
            EndHosting();
            return;
        }

        HostInRecord(editor, "Back to " + RecordTitle, () => editor.CancelCommand.Execute(null));
    }

    // ------------------------------------------------------------------ tests (SWS-03)

    /// <summary>Ctrl+T and a unit's primary: Start Test on the unit on screen (not a retired one), in the hub.</summary>
    [RelayCommand]
    private void StartTest()
    {
        if (IsHostingEditor || _record is not { Unit: { IsRetired: false, id: { } unitId } unit, Site.IsArchived: false } r) return;
        if (Draft is { } draft && AskAboutDraft(draft, unit, unitId, r.Site)) return;   // a saved draft is continued, not lost (item 27)
        UnitTabs.Testing.StartNewTest(unitId);   // runs once the unit's tests are read
        UnitTabs.UseTestingUnit(unit, r.Site);
    }

    /// <summary>The account may start a test (Start Test shows on the Units list, a unit's details pane and its Tests tab).</summary>
    private static bool CanStartTest => ClientAccess.CanTest(GlobalConfig.currentUser);

    /// <summary>
    /// Start Test on a unit of the Units list (its row or details pane): opens the unit's record, then its testing screen once
    /// the record is on screen (as a hand-off's Start Test does).
    /// </summary>
    internal void StartTestOn(Units unit)
    {
        if (IsHostingEditor || unit.IsRetired || unit.SiteID is not { } siteId || unit.id is not { } unitId) return;
        _pendingStart = ((siteId, unitId), null);
        _pendingSign = false;
        Show(siteId, unitId);
        RunPendingStart();
    }

    /// <summary>Continue Draft on a unit of the Units list: opens the unit's record and resumes its draft in one click.</summary>
    internal void ContinueDraftOn(Units unit, WorkspaceDraft draft)
    {
        if (IsHostingEditor || unit.IsRetired || unit.SiteID is not { } siteId || unit.id is not { } unitId) return;
        _pendingStart = ((siteId, unitId), draft.SessionId);
        _pendingSign = false;
        Show(siteId, unitId);
        RunPendingStart();
    }

    /// <summary>Open Test (a Tests row, its details pane): the test in the hub's testing screen.</summary>
    private void OpenTest(WorkspaceSession s)
    {
        if (IsHostingEditor || _record is not { } r || s.Session.Id is not { } sessionId || s.Unit.id is not { } unitId) return;
        UnitTabs.Testing.RevealSession(unitId, sessionId, open: true);
        UnitTabs.UseTestingUnit(s.Unit, r.Site);
    }

    /// <summary>A hand-off's Open Test (SiteWorkspaceRequest.OpenTest): the unit's test session in the hub's testing screen.</summary>
    private void OpenTestSession(int unitId, int sessionId)
    {
        if (IsHostingEditor || _record is not { Unit: { } unit } r || unit.id != unitId) return;
        UnitTabs.Testing.RevealSession(unitId, sessionId, open: true);
        UnitTabs.UseTestingUnit(unit, r.Site);
    }

    /// <summary>
    /// Sign… (a Tests row, its details pane, a hand-off from the Dashboard's "Sign the report"): the unit's tests run the check
    /// before signing and Sign Test over the hub, or Request Review… when the practice's peer review comes first.
    /// </summary>
    private void SignTest(WorkspaceSession s)
    {
        if (IsHostingEditor || _record is not { } r || s.Session.Id is not { } sessionId || s.Unit.id is not { } unitId) return;
        SignTestSession(s.Unit, r.Site, unitId, sessionId);
    }

    /// <summary>A hand-off's Sign… (SiteWorkspaceRequest.SignTest): the unit's test session signed over the hub.</summary>
    private void SignPendingTest(int unitId, int sessionId)
    {
        if (IsHostingEditor || _record is not { Unit: { } unit } r || unit.id != unitId) return;
        SignTestSession(unit, r.Site, unitId, sessionId);
    }

    private void SignTestSession(Units unit, Sites site, int unitId, int sessionId)
    {
        UnitTabs.Testing.SignSession(unitId, sessionId);
        UnitTabs.UseTestingUnit(unit, site);
    }

    /// <summary>A completed test that is not signed yet and an account that may sign: Sign… shows on its row and details pane.</summary>
    private static bool OffersSign(WorkspaceSession s) =>
        s.Session is { IsComplete: true, IsSigned: false, HasNewerRules: false } && !s.Unit.IsRetired
        && ClientAccess.CanEdit(GlobalConfig.currentUser) && Permissions.Allows(Permission.SignTests);

    /// <summary>The unit's newest draft (the Overview's "Draft in progress" strip); null when it has none.</summary>
    public WorkspaceDraft? Draft => _record is { Unit: not null } r ? r.Drafts.FirstOrDefault() : null;

    /// <summary>The strip's text ("Draft in progress · Started 2026-12-01 by Dana Reyes · 12 / 30 done"); null hides it.</summary>
    public string? DraftStripText => Draft is { } d ? "Draft in progress · " + d.Text : null;

    /// <summary>The strip's Continue: the draft in the testing screen.</summary>
    [RelayCommand]
    private void ContinueDraft()
    {
        if (IsHostingEditor || _record is not { Unit: { } unit } r || Draft is not { } draft) return;
        UnitTabs.Testing.RevealSession(draft.UnitId, draft.SessionId, open: true);
        UnitTabs.UseTestingUnit(unit, r.Site);
    }

    // ------------------------------------------------------------------ the visit (SWS-04)

    /// <summary>
    /// Ctrl+Shift+V and a site's primary: Start Visit, the survey of the site, in the record area: first Choose units (the due
    /// units ticked), then the units on its rail with the unit's test beside them, then Finish with Sign All, the visit report
    /// and the visit's travel. Closing it returns to the site.
    /// </summary>
    [RelayCommand]
    private void StartVisit()
    {
        if (IsHostingEditor || _record is not { Unit: null, Site.IsArchived: false } record) return;
        if (!ClientAccess.CanEdit(GlobalConfig.currentUser)) return;
        var survey = new SiteSurveyViewModel(Dialog, record.Site, closed: () =>
        {
            EndHosting();
            ReloadRecord();
        }, chooseUnits: true);
        survey.PageClose = () => { };
        HostInRecord(survey, "Back to " + (record.Site.Name ?? "the site"), () => survey.CloseCommand.Execute(null));
    }
}
