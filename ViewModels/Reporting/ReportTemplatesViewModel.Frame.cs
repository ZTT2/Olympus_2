using System.Collections.Generic;
using System.ComponentModel;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Controls;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Services;
using Olympus_2.Views;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// The Report Templates page in two modes (RPT-01, RPT-02): the grouped template list, and the designer of one open template
/// version inside the shared editor frame (Back to templates, name, state pill, save state, ⋯ with the version actions, Undo and
/// Redo, the problems pill, Preview and Publish). Opening a version row opens the designer; Back saves the draft and goes back to
/// the list. List results show as toasts and a read-only version gets an info banner (RPT-03).
/// </summary>
public partial class ReportTemplatesViewModel
{
    /// <summary>The Back button's text in the editor frame.</summary>
    public string BackText => "Templates";

    /// <summary>The page's lead line in list mode.</summary>
    public string Lead => "The layouts of test reports. Open a version to design it, then publish it so a release can use it.";

    /// <summary>The open version's state as the frame's pill says it: "Draft", "Published v2", "Retired v1".</summary>
    public string OpenStateText => OpenState switch
    {
        "" => string.Empty,
        SuiteStates.Draft => "Draft",
        var state => List.SelectedVersion?.Version.VersionNumber is { } n ? $"{state} v{n}" : state,
    };

    /// <summary>The state pill's tone: Info for a draft, Ok for published, Neutral for retired.</summary>
    public string OpenStateTone => OpenState switch
    {
        SuiteStates.Draft => StatusBadgeCell.Info,
        SuiteStates.Published => StatusBadgeCell.Ok,
        _ => StatusBadgeCell.Neutral,
    };

    /// <summary>The read-only version's info banner, with its one action (New draft from v3); null (hidden) for a draft or nothing open.</summary>
    public string? ReadOnlyBanner => IsReadOnly ? ReadOnlyNote : null;

    /// <summary>The banner's action: "New draft from v3".</summary>
    public string NewDraftFromText => $"New draft from {List.SelectedVersion?.ShortLabel ?? "this version"}";

    /// <summary>True when the open version is a draft (Delete draft is offered) or published (Retire is offered).</summary>
    public bool OpenIsDraft => OpenState == SuiteStates.Draft;

    /// <summary>True when the open version is published (Retire is offered in the ⋯ menu).</summary>
    public bool OpenIsPublished => OpenState == SuiteStates.Published;

    /// <summary>True while the Comparison panel shows beside the canvas (opened by Compare… in the ⋯ menu).</summary>
    [ObservableProperty] private bool _isComparing;

    /// <summary>The designer tab shown: 0 Design, 1 Preview (Preview F5 switches to it).</summary>
    [ObservableProperty] private int _designerTab;

    private void RaiseFrameTexts()
    {
        OnPropertyChanged(nameof(OpenStateText));
        OnPropertyChanged(nameof(OpenStateTone));
        OnPropertyChanged(nameof(ReadOnlyBanner));
        OnPropertyChanged(nameof(NewDraftFromText));
        OnPropertyChanged(nameof(OpenIsDraft));
        OnPropertyChanged(nameof(OpenIsPublished));
    }

