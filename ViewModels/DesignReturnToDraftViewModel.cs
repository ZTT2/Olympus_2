using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// The Return to Draft dialog: an administrator takes an approved shielding design back to Draft with a reason, which the
/// audit trail keeps (<see cref="ShieldingManager.ReturnToDraft"/>, architecture.md D125).
/// </summary>
public partial class DesignReturnToDraftViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;
    private readonly int _designId;

    public DesignReturnToDraftViewModel(DialogManager dialog, int designId, string designLabel)
    {
        _dialog = dialog;
        _designId = designId;
        Summary = designLabel;
    }

    /// <summary>The design: "Rad Room · Revision 2".</summary>
    public string Summary { get; }

    [ObservableProperty] private string? _reason;

    /// <summary>The message under the reason box; set when Return to Draft finds it empty, cleared when it changes.</summary>
    [ObservableProperty] private string? _reasonError;

    [ObservableProperty] private string? _validationMessage;

    partial void OnReasonChanged(string? value) => ReasonError = null;

    [RelayCommand]
    private void ReturnToDraft()
    {
        ValidationMessage = ReasonError = null;
        if (string.IsNullOrWhiteSpace(Reason))
        {
            ValidationMessage = ReasonError = "Give the reason for taking this design back to Draft.";
            return;
        }

        if (Attempt(() => ShieldingManager.ReturnToDraft(_designId, Reason.Trim()), "Could not take the design back to Draft.") is { } problem)
        {
            ValidationMessage = problem;
            return;
        }

        _dialog.Close(this, new CloseDialogOptions { Success = true });
    }

    [RelayCommand]
    private void Cancel() => _dialog.Close(this);
}
