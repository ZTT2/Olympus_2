using System;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus.Browser.Services;
using Olympus.Sync.Contracts;

namespace Olympus.Browser.ViewModels;

/// <summary>The sign-in page, and its second step for an account that still has its temporary password.</summary>
public sealed partial class SignInViewModel(ClientApi api, Action<ClientSession> signedIn) : ObservableObject
{
    [ObservableProperty]
    public partial string Username { get; set; } = "";

    [ObservableProperty]
    public partial string Password { get; set; } = "";

    [ObservableProperty]
    public partial string NewPassword { get; set; } = "";

    [ObservableProperty]
    public partial string ConfirmNewPassword { get; set; } = "";

    /// <summary>The account still has its temporary password: the page shows the two new-password boxes.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Title), nameof(Description), nameof(ButtonText), nameof(IsFirstStep))]
    public partial bool NeedsNewPassword { get; private set; }

    /// <summary>Why the person is here again (signed out, or the sign-in ended).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNotice))]
    public partial string? Notice { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasProblem))]
    public partial string? Problem { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ButtonText), nameof(IsIdle))]
    public partial bool IsBusy { get; private set; }

    /// <summary>The sign-in form must empty its boxes too: what is typed there comes here only with the button.</summary>
    public event Action? Forgotten;

    public bool IsIdle => !IsBusy;
    public bool IsFirstStep => !NeedsNewPassword;
    public bool HasNotice => Notice is not null;
    public bool HasProblem => Problem is not null;
    public string Title => NeedsNewPassword ? "Choose a new password" : "Sign in";

    public string Description => NeedsNewPassword
        ? $"Your password is temporary. Choose your own, with at least {PasswordHasher.MinSyncPasswordLength} characters."
        : "Use the username and password from your physicist.";

    public string ButtonText => IsBusy ? "Signing in…" : NeedsNewPassword ? "Save and Sign In" : "Sign In";

    [RelayCommand]
    private async Task SignInAsync()
    {
        (Problem, Notice) = (null, null);
        if (string.IsNullOrWhiteSpace(Username) || string.IsNullOrEmpty(Password))
        {
            Problem = ClientSignIn.Message(400, null);
            return;
        }
        if (NeedsNewPassword && ClientSignIn.NewPasswordProblem(NewPassword, ConfirmNewPassword, Password) is { } problem)
        {
            Problem = problem;
            return;
        }

        IsBusy = true;
        try
        {
            if (NeedsNewPassword)
            {
                await api.ChangePasswordAsync(Username, Password, NewPassword);
                // The change is done: a sign-in that fails after it must use the new password.
                Password = NewPassword;
                ForgetNewPassword();
            }
            if (await api.SignInAsync(Username, Password) is { } session)
            {
                Password = "";
                signedIn(session);
            }
            else NeedsNewPassword = true;
        }
        catch (ClientProblemException e)
        {
            Problem = e.Message;
        }
        catch (Exception e)
        {
            Console.Error.WriteLine(e);
            Problem = PageText.Unexpected;
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>Returns to the first step; nothing was changed.</summary>
    [RelayCommand]
    private void Back()
    {
        ForgetNewPassword();
        (Password, Problem) = ("", null);
    }

    /// <summary>Empties the page when nobody uses it, so a password typed and left is not there for the next person.</summary>
    public void Forget()
    {
        if (IsBusy) return;
        Back();
        Username = "";
        Forgotten?.Invoke();
    }

    private void ForgetNewPassword()
    {
        (NewPassword, ConfirmNewPassword) = ("", "");
        NeedsNewPassword = false;
    }
}
