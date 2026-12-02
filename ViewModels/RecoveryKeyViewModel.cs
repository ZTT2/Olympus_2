using System;
using System.Globalization;
using System.IO;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Platform.Storage;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// Shows the recovery key (glossary; D148) to an administrator, with Copy and Save to File. Two ways in: at sign-in, the
/// first time after a new device key was made (<see cref="ForNewKey"/>: the key shows at once and Done needs "I've saved
/// it"), and from Administration › Backups (<see cref="ForAdministrator"/>: the administrator's password first).
/// </summary>
public partial class RecoveryKeyViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;
    private readonly bool _isNewKey;

    private RecoveryKeyViewModel(DialogManager dialog, bool isNewKey)
    {
        _dialog = dialog;
        _isNewKey = isNewKey;
        if (isNewKey) RevealKey();
    }

    /// <summary>The dialog shown once at sign-in after a new device key was made.</summary>
    public static RecoveryKeyViewModel ForNewKey(DialogManager dialog) => new(dialog, isNewKey: true);

    /// <summary>The dialog an administrator opens later: the key shows after their password.</summary>
    public static RecoveryKeyViewModel ForAdministrator(DialogManager dialog) => new(dialog, isNewKey: false);

    public const string NewKeyLead =
        "Olympus encrypts its database on this computer. Save this key somewhere safe, away from this computer. You need " +
        "it to open the database or its backups on another computer, or after a Windows or macOS account is reset.";

    public const string AdministratorLead = "Enter your password to show the key that opens this computer's database and backups.";

    public string DialogTitle => "Recovery Key";

    public string Lead => _isNewKey ? NewKeyLead : AdministratorLead;

    /// <summary>"Later" at the first showing (it shows again at the next sign-in), "Close" otherwise.</summary>
    public string CancelText => _isNewKey ? "Later" : "Close";

    /// <summary>True when Done needs the "I've saved it" tick (the first showing).</summary>
    public bool IsNewKey => _isNewKey;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsAskingForPassword), nameof(PrimaryText), nameof(IsPrimaryEnabled))]
    private bool _isKeyVisible;

    /// <summary>True until the administrator's password has been checked.</summary>
    public bool IsAskingForPassword => !IsKeyVisible;

    [ObservableProperty] private string _recoveryKey = string.Empty;

    [ObservableProperty] private string? _password;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsPrimaryEnabled))]
    private bool _isCheckingPassword;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanFinish), nameof(IsPrimaryEnabled))]
    private bool _hasSaved;

    /// <summary>Done is enabled: the key was shown again (nothing new to save), or the tick is set.</summary>
    public bool CanFinish => !_isNewKey || HasSaved;

    [ObservableProperty] private string? _validationMessage;

    /// <summary>The footer's one primary button: Show Key while the password is asked for, then Done.</summary>
    public string PrimaryText => IsKeyVisible ? "Done" : "Show Key";

    public bool IsPrimaryEnabled => IsKeyVisible ? CanFinish : !IsCheckingPassword;

    [RelayCommand]
    private async Task Primary()
    {
        if (IsKeyVisible) Done();
        else await ShowKey();
    }

    /// <summary>A short note after Copy or Save to File ("Copied.").</summary>
    [ObservableProperty] private string? _status;

    partial void OnPasswordChanged(string? value) => ValidationMessage = null;

    private void RevealKey()
    {
        RecoveryKey = DatabaseEncryption.CurrentRecoveryKey();
        IsKeyVisible = true;
    }

    [RelayCommand]
    private async Task ShowKey()
    {
        if (IsKeyVisible || IsCheckingPassword) return;
        var user = GlobalConfig.currentUser;
        if (user is not { IsAdministrator: true })
        {
            ValidationMessage = "Only an administrator can see the recovery key.";
            return;
        }

        var password = Password;
        SignInResult result;
        User? account;
        IsCheckingPassword = true;
        try
        {
            (result, account) = await Loader.Heavy(() =>
            {
                var r = UserAuthentication.CheckPassword(user.Username, password, out var a);
                return (r, a);
            });
        }
        finally
        {
            IsCheckingPassword = false;
        }

        // The account as stored now, not as it was at sign-in: an account made a physicist since then is refused.
        if (result is SignInResult.Succeeded or SignInResult.PasswordChangeRequired && account is not { IsAdministrator: true })
        {
            ValidationMessage = "Only an administrator can see the recovery key.";
            return;
        }
        if (result is SignInResult.Succeeded or SignInResult.PasswordChangeRequired)
        {
            Password = null;
            RevealKey();
            LogService.Info($"Recovery key shown to {user.Username}");
        }
        else
        {
            ValidationMessage = result == SignInResult.Unavailable
                ? "Could not check the password right now. Try again in a moment."
                : "That password is not right.";
        }
    }

    [RelayCommand]
    private async Task Copy(Control? anchor)
    {
        if (!IsKeyVisible) return;
        if (TopLevel.GetTopLevel(anchor)?.Clipboard is not { } clipboard)
        {
            Status = "The clipboard can't be reached. Write the key down or save it to a file.";
            return;
        }
        await clipboard.SetTextAsync(RecoveryKey);
        Status = "Copied. Paste it somewhere safe, then clear the clipboard.";
    }

    [RelayCommand]
    private async Task SaveToFile(Control? anchor)
    {
        if (!IsKeyVisible || TopLevel.GetTopLevel(anchor)?.StorageProvider is not { } storage) return;
        var file = await storage.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Save the Olympus recovery key",
            SuggestedFileName = $"Olympus recovery key {DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}.txt",
            DefaultExtension = "txt",
            FileTypeChoices = new[] { new FilePickerFileType("Text file") { Patterns = new[] { "*.txt" } } }
        });
        if (file is null) return;

        var saved = await AttemptAsync(async () =>
        {
            await using var stream = await file.OpenWriteAsync();
            await using var writer = new StreamWriter(stream);
            await writer.WriteAsync(FileText(RecoveryKey, Environment.MachineName, DateTime.Now));
        }, "The recovery key could not be saved to that file.");
        Status = saved ?? $"Saved to {file.Name}. Keep the file away from this computer (a USB drive or a password manager).";
    }

    /// <summary>What the saved file says: the key and how to use it.</summary>
    public static string FileText(string recoveryKey, string computer, DateTime saved) =>
        "Olympus recovery key" + Environment.NewLine + Environment.NewLine +
        recoveryKey + Environment.NewLine + Environment.NewLine +
        $"Computer: {computer}" + Environment.NewLine +
        $"Saved: {saved.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)}" + Environment.NewLine + Environment.NewLine +
        "This key opens the Olympus database and backups made on that computer. Olympus asks for it when the database is " +
        "opened on another computer or account, or when you restore one of its backups elsewhere. Anyone with this key " +
        "and a copy of the database can read it: keep it as safe as the data." + Environment.NewLine;

    [RelayCommand]
    private void Done()
    {
        if (!CanFinish)
        {
            ValidationMessage = "Tick the box once you have saved the key.";
            return;
        }
        if (_isNewKey) DatabaseEncryption.MarkRecoveryKeySaved();
        _dialog.Close(this, new CloseDialogOptions { Success = true });
    }

    [RelayCommand]
    private void Cancel() => _dialog.Close(this);
}
