using System;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>
/// The sign-in step's feedback where the person is looking (SHL-07): a failed sign-in under the password, kept until they type;
/// a Caps Lock note; "Signing in…" and "Checking with the sync service…" on the button; the last username on this computer filled
/// in (<see cref="LastSignIn"/>), with "Not you?" to forget it.
/// </summary>
public partial class LoginViewModel
{
    public const string SigningInText = "Signing in…";
    public const string CheckingWithSyncText = "Checking with the sync service…";
    public const string SignInText = "Sign In";

    private readonly string? _rememberedUsername;

    public LoginViewModel()
    {
        _rememberedUsername = LastSignIn.Read();
        if (_rememberedUsername is null) return;
        UsernameText = _rememberedUsername;
        IsUsernameRemembered = true;
    }

    /// <summary>The username was filled in from the last sign-in here: the cursor starts in Password, "Not you?" shows.</summary>
    [ObservableProperty] private bool _isUsernameRemembered;

    /// <summary>Why the last sign-in failed, under the password; cleared as soon as the username or password changes.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSignInError))]
    private string? _signInError;

    public bool HasSignInError => !string.IsNullOrEmpty(SignInError);

    /// <summary>Caps Lock is on while the password box has the keyboard (the view reads the key state).</summary>
    [ObservableProperty] private bool _isCapsLockOn;

    /// <summary>What the busy Sign In button says: "Signing in…", or "Checking with the sync service…" on a joined computer.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SignInButtonText))]
    private string? _busyText;

    /// <summary>"Sign In", or what the check in progress is doing.</summary>
    public string SignInButtonText => IsCheckingPassword ? BusyText ?? SigningInText : SignInText;

    partial void OnIsCheckingPasswordChanged(bool value)
    {
        if (!value) BusyText = null;
        OnPropertyChanged(nameof(SignInButtonText));
    }

    partial void OnUsernameTextChanged(string value)
    {
        SignInError = null;
        if (IsUsernameRemembered && value != _rememberedUsername) IsUsernameRemembered = false;
    }

    partial void OnPasswordTextChanged(string value) => SignInError = null;

    /// <summary>"Not you?": the remembered username is forgotten on this computer and the box is emptied.</summary>
    [RelayCommand]
    private void ForgetUsername()
    {
        LastSignIn.Save(null);
        IsUsernameRemembered = false;
        UsernameText = string.Empty;
    }
}
