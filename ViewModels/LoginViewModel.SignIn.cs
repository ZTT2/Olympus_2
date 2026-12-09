using System;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>
/// The sign-in step's feedback where the person is looking (SHL-07): a failed sign-in under the password, kept until they type;
/// a Caps Lock note; "Signing in…" and "Checking with the sync service…" on the button; the last username on this computer filled
/// in (<see cref="LastSignIn"/>), with "Not you?" to forget it. A check with the sync service that takes longer than
/// <see cref="CancelOfferedAfter"/> offers Cancel.
/// </summary>
public partial class LoginViewModel
{
    public const string SigningInText = "Signing in…";
    public const string CheckingWithSyncText = "Checking with the sync service…";
    public const string SignInText = "Sign In";

    /// <summary>The sign-in's message when Cancel stopped the check with the sync service.</summary>
    public const string SyncCheckStoppedText = "Sign-in stopped: the sync service did not answer. Try again in a moment.";

    /// <summary>How long the check with the sync service runs before Cancel is offered.</summary>
    public static readonly TimeSpan DefaultCancelDelay = TimeSpan.FromSeconds(10);

    private CancellationTokenSource? _syncCheck;

    /// <summary>When Cancel shows during a check with the sync service (<see cref="DefaultCancelDelay"/>; tests shorten it).</summary>
    public TimeSpan CancelOfferedAfter { get; set; } = DefaultCancelDelay;

    /// <summary>The check with the sync service has run for <see cref="CancelOfferedAfter"/>: Cancel shows beside Sign In.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsExit))]
    private bool _canCancelSyncCheck;

    /// <summary>Exit shows on the sign-in step, except while Cancel takes its place.</summary>
    public bool ShowsExit => IsSigningIn && !CanCancelSyncCheck;

    /// <summary>
    /// The local check failed and the sync service is asked (SHL-07): the button says so and, after <see cref="CancelOfferedAfter"/>,
    /// Cancel shows. The token stops the check; it ends when the sign-in stops checking.
    /// </summary>
    public CancellationToken BeginSyncCheck()
    {
        EndSyncCheck();
        var check = new CancellationTokenSource();
        _syncCheck = check;
        BusyText = CheckingWithSyncText;
        _ = OfferCancelAsync(check);
        return check.Token;
    }

    /// <summary>Cancel: stops the check with the sync service; the sign-in then says it stopped.</summary>
    [RelayCommand]
    private void CancelSyncCheck()
    {
        _syncCheck?.Cancel();
        CanCancelSyncCheck = false;
    }

    private async Task OfferCancelAsync(CancellationTokenSource check)
    {
        await Task.Delay(CancelOfferedAfter, check.Token)
            .ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing | ConfigureAwaitOptions.ContinueOnCapturedContext);
        if (ReferenceEquals(check, _syncCheck) && !check.IsCancellationRequested && IsCheckingPassword) CanCancelSyncCheck = true;
    }

    private void EndSyncCheck()
    {
        CanCancelSyncCheck = false;
        if (_syncCheck is not { } check) return;
        _syncCheck = null;
        check.Cancel();
        check.Dispose();
    }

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
        if (!value)
        {
            BusyText = null;
            EndSyncCheck();
        }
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
