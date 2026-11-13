using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Platform.Storage;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.Views;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>An administrator sets a new password for an account.</summary>
public partial class SetPasswordViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;
    private readonly User _user;

    public SetPasswordViewModel(DialogManager dialog, User user)
    {
        _dialog = dialog;
        _user = user;
    }

    public string DialogTitle => $"Reset Password for {_user.Username}";
    public string Subtitle => "Set a temporary password and give it to the person. Ask them to change it when they sign in.";

    [ObservableProperty] private string? _password;
    [ObservableProperty] private string? _confirmPassword;
    [ObservableProperty] private bool _requirePasswordChange = true;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasValidationMessage))]
    private string? _validationMessage;

    public bool HasValidationMessage => !string.IsNullOrWhiteSpace(ValidationMessage);
    public bool Saved { get; private set; }

    // Per-field messages (<Field>Error): the footer message repeated under the field it is about; cleared when the field changes.
    [ObservableProperty] private string? _passwordError;
    [ObservableProperty] private string? _confirmPasswordError;

    partial void OnPasswordChanged(string? value) => PasswordError = null;
    partial void OnConfirmPasswordChanged(string? value) => ConfirmPasswordError = null;

    [RelayCommand]
    private void Save()
    {
        PasswordError = ConfirmPasswordError = null;
        if (UserManager.PasswordProblem(Password) is { } problem)
        {
            ValidationMessage = PasswordError = problem;
            return;
        }

        if (Password != ConfirmPassword)
        {
            ValidationMessage = ConfirmPasswordError = "The passwords don't match.";
            return;
        }

        ValidationMessage = Attempt(() => UserManager.SetPassword(_user.UserId, Password!, RequirePasswordChange),
            "Could not save the password.");
        if (ValidationMessage is not null) return;

        Saved = true;
        _dialog.Close(this, new CloseDialogOptions { Success = true });
    }

    [RelayCommand]
    private void Cancel() => _dialog.Close(this);
}
