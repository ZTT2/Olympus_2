using System.Collections.Generic;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.Testing;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

// QC-05: a follow-up logged from an out-of-range QC value says where it came from ("From QC: Water CT number 7.2 HU on 2026-12-08")
// and links back to the unit's QC in the Site Workspace.
public partial class FollowUpsViewModel
{
    /// <summary>The QC record the selected follow-up was logged from, or null (a test's or a verification's follow-up).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasQcSource), nameof(QcSourceText))]
    [NotifyCanExecuteChangedFor(nameof(OpenQcRecordCommand))]
    private QcFollowUpSource? _qcSource;

    public bool HasQcSource => QcSource is not null;

    /// <summary>"From QC: Water CT number 7.2 HU on 2026-12-08".</summary>
    public string? QcSourceText => QcSource?.Text;

    private int _qcSourceRequest;

    /// <summary>Reads where the selected follow-up came from when it is not a test's (SessionID 0), off the UI thread.</summary>
    private async Task LoadQcSourceAsync(IssueRow? row)
    {
        var request = ++_qcSourceRequest;
        QcSource = null;
        if (row is not { Issue.SessionId: 0 }) return;
        var issueId = row.Issue.Id;
        IReadOnlyDictionary<int, QcFollowUpSource>? sources = null;
        if (await AttemptAsync(async () => sources = await Loader.Heavy(() => TestIssues.QcSources(new[] { issueId }))) is not null) return;
        if (request != _qcSourceRequest || sources is null) return;
        QcSource = sources.TryGetValue(issueId, out var source) ? source : null;
    }

    /// <summary>The link back: the unit's QC tab in the Site Workspace, where the record is in its check's history.</summary>
    [RelayCommand(CanExecute = nameof(CanOpenQcRecord))]
    private void OpenQcRecord()
    {
        if (QcSource is not { } source || Selected is not { SiteId: { } siteId } || siteId <= 0) return;
        SiteWorkspaceNavigator.Open(SiteWorkspaceRequest.Unit(siteId, source.UnitId, WorkspaceTabKind.Qc)
            with { ReturnLabel = $"Follow-ups · {OpenCount} open" });
    }

    private bool CanOpenQcRecord() => QcSource is not null && SiteWorkspaceNavigator.IsAvailable;
}
