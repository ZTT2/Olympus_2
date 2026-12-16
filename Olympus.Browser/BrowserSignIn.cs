using System;
using System.ComponentModel;
using System.Runtime.InteropServices.JavaScript;
using System.Threading.Tasks;
using Olympus.Browser.ViewModels;

namespace Olympus.Browser;

/// <summary>
/// Connects the sign-in form, which is HTML (<c>wwwroot/index.html</c>, <c>wwwroot/signin.js</c>), to <see cref="SignInViewModel"/>. Avalonia draws its
/// boxes on a canvas and types through one hidden text field: on a phone the keyboard closes or the page jumps on a password box, and the
/// browser cannot fill in a saved password. What is typed comes here only when the person presses the button.
/// </summary>
internal static partial class BrowserSignIn
{
    private const string Module = "olympus-signin";

    private static ShellViewModel? _shell;
    private static SignInViewModel? _shown;
    private static bool _reading;   // taking what was typed: the boxes have it already

    public static async Task ConnectAsync(ShellViewModel shell)
    {
        await JSHost.ImportAsync(Module, "../signin.js");   // from the _framework folder
        _shell = shell;
        Listen(Submit, () => _shown?.BackCommand.Execute(null), shell.NoteInput);
        shell.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ShellViewModel.SignIn)) Show(shell.SignIn);
        };
        Show(shell.SignIn);
    }

    private static void Show(SignInViewModel? page)
    {
        if (_shown is not null)
        {
            _shown.PropertyChanged -= OnChanged;
            _shown.Forgotten -= Clear;
        }
        if (_shown is not null) Clear();   // not at the start: the browser may have filled in a saved password
        _shown = page;
        if (page is null)
        {
            Hide();
            return;
        }
        page.PropertyChanged += OnChanged;
        page.Forgotten += Clear;
        Render();
    }

    private static void OnChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_shown is not { } page) return;
        // Dropped (signed in, Back), or replaced: after a password change the next try must send the new one.
        if (e.PropertyName == nameof(SignInViewModel.Password) && !_reading) SetPassword(page.Password);
        if (e.PropertyName is nameof(SignInViewModel.Notice) or nameof(SignInViewModel.Problem) or nameof(SignInViewModel.IsBusy)
            or nameof(SignInViewModel.NeedsNewPassword)) Render();
    }

    private static void Render()
    {
        if (_shown is { } page)
            Render(page.Title, page.Description, page.Notice ?? "", page.Problem ?? "", page.ButtonText, page.IsBusy, page.NeedsNewPassword);
    }

    private static void Submit(string username, string password, string newPassword)
    {
        if (_shell?.SignIn is not { IsBusy: false } page || page != _shown) return;
        var at = newPassword.IndexOf('\n');   // the new password and its repeat: a JavaScript callback takes three values at most
        _reading = true;
        (page.Username, page.Password) = (username, password);
        (page.NewPassword, page.ConfirmNewPassword) = (newPassword[..at], newPassword[(at + 1)..]);
        _reading = false;
        page.SignInCommand.Execute(null);
    }

    [JSImport("listen", Module)]
    private static partial void Listen(
        [JSMarshalAs<JSType.Function<JSType.String, JSType.String, JSType.String>>] Action<string, string, string> submit,
        [JSMarshalAs<JSType.Function>] Action back,
        [JSMarshalAs<JSType.Function>] Action input);

    [JSImport("render", Module)]
    private static partial void Render(string title, string description, string notice, string problem, string button, bool busy, bool needsNewPassword);

    [JSImport("hide", Module)]
    private static partial void Hide();

    [JSImport("clear", Module)]
    private static partial void Clear();

    [JSImport("setPassword", Module)]
    private static partial void SetPassword(string password);
}
