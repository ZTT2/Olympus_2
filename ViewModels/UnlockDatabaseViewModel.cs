using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>
/// The Unlock Database page (D148): shown instead of the sign-in page when the database is encrypted and this computer has
/// no key that opens it (another computer or account, or a lost key store). The recovery key opens it; then
/// <see cref="DatabaseEncryption.Unlocked"/> opens the database and the main window shows the sign-in page.
/// </summary>
public partial class UnlockDatabaseViewModel : PageViewModel
{
    public UnlockDatabaseViewModel() => PageName = ApplicationPageNames.UnlockDatabase;

    public const string PageTitle = "Unlock Database";

    public const string PageDescription =
        "This computer doesn't have the key to Olympus's database. Enter the recovery key an administrator saved when " +
        "the database was first encrypted.";

    public string Title => DatabaseEncryption.IsFileBusy ? "Database in Use" : PageTitle;

    /// <summary>False while another program holds the file: no key helps then.</summary>
    public bool AsksForKey => !DatabaseEncryption.IsFileBusy;

    /// <summary>The page's lead: why the database is locked (the key store failed), else <see cref="PageDescription"/>.</summary>
    public string Description => DatabaseEncryption.Problem ?? PageDescription;

    [ObservableProperty] private string? _recoveryKeyText;

    [ObservableProperty] private string? _validationMessage;

    partial void OnRecoveryKeyTextChanged(string? value) => ValidationMessage = null;

    [RelayCommand(CanExecute = nameof(AsksForKey))]
    private void Unlock()
    {
        // A wrong key is an answer (the sentence to show); only an unexpected failure (the key store) goes through Attempt.
        string? problem = null;
        var failure = Attempt(() => problem = DatabaseEncryption.Unlock(RecoveryKeyText), "Could not unlock the database.");
        ValidationMessage = failure ?? problem;
        if (ValidationMessage is null) RecoveryKeyText = null;
    }
}
