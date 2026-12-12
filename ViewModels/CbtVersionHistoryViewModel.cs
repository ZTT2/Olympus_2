using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.Cbt;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// Version history of a CBT text (CBT.10): each earlier text, who saved it and when, newest first; choosing one shows it, and staff
/// restore it with Restore (the current text is kept as a version first, so a restore can be undone the same way).
/// </summary>
public sealed partial class CbtVersionHistoryViewModel : ObservableObject
{
    private readonly DialogManager _dialog;
    private readonly int _nodeId;

    public CbtVersionHistoryViewModel(DialogManager dialog, CbtNode text, bool canRestore)
    {
        _dialog = dialog;
        _nodeId = text.Id;
        Lead = text.Title;
        CanRestore = canRestore;
        Versions = CbtTextVersions.Of(text.Id);
        Selected = Versions.FirstOrDefault();
    }

    public string Title => "Version History";
    public string Lead { get; }
    public bool CanRestore { get; }

    /// <summary>The footer's action; none for an account that cannot edit.</summary>
    public string? RestoreText => CanRestore ? "Restore This Version" : null;

    public IReadOnlyList<CbtTextVersion> Versions { get; }
    public bool HasVersions => Versions.Count > 0;
    public string EmptyText => "No earlier versions yet. Each save of a changed text keeps the text it replaced here.";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RestoreCommand))]
    private CbtTextVersion? _selected;

    /// <summary>A version was restored (the page reloads).</summary>
    public bool Restored { get; private set; }

    [ObservableProperty] private string? _message;

    private bool CanRestoreSelected() => CanRestore && Selected is not null;

    [RelayCommand(CanExecute = nameof(CanRestoreSelected))]
    private void Restore()
    {
        if (Selected is not { } version) return;
        try
        {
            CbtTextVersions.Restore(version.Id);
            Restored = true;
            _dialog.Close(this, new CloseDialogOptions { Success = true });
        }
        catch (System.Exception ex) when (ex is System.ArgumentException or System.InvalidOperationException or System.UnauthorizedAccessException
                                              or Microsoft.Data.Sqlite.SqliteException)
        {
            Services.LogService.Error($"Restoring CBT text version {version.Id} of item {_nodeId} failed", ex);
            Message = "The version could not be restored. " + ex.Message;
        }
    }

    [RelayCommand]
    private void Cancel() => _dialog.Close(this);
}
