using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Threading.Tasks;
using Avalonia.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// Settings: appearance (theme), display (UI scale, full screen), your own profile and password,
/// and where Olympus keeps its data. Display settings are per computer; profile settings are per account.
/// </summary>
public partial class SettingsViewModel : PageViewModel
{
    public const string AutomaticScaleMode = "Automatic (fit the screen)";
    public const string FixedScaleMode = "Fixed size";

    [ObservableProperty] private ToastManager _toast = new();

    public SettingsViewModel()
    {
        var settings = UiScaleService.Settings;
        _theme = ThemeService.Normalize(settings.Theme);
        _scaleMode = settings.ScaleOverride is > 0 ? FixedScaleMode : AutomaticScaleMode;
        _sizeAdjustment = Math.Round(settings.UserScaleMultiplier * 100);
        _fixedScale = Math.Round((settings.ScaleOverride ?? UiScaleService.CurrentScale) * 100);
        _startFullScreen = settings.StartFullScreen;
        LoadProfile();
    }

    // ------------------------------------------------------------- appearance

    public IReadOnlyList<string> ThemeOptions => ThemeService.Options;

    /// <summary>Applied and saved as soon as it changes.</summary>
    [ObservableProperty] private string _theme;

    partial void OnThemeChanged(string value)
    {
        var theme = ThemeService.Normalize(value);
        ThemeService.Apply(theme);
        UiScaleService.Settings.Theme = theme;
        UiScaleService.Save();
    }

    public string ThemeHint =>
        "\"System\" follows your operating system's light or dark setting. To add your own theme, put a theme " +
        $"JSON file in {ThemeService.UserFolder} and restart Olympus.";

    // ------------------------------------------------------------- display

