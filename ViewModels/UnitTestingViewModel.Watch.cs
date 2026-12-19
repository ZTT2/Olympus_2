using System;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models.Testing;
using Olympus_2.Services.Sync;

namespace Olympus_2.ViewModels;

/// <summary>Watch Live… on a colleague's test in progress in the unit's test list (B4.20, <see cref="LiveWatch"/>).</summary>
public partial class UnitTestingViewModel
{
    /// <summary>Set while the watching dialog is being opened; makes it read-only and a live view.</summary>
    private string? _watchWho;

    /// <summary>Why the selected test can't be watched live, or null. A check that could not be made counts as a reason.</summary>
    private string? WatchProblem()
    {
        if (SelectedSession is not { } session) return "Select a test in progress first";
        if (SyncSettings.ServerAddress(GlobalConfig.ConnectionString) is null) return "Live watching needs the sync server to be set up.";
        string? problem = null;
        return Attempt(() => problem = LiveWatch.Refusal(GlobalConfig.currentUser, session, _reviewerRule), "Could not check this test.") ?? problem;
    }

    /// <summary>The selected test is a colleague's test in progress that this account may watch.</summary>
    public bool CanWatchLive => WatchProblem() is null;

    public string WatchLiveTip => WatchProblem() ?? "Open this test read-only and see the readings as they sync";

    [RelayCommand]
    private void WatchLive()
    {
        if (!CanWatchLive || SelectedSession is not { Id: { } id }) return;
        TestSession? fresh = null;
        if (!Try("Watch Live", () => fresh = TestManager.GetSession(id), failure: "Could not read the test.") || fresh is null) return;
        _watchWho = string.IsNullOrWhiteSpace(fresh.Physicist) ? "a colleague" : fresh.Physicist;
        try { OpenEditor(fresh); }
        finally { _watchWho = null; }
    }
}
