using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Services.Sync;

namespace Olympus_2.ViewModels;

/// <summary>
/// The editor banner <i>Changed on another computer by Dana Smith. Reload</i> (OLY-19 §8.6; 3b W6): shown when a pull changes the
/// record an editor has open, so nobody saves over a change they never saw (the pull already moved the record's base version, so
/// it would not even count as a conflict). <i>Reload</i> hides it and runs the editor's own reload. Listens to
/// <see cref="AppSyncNotifier.Changed"/> through a weak handler, so an editor closed without <see cref="Dispose"/> is not kept
/// alive; events arrive on the sync thread and are posted to the UI thread. A record not saved yet (no local ID) never shows it.
/// Used by the unit, site, test session and shielding design editors; holds no reference to them (D52).
/// </summary>
public sealed partial class RecordChangedBannerViewModel : ObservableObject, IDisposable
{
    private readonly string _table;
    private readonly Action _reload;
    private readonly Func<string> _connectionString;
    private readonly Action<Action> _post;
    private readonly Action<IReadOnlyCollection<string>, IReadOnlyCollection<string>> _handler;
    private readonly string? _uid;

    /// <param name="table">The record's catalogue table (Units, Sites, TestSessions, ShieldingDesigns).</param>
    /// <param name="localId">The record's local ID, or null for one not saved yet.</param>
    /// <param name="reload">The editor's reload: read the record again and show it.</param>
    public RecordChangedBannerViewModel(string table, long? localId, Action reload, Func<string>? connectionString = null,
        Action<Action>? post = null)
    {
        _table = table;
        _reload = reload;
        _connectionString = connectionString ?? (() => GlobalConfig.ConnectionString);
        _post = post ?? (action => Dispatcher.UIThread.Post(action));
        if (localId is { } id) _uid = SyncRecordInfo.UidOf(_connectionString(), table, id);

        var weak = new WeakReference<RecordChangedBannerViewModel>(this);
        Action<IReadOnlyCollection<string>, IReadOnlyCollection<string>>? handler = null;
        handler = (tables, uids) =>
        {
            if (weak.TryGetTarget(out var banner)) banner.OnRecordsChanged(tables, uids);
            else AppSyncNotifier.Changed -= handler;
        };
        _handler = handler;
        if (_uid is not null) AppSyncNotifier.Changed += _handler;
    }

    public void Dispose() => AppSyncNotifier.Changed -= _handler;

    [ObservableProperty] private bool _isVisible;

    /// <summary>"Changed on another computer by Dana Smith." (or without a name when it isn't known).</summary>
    [ObservableProperty] private string _message = string.Empty;

    private void OnRecordsChanged(IReadOnlyCollection<string> tables, IReadOnlyCollection<string> uids)
    {
        if (_uid is not { } uid || !tables.Contains(_table) || !uids.Contains(uid)) return;
        _post(() =>
        {
            var by = SyncRecordInfo.ChangedBy(_connectionString(), _table, uid);
            Message = by is null ? "Changed on another computer." : $"Changed on another computer by {by}.";
            IsVisible = true;
        });
    }

    /// <summary><i>Reload</i>: the banner goes and the editor shows the record as it is now (unsaved edits here are dropped).</summary>
    [RelayCommand]
    private void Reload()
    {
        IsVisible = false;
        _reload();
    }
}