    /// <summary>List results ("Draft deleted.", "Published as version 3.", refusals) show as a toast, not as a line over the canvas (RPT-03).</summary>
    private void OnListMessage(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(VersionListViewModel.Message) || string.IsNullOrWhiteSpace(List.Message)) return;
        UserNotices.Info(Title, List.Message);
    }

    /// <summary>Open (a version row, Enter or a double click): opens that template version in the designer.</summary>
    [RelayCommand]
    private void OpenVersion(TemplateVersionRow? row)
    {
        if (row is null) return;
        List.OpenVersion(row);
        if (Designer is null && List.SelectedVersion is not null) LoadDesigner();
        DesignerTab = 0;
    }

    /// <summary>Back (the frame's Back, or Esc): saves the open draft and goes back to the template list; a refused save stays in the designer.</summary>
    [RelayCommand]
    private void Back()
    {
        if (Designer is null) return;
        IsComparing = false;
        List.CloseDiff();
        List.SelectedVersion = null;
        if (Designer is null) List.Reload();
    }

    /// <summary>New draft (a template row's ⋯): starts an empty draft of the template and opens it.</summary>
    [RelayCommand]
    private void NewDraftOf(TemplateGroup? group)
    {
        if (group is null || List.NewDraftOf(group) is not { } draft) return;
        OpenVersion(draft);
    }

    /// <summary>Delete template (a template row's ⋯): deletes the template after confirmation (one with a published version is kept).</summary>
    [RelayCommand]
    private async Task DeleteTemplateOfAsync(TemplateGroup? group)
    {
        if (group is null) return;
        List.SelectTemplate(group);
        await List.DeleteTemplateAsync();
    }

    /// <summary>
    /// Reissue Signed Reports… (a template row's ⋯, B3.11): the template's signed reports made with an older version, reissued with its newest
    /// published version as amendments. Needs the right to sign and amend tests.
    /// </summary>
    [RelayCommand]
    private async Task ReissueReportsOfAsync(TemplateGroup? group)
    {
        if (group is null) return;
        if (!Models.Permissions.Allows(Models.Permission.SignTests))
        {
            UserNotices.Info(Title, Models.Permissions.SignRefusal);
            return;
        }

        var template = group.Template;
        (Models.Reporting.ReportTemplateVersion? Target, List<Models.Reporting.ReissueCandidate> Rows)? read = null;
        var failure = await AttemptAsync(async () => read = await Task.Run(() =>
            (Models.Reporting.ReportReissue.Target(template.Id), Models.Reporting.ReportReissue.Candidates(template.Id))), "Couldn't read the template's signed reports.");
        if (failure is not null || read is not { } found)
        {
            UserNotices.Info(Title, failure ?? "Couldn't read the template's signed reports.");
            return;
        }

        var dialog = new ReissueReportsViewModel(Dialog, template, found.Target, found.Rows);
        Dialog.CreateDialog(dialog).WithSuccessCallback(_ =>
        {
            if (dialog.ResultText is { } text) UserNotices.Info(Title, text);
        }).Show();
    }

    /// <summary>Delete (a draft row, or Del on it): deletes the draft after confirmation.</summary>
    [RelayCommand]
    private Task DeleteDraftRowAsync(TemplateVersionRow? row) => row is null ? Task.CompletedTask : List.DeleteDraftRowAsync(row);

    /// <summary>New draft from (a published or retired row, the read-only banner, or the frame's ⋯): copies it into the draft and opens it.</summary>
    [RelayCommand]
    private async Task NewDraftFromRowAsync(TemplateVersionRow? row)
    {
        row ??= List.SelectedVersion;
        if (row is null || await List.NewDraftFromRowAsync(row) is not { } draft) return;
        OpenVersion(draft);
    }

    /// <summary>Delete draft (the frame's ⋯): deletes the open draft after confirmation and goes back to the list.</summary>
    [RelayCommand]
    private async Task DeleteOpenDraftAsync()
    {
        if (List.SelectedVersion is not { State: SuiteStates.Draft } row) return;
        await List.DeleteDraftRowAsync(row);
    }

    /// <summary>Retire (the frame's ⋯): retires the open published version after confirmation; the frame's pill follows.</summary>
    [RelayCommand]
    private async Task RetireOpenAsync()
    {
        await List.RetireAsync();
        RaiseFrameTexts();
    }

    /// <summary>Compare… (the frame's ⋯): shows the Comparison panel beside the canvas.</summary>
    [RelayCommand]
    private void ShowCompare() => IsComparing = true;

    /// <summary>Closes the Comparison panel and its diff.</summary>
    [RelayCommand]
    private void CloseCompare()
    {
        IsComparing = false;
        List.CloseDiff();
    }

    /// <summary>Preview (F5): shows the Preview tab and renders the report again on the chosen test session.</summary>
    [RelayCommand]
    private async Task PreviewAsync()
    {
        if (Designer is not { } designer) return;
        DesignerTab = 1;
        if (designer.Preview.RefreshPreviewCommand.CanExecute(null)) await designer.Preview.RefreshPreviewCommand.ExecuteAsync(null);
    }
}
