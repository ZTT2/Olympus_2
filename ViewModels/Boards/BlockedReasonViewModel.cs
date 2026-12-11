using System.Collections.Generic;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.Boards;
using ShadUI;

namespace Olympus_2.ViewModels.Boards;

/// <summary>
/// Mark Blocked (BRD.07): why the task is stuck, one of <see cref="BlockedReasons.All"/> (the follow-ups' "waiting on" reasons),
/// and a note. The page saves the result; the dialog only collects it.
/// </summary>
public sealed partial class BlockedReasonViewModel : ObservableObject
{
    private readonly DialogManager _dialogManager;

    public BlockedReasonViewModel(string taskName, DialogManager dialogManager)
    {
        TaskName = taskName;
        _dialogManager = dialogManager;
        _reason = BlockedReasons.All[0];
    }

    public string TaskName { get; }
    public string Title => "Mark blocked";
    public string Lead => $"\"{TaskName}\" shows a Blocked pill until you clear it.";
    public IReadOnlyList<string> Reasons => BlockedReasons.All;

    [ObservableProperty] private string _reason;
    [ObservableProperty] private string? _note;

    /// <summary>True after Mark Blocked; the page then reads <see cref="Reason"/> and <see cref="Note"/>.</summary>
    public bool IsConfirmed { get; private set; }

    [RelayCommand]
    private void Save()
    {
        IsConfirmed = true;
        _dialogManager.Close(this, new CloseDialogOptions { Success = true });
    }

    [RelayCommand]
    private void Cancel() => _dialogManager.Close(this);
}
