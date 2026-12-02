using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Services;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// Asks for the recovery key of the computer that made a backup, when Administration › Backups restores a backup this
/// computer's device key does not open (D148). Open checks that the key opens the file; the key is then
/// <see cref="Key"/> and the dialog closes with success.
/// </summary>
public partial class BackupRecoveryKeyViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;
    private readonly string _path;

    public BackupRecoveryKeyViewModel(DialogManager dialog, string path, string description)
    {
        _dialog = dialog;
        _path = path;
        Lead = $"This backup ({description}) was made on another computer and is encrypted with its key. Enter that computer's recovery key to open it.";
    }

    public string DialogTitle => "Recovery Key Needed";

    public string Lead { get; }

    /// <summary>The key that opened the backup, once Open has succeeded.</summary>
    public DatabaseKey? Key { get; private set; }

    /// <summary>What the backup holds ("3 sites, …"), once Open has succeeded.</summary>
    public string? Contents { get; private set; }

    [ObservableProperty] private string? _recoveryKeyText;

    [ObservableProperty] private string? _validationMessage;

    partial void OnRecoveryKeyTextChanged(string? value) => ValidationMessage = null;

    [RelayCommand]
    private void Open()
    {
        var key = DatabaseKey.ParseRecoveryKey(RecoveryKeyText, out var problem);
        if (key is null)
        {
            ValidationMessage = problem;
            return;
        }

        BackupCheck? check = null;
        ValidationMessage = Attempt(() => check = BackupService.Validate(_path, key), "Could not read the backup.");
        if (ValidationMessage is not null) return;
        if (!check!.IsValid)
        {
            ValidationMessage = check.Message;
            return;
        }

        Key = key;
        Contents = check.Message;
        _dialog.Close(this, new CloseDialogOptions { Success = true });
    }

    [RelayCommand]
    private void Cancel() => _dialog.Close(this);
}
