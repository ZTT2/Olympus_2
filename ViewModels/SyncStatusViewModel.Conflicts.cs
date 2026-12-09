using System;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Services;
using Olympus_2.Services.Sync;

namespace Olympus_2.ViewModels;

/// <summary>
/// The sync status flyout's conflict actions (SHL-06): Keep, Use This Version (a lost change), Rename (a duplicate site or unit)
/// and Open (the site or unit in the Site Workspace), in place, through the Sync Conflicts card's own logic
/// (<see cref="SyncConflictsViewModel"/>), so the flyout and the card never differ. After each action the list is read again.
/// </summary>
public sealed partial class SyncStatusViewModel
{
    private SyncConflictsViewModel? _conflictActions;

    /// <summary>
    /// The question before Use This Version (title, message, action label, what to do on yes). The shell sets its dialog; without
    /// one (tests) the answer is yes.
    /// </summary>
    public Action<string, string, string, Action> Confirm { get; set; } = (_, _, _, yes) => yes();

    /// <summary>All conflicts and devices: the full Sync Conflicts card (Administration, or Settings); set by the shell.</summary>
    public Action? OpenAllConflicts { get; set; }

    [RelayCommand]
    private void ShowAllConflicts() => OpenAllConflicts?.Invoke();

    /// <summary>The pill at the top of the flyout: Ok when synced without conflicts, Warn offline or with conflicts, Bad on a problem.</summary>
    public string Tone => State switch
    {
        SyncIndicatorState.Synced when !HasConflicts => "Ok",
        SyncIndicatorState.Synced or SyncIndicatorState.Offline => "Warn",
        SyncIndicatorState.Syncing => "Info",
        SyncIndicatorState.Problem => "Bad",
        _ => "Neutral"
    };

    partial void OnStateChanged(SyncIndicatorState value) => OnPropertyChanged(nameof(Tone));

    partial void OnConflictCountChanged(int value) => OnPropertyChanged(nameof(Tone));

    private SyncConflictsViewModel ConflictActions => _conflictActions ??= new SyncConflictsViewModel(
        (title, message, success) =>
        {
            if (success) UserNotices.Info(title, message);
            else UserNotices.Warn(title, message);
        },
        _user, _connectionString, () => GlobalConfig.assetsRoot,
        () => (title, message, action, yes) => Confirm(title, message, action, () =>
        {
            yes();
            ShowDetails();
        }));

    /// <summary><i>Keep</i>: the conflict leaves the list; the record stays as it is here.</summary>
    [RelayCommand]
    private void KeepConflict(SyncConflictRow? row)
    {
        if (row is null) return;
        ConflictActions.KeepCommand.Execute(row);
        ShowDetails();
    }

    /// <summary><i>Use This Version</i> (a lost change): after a yes, this computer's version is sent again as the newest.</summary>
    [RelayCommand]
    private void UseThisVersion(SyncConflictRow? row) => ConflictActions.UseThisVersionCommand.Execute(row);

    /// <summary><i>Rename</i> (a duplicate site or unit): the name typed in the row; the edit sends it again.</summary>
    [RelayCommand]
    private void RenameConflict(SyncConflictRow? row)
    {
        if (row is null) return;
        ConflictActions.RenameCommand.Execute(row);
        ShowDetails();
    }

    /// <summary><i>Open</i>: the conflict's site or unit in the Site Workspace (S9 hand-off).</summary>
    [RelayCommand]
    private void OpenConflict(SyncConflictRow? row)
    {
        if (row is null || !SiteWorkspaceNavigator.IsAvailable) return;
        if (SyncConflictRecord.Find(row.Entry) is { } record) SiteWorkspaceNavigator.Open(record.SiteId, record.UnitId);
        else UserNotices.Warn("Sync conflicts", "The record is no longer on this computer.");
    }
}

/// <summary>Where a sync conflict's record lives, for Open in the sync status flyout (SHL-06): sites and units only.</summary>
public static class SyncConflictRecord
{
    /// <summary>The tables whose conflicts the flyout can open in the Site Workspace.</summary>
    public static bool CanOpen(SyncConflictEntry entry) => entry.TableName is "Sites" or "Units";

    /// <summary>The site (and unit) of the conflict's record here, or null when it is not a site or unit or no longer here.</summary>
    public static (int SiteId, int? UnitId)? Find(SyncConflictEntry entry)
    {
        if (entry.TableName == "Sites")
            return Db.Query("SELECT ID FROM Sites WHERE Uid = $u", r => r.GetInt32(0), ("$u", entry.RowUid)) is [var site]
                ? (site, null)
                : null;
        if (entry.TableName != "Units") return null;
        var units = Db.Query("SELECT ID, SiteID FROM Units WHERE Uid = $u", r => (Id: r.GetInt32(0), SiteId: r.Int(1)), ("$u", entry.RowUid));
        return units is [{ SiteId: { } siteId } unit] ? (siteId, unit.Id) : null;
    }
}
