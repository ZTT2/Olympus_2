using System;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// Signs a completed test, or (through the general constructor) another signed record such as a shielding
/// verification. The physicist's name and credentials are filled in from their account and can be changed.
/// A person who turned Windows Hello on (Q33) confirms each signature with it or with their password.
/// </summary>
public partial class SignTestViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;
    private readonly Action<string, string, string?> _sign;
    private readonly HelloUnlock _hello;
    private readonly bool _confirmsEachLater;
    private bool _isClosed;

    public SignTestViewModel(DialogManager dialog, TestSession session)
        : this(dialog, "Sign Test", $"{session.TestType} of {session.TestDateDisplay} · {session.OverallResult}", session.Physicist,
            (by, credentials, confirmedWith) => TestManager.Sign(session.Id!.Value, by, credentials, confirmedWith: confirmedWith))
    {
        // B3.31: the optional Claude second reader, only on a computer with a key
        if (session.Id is { } id && Services.Assistant.ClaudeClient.HasKey) SecondReader = new SecondReaderViewModel(id);
    }

    /// <summary>B3.31: Ask Claude, the optional second reader of a test session; null (hidden) without a key or for another record.</summary>
    public SecondReaderViewModel? SecondReader { get; }

    public bool HasSecondReader => SecondReader is not null;

    /// <summary>Signs any record: <paramref name="sign"/> receives the name and credentials and may throw to refuse.</summary>
    public SignTestViewModel(DialogManager dialog, string title, string summary, string? defaultSigner, Action<string, string> sign)
        : this(dialog, title, summary, defaultSigner, (by, credentials, _) => sign(by, credentials))
    {
    }

    /// <param name="sign">Receives the name, the credentials and how the person confirmed (null without Windows Hello); may throw to refuse.</param>
    /// <param name="confirmsEachLater">Sign All: this dialog signs nothing itself, and the caller confirms every signature.</param>
    public SignTestViewModel(DialogManager dialog, string title, string summary, string? defaultSigner, Action<string, string, string?> sign,
        bool confirmsEachLater = false, HelloUnlock? hello = null)
    {
        _dialog = dialog;
        _sign = sign;
        _hello = hello ?? HelloUnlock.Current;
        _confirmsEachLater = confirmsEachLater;
        Title = title;
        Summary = summary;
        _signedBy = GlobalConfig.currentUser?.DisplayName ?? defaultSigner;
        _credentials = GlobalConfig.currentUser?.Title;
        _helloState = _hello.StateFor(GlobalConfig.currentUser);
        _usesPassword = _helloState == HelloState.PasswordNeeded;
    }

    public string Title { get; }
    public string Summary { get; }

    [ObservableProperty] private string? _signedBy;
    [ObservableProperty] private string? _credentials;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasValidationMessage))]
    private string? _validationMessage;

    /// <summary>The message under the physicist box; set when Sign finds it empty, cleared when it changes.</summary>
    [ObservableProperty] private string? _signedByError;

    /// <summary>The message under the credentials box; set when Sign finds it empty, cleared when it changes.</summary>
    [ObservableProperty] private string? _credentialsError;

    // ------------------------------------------------------------- Windows Hello (Q33)

    private HelloState _helloState;

    /// <summary>The password box in place of the Windows Hello question.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(ShowsPassword), nameof(ConfirmText), nameof(SwitchText))]
    private bool _usesPassword;

    [ObservableProperty] private string? _password;

    /// <summary>Windows Hello is on for this person, so each signature is confirmed. Off: the dialog is as it always was.</summary>
    public bool AsksToConfirm => _helloState != HelloState.Off;

    public bool ShowsPassword => AsksToConfirm && UsesPassword && !_confirmsEachLater;

    /// <summary>Windows Hello or the password: both are offered, except when the password is needed first.</summary>
    public bool CanSwitch => _helloState == HelloState.On && !_confirmsEachLater;

    public string SwitchText => UsesPassword ? "Use Windows Hello" : "Use Password Instead";

    public string? ConfirmText => !AsksToConfirm ? null
        : _confirmsEachLater ? "Windows Hello asks once for each test. To use your password, sign the tests one at a time."
        : _helloState == HelloState.PasswordNeeded ? "Enter your password to sign."
        : UsesPassword ? "Your password confirms this signature."
        : "Windows Hello asks you to confirm this signature.";

    [RelayCommand]
    private void SwitchMethod()
    {
        Password = null;
        ValidationMessage = null;
        UsesPassword = !UsesPassword;
    }

    partial void OnSignedByChanged(string? value) => SignedByError = null;

    partial void OnCredentialsChanged(string? value) => CredentialsError = null;

    public bool HasValidationMessage => !string.IsNullOrWhiteSpace(ValidationMessage);

    [RelayCommand]
    private async Task Sign()
    {
        if (_isClosed) return;
        ValidationMessage = SignedByError = CredentialsError = null;
        if (string.IsNullOrWhiteSpace(SignedBy))
        {
            ValidationMessage = SignedByError = "Enter the name of the physicist signing the test.";
            return;
        }

        if (string.IsNullOrWhiteSpace(Credentials))
        {
            ValidationMessage = CredentialsError = "Enter the physicist's credentials (for example DABR, MS).";
            return;
        }

        // What was on screen when the person confirmed is what is signed.
        var (by, credentials) = (SignedBy.Trim(), Credentials.Trim());
        string? method = null;
        if (AsksToConfirm && !_confirmsEachLater)
        {
            var locks = IdleLock.TimesLocked;
            method = await Confirm();
            if (method is null || _isClosed) return;
            // Another person can sit here now: the signature needs a new confirmation.
            if (GlobalConfig.currentUser is not { } now || !HelloUnlock.IsStillThere(now, locks))
            {
                ValidationMessage = "Not signed: Olympus was locked meanwhile. Sign again.";
                return;
            }
        }

        if (Attempt(() => _sign(by, credentials, method), "Could not sign the test.") is { } problem)
        {
            ValidationMessage = problem;
            return;
        }

        _isClosed = true;
        SecondReader?.Stop();
        _dialog.Close(this, new CloseDialogOptions { Success = true });
    }

    /// <summary>One confirmation for this one signature: the method's name for the audit trail, or null with a message.</summary>
    private async Task<string?> Confirm()
    {
        if (GlobalConfig.currentUser is not { } account)
        {
            ValidationMessage = "Sign in first.";
            return null;
        }

        if (UsesPassword)
        {
            if (string.IsNullOrEmpty(Password))
            {
                ValidationMessage = "Enter your password.";
                return null;
            }

            var password = Password;
            var right = await Loader.Heavy(() => IdleLock.IsOwnPassword(account, password));
            Password = null;
            if (right == true && GlobalConfig.currentUser?.UserId == account.UserId)
            {
                PasswordSession.Current.Note(account.UserId);
                return HelloUnlock.PasswordMethodName;
            }

            ValidationMessage = right is null ? IdleLockViewModel.UnavailableMessage : IdleLockViewModel.WrongPasswordMessage;
            return null;
        }

        var answer = await _hello.ConfirmAsync(account, $"{Title}: {Summary}");
        if (answer == HelloResult.Confirmed && GlobalConfig.currentUser?.UserId == account.UserId) return HelloUnlock.MethodName;
        if (answer != HelloResult.Cancelled) UsesPassword = true;
        ValidationMessage = answer == HelloResult.Cancelled
            ? "Not signed: Windows Hello did not confirm it."
            : "Not signed: Windows Hello is not ready. Enter your password.";
        return null;
    }

    [RelayCommand]
    private void Cancel()
    {
        Closed();
        _dialog.Close(this);
    }

    /// <summary>The dialog went away in any way (Cancel, Esc, a click outside it): an answer that still comes signs nothing.</summary>
    public void Closed()
    {
        _isClosed = true;
        SecondReader?.Stop();
    }
}
