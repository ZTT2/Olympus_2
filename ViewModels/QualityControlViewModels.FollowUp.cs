using System;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.Testing;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>An out-of-range record's follow-up (QC-05): Log follow-up, or the follow-up it already has.</summary>
public sealed partial class QcHistoryRow
{
    /// <summary>The follow-up logged from this record, or null.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasFollowUp), nameof(CanLogFollowUp), nameof(HasFollowUpRow))]
    [NotifyCanExecuteChangedFor(nameof(OpenFollowUpCommand))]
    private int? _followUpId;

    public bool HasFollowUp => FollowUpId is not null;

    /// <summary>Staff log a follow-up from a value outside its range that has none yet.</summary>
    public bool CanLogFollowUp => _owner?.CanEdit == true && IsFail && FollowUpId is null;

    /// <summary>The row's follow-up line shows (Log follow-up, or Follow-up logged).</summary>
    public bool HasFollowUpRow => CanLogFollowUp || HasFollowUp || CanOpenServiceCall || HasServiceCall;

    [RelayCommand]
    private Task LogFollowUp() => _owner?.LogFollowUpAsync(this) ?? Task.CompletedTask;

    /// <summary>Opens the follow-up in the Site Workspace (its Follow-ups tab).</summary>
    [RelayCommand(CanExecute = nameof(CanOpenFollowUp))]
    private void OpenFollowUp() => _owner?.OpenFollowUp(this);

    private bool CanOpenFollowUp() => HasFollowUp && SiteWorkspaceNavigator.IsAvailable;
}

public partial class QualityControlViewModel
{
    /// <summary>Log follow-up (QC-05): a follow-up linked to the record, written off the UI thread; the row then shows it.</summary>
    internal async Task LogFollowUpAsync(QcHistoryRow row)
    {
        if (!row.CanLogFollowUp) return;
        var id = 0;
        if (await TryAsync("QC", () => Loader.Heavy(() => id = TestIssues.OpenForQcRecord(row.Record.Id, DateTime.Now)),
                "Follow-up logged. It is on the Follow-ups page.", "Could not log the follow-up."))
            row.FollowUpId = id;
    }

    /// <summary>The row's follow-up in the Site Workspace, with the return chip back to QC.</summary>
    internal void OpenFollowUp(QcHistoryRow row)
    {
        if (row.FollowUpId is not { } issueId || SelectedSite?.SiteID is not { } siteId) return;
        SiteWorkspaceNavigator.Open(SiteWorkspaceRequest.FollowUp(siteId, row.Record.UnitId, issueId));
    }
}