    public IReadOnlyList<string> ScaleModes { get; } = new[] { AutomaticScaleMode, FixedScaleMode };

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsAutomaticScale), nameof(IsFixedScale), nameof(HasDisplayChanges))]
    private string _scaleMode;

    public bool IsAutomaticScale => ScaleMode != FixedScaleMode;
    public bool IsFixedScale => ScaleMode == FixedScaleMode;

    /// <summary>Automatic mode: percentage applied on top of the fitted scale (70–150 %).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SizeAdjustmentText), nameof(HasDisplayChanges))]
    private double _sizeAdjustment;

    /// <summary>Fixed mode: the scale itself (50–200 %).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FixedScaleText), nameof(HasDisplayChanges))]
    private double _fixedScale;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasDisplayChanges))]
    private bool _startFullScreen;

    public string SizeAdjustmentText => $"{SizeAdjustment:0} %";
    public string FixedScaleText => $"{FixedScale:0} %";

    public string CurrentScaleText =>
        string.Format(CultureInfo.CurrentCulture, "Current scale {0:0} %", UiScaleService.CurrentScale * 100) +
        (UiScaleService.EnvironmentOverridesScale ? " (set by OLYMPUS_UI_SCALE, which overrides these settings)" : "");

    /// <summary>Display changes wait for Apply, so the page doesn't resize under the slider while you drag it.</summary>
    public bool HasDisplayChanges
    {
        get
        {
            var s = UiScaleService.Settings;
            var savedFixed = s.ScaleOverride is > 0;
            return IsFixedScale != savedFixed
                   || (IsFixedScale && Math.Abs(FixedScale / 100 - (s.ScaleOverride ?? 0)) > 0.004)
                   || (IsAutomaticScale && Math.Abs(SizeAdjustment / 100 - s.UserScaleMultiplier) > 0.004)
                   || StartFullScreen != s.StartFullScreen;
        }
    }

    [RelayCommand]
    private void ApplyDisplay()
    {
        var s = UiScaleService.Settings;
        s.ScaleOverride = IsFixedScale ? Math.Clamp(FixedScale, 50, 200) / 100 : null;
        s.UserScaleMultiplier = Math.Clamp(SizeAdjustment, 70, 150) / 100;
        s.StartFullScreen = StartFullScreen;
        var saved = UiScaleService.Save();
        OnPropertyChanged(nameof(HasDisplayChanges));
        OnPropertyChanged(nameof(CurrentScaleText));
        Notify(saved ? "Display settings applied" : "Applied, but the settings file could not be saved", saved);
    }

    [RelayCommand]
    private void ResetDisplay()
    {
        ScaleMode = AutomaticScaleMode;
        SizeAdjustment = 100;
        FixedScale = 100;
        StartFullScreen = true;
        ApplyDisplay();
    }

    // ------------------------------------------------------------- your account

    [ObservableProperty] private string? _username;
    [ObservableProperty] private string _accessLevelName = string.Empty;
    [ObservableProperty] private string? _firstName;
    [ObservableProperty] private string? _lastName;
    [ObservableProperty] private string? _userTitle;
    [ObservableProperty] private string? _role;
    [ObservableProperty] private string? _email;
    [ObservableProperty] private string? _phone;
    [ObservableProperty] private string? _office;
    [ObservableProperty] private bool _passwordChangeRequired;
    [ObservableProperty] private bool _hasAccount;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasProfileMessage))]
    private string? _profileMessage;

    public bool HasProfileMessage => !string.IsNullOrWhiteSpace(ProfileMessage);

    private void LoadProfile()
    {
        User? user = null;
        try
        {
            user = new UserManager().GetUser(GlobalConfig.currentUser?.UserId);
        }
        catch (Exception e)
        {
            Console.WriteLine($"[Olympus] Could not load your account: {e.Message}");
        }

        user ??= GlobalConfig.currentUser;
        HasAccount = user?.UserId is not null;
        Username = user?.Username;
        AccessLevelName = user is null ? string.Empty : user.AccessLevelName;
        FirstName = user?.FirstName;
        LastName = user?.LastName;
        UserTitle = user?.Title;
        Role = user?.Role;
        Email = user?.EMail;
        Phone = user?.PhoneNumber;
        Office = user?.OfficeNumber;
        PasswordChangeRequired = user?.PasswordResetRequired == true;
    }

    [RelayCommand]
    private void SaveProfile()
    {
        ProfileMessage = null;
        var manager = new UserManager();
        try
        {
            // Username and access level are kept as they are: only an administrator changes those (Admin page).
            var user = manager.GetUser(GlobalConfig.currentUser?.UserId)
                       ?? throw new InvalidOperationException("Your account could not be found.");
            user.FirstName = Blank(FirstName);
            user.LastName = Blank(LastName);
            user.Title = Blank(UserTitle);
            user.Role = Blank(Role);
            user.EMail = Blank(Email);
            user.PhoneNumber = Blank(Phone);
            user.OfficeNumber = Blank(Office);
            manager.UpdateUser(user);
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException)
        {
            ProfileMessage = e.Message;
            return;
        }

        UserAuthentication.NotifyCurrentUserUpdated();
        Notify("Profile saved");
    }

    // ------------------------------------------------------------- password

    [ObservableProperty] private string? _currentPassword;
    [ObservableProperty] private string? _newPassword;
    [ObservableProperty] private string? _confirmPassword;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPasswordMessage))]
    private string? _passwordMessage;

    public bool HasPasswordMessage => !string.IsNullOrWhiteSpace(PasswordMessage);

    [RelayCommand]
    private void ChangePassword()
    {
        PasswordMessage = null;
        if (string.IsNullOrEmpty(CurrentPassword))
        {
            PasswordMessage = "Enter your current password.";
            return;
        }

        if (UserManager.PasswordProblem(NewPassword) is { } problem)
        {
            PasswordMessage = problem;
            return;
        }

        if (NewPassword != ConfirmPassword)
        {
            PasswordMessage = "The new passwords don't match.";
            return;
        }

        try
        {
            new UserManager().ChangePassword(GlobalConfig.currentUser?.UserId, CurrentPassword, NewPassword!);
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException)
        {
            PasswordMessage = e.Message;
            return;
        }

        CurrentPassword = NewPassword = ConfirmPassword = null;
        PasswordChangeRequired = false;
        if (GlobalConfig.currentUser is { } current) current.PasswordResetRequired = false;
        Notify("Password changed");
    }

    // ------------------------------------------------------------- about

    public string Version =>
        Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
            ?.Split('+')[0]
        ?? Assembly.GetExecutingAssembly().GetName().Version?.ToString()
        ?? "—";

    public string DataFolder => GlobalConfig.appFolder;
    public string DatabasePath => GlobalConfig.currentDBPath;
    public string SettingsFile => System.IO.Path.Combine(GlobalConfig.appFolder, "display-settings.json");

    [RelayCommand]
    private async Task OpenDataFolder(Control? anchor)
    {
        if (!await LauncherService.OpenFolderAsync(anchor, DataFolder))
            Notify("The data folder could not be opened.", success: false);
    }

    private void Notify(string message, bool success = true)
    {
        var toast = Toast.CreateToast("Settings").WithContent(message).DismissOnClick();
        if (success) toast.ShowSuccess();
        else toast.Show();
    }

    private static string? Blank(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
