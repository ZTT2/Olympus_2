using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Reflection;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// Settings: appearance (mode and colours), display (UI scale, full screen), your own profile and password,
/// and where Olympus keeps its data. Display settings are per computer; profile settings are per account.
/// </summary>
public partial class SettingsViewModel : PageViewModel
{
    public const string AutomaticScaleMode = "Automatic (fit the screen)";
    public const string FixedScaleMode = "Fixed size";

    [ObservableProperty] private ToastManager _toast = new();

    protected override ToastManager? Toasts => Toast;

    public SettingsViewModel()
    {
        var settings = UiScaleService.Settings;
        _mode = ThemeService.NormalizeMode(settings.Theme);
        _colours = ThemeService.NormalizeColours(settings.Colours);
        _style = UiStyleService.Normalize(settings.Style);
        _reduceTransparency = settings.ReduceTransparency;
        _density = UiDensityService.Normalize(settings.Density);
        _scaleMode = settings.ScaleOverride is > 0 ? FixedScaleMode : AutomaticScaleMode;
        _sizeAdjustment = Math.Round(settings.UserScaleMultiplier * 100);
        _fixedScale = Math.Round((settings.ScaleOverride ?? UiScaleService.CurrentScale) * 100);
        _startFullScreen = settings.StartFullScreen;
        RebuildSwatches();
        RebuildStyleChoices();
        LoadProfile();
        LoadSimulationSettings();
        LoadMultiUserSync();
        LoadNotificationSettings();
    }

    // ------------------------------------------------------------- appearance

    /// <summary>Dark, Light or System. Applied and saved as soon as it changes.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsModeDark), nameof(IsModeLight), nameof(IsModeSystem))]
    private string _mode;

    public bool IsModeDark => Mode == ThemeService.Dark;
    public bool IsModeLight => Mode == ThemeService.Light;
    public bool IsModeSystem => Mode == ThemeService.System;

    /// <summary>The Mode segments (Dark / Light / System) set the mode with their own name.</summary>
    [RelayCommand]
    private void SetMode(string? mode) => Mode = ThemeService.NormalizeMode(mode);

    /// <summary>One card per colour family, each with a small swatch of the family's background, surface and accent.</summary>
    public ObservableCollection<ColourSwatch> Swatches { get; } = new();

    /// <summary>A swatch card sets the colour family, exactly as the old Colours drop-down did.</summary>
    [RelayCommand]
    private void SelectColours(string? colours)
    {
        if (!string.IsNullOrWhiteSpace(colours)) Colours = ThemeService.NormalizeColours(colours);
    }

    private void RebuildSwatches()
    {
        // The swatch shows the family in the variant being displayed (System shows the dark one).
        var light = ThemeService.NormalizeMode(Mode) == ThemeService.Light;
        Swatches.Clear();
        foreach (var family in ThemeService.ColourOptions)
            Swatches.Add(ColourSwatch.For(family, ThemeService.ThemeFor(ThemeService.Themes, family, light), family == Colours));
    }

    /// <summary>The colour family (Olympus, Nord, …). Applied and saved as soon as it changes.</summary>
    [ObservableProperty] private string _colours;

    partial void OnModeChanged(string value)
    {
        RebuildSwatches();
        ApplyAppearance();
        RebuildStyleChoices();
    }

    partial void OnColoursChanged(string value)
    {
        foreach (var swatch in Swatches) swatch.IsSelected = swatch.Name == value;
        ApplyAppearance();
        RebuildStyleChoices();
    }

    /// <summary>
    ///     How surfaces, buttons and inputs are drawn (Modern, Flat, …). Applied and saved as soon as it changes.
    ///     Mode and Colours still decide every colour.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsTranslucentStyle))]
    private string _style;

    /// <summary>The Reduce transparency switch shows only for the styles it changes (Glass, Deep Glass, Crystal).</summary>
    public bool IsTranslucentStyle => UiStyleService.Find(Style)?.Translucent == true;

    /// <summary>The translucent styles draw their panels solid (same shapes). Applied and saved as soon as it changes.</summary>
    [ObservableProperty] private bool _reduceTransparency;

    partial void OnReduceTransparencyChanged(bool value)
    {
        UiScaleService.Settings.ReduceTransparency = value;
        UiScaleService.Save();
        UiStyleService.Refresh();
        RebuildStyleChoices();
    }

    /// <summary>One card per style, each with a small picture of the style in the colours in use.</summary>
    public ObservableCollection<StyleChoice> StyleChoices { get; } = new();

    /// <summary>A style card sets the style.</summary>
    [RelayCommand]
    private void SelectStyle(string? style)
    {
        if (!string.IsNullOrWhiteSpace(style)) Style = UiStyleService.Normalize(style);
    }

    partial void OnStyleChanged(string value)
    {
        foreach (var choice in StyleChoices) choice.IsSelected = choice.Name == value;
        var style = UiStyleService.Normalize(value);
        UiStyleService.Apply(style);
        UiScaleService.Settings.Style = style;
        UiScaleService.Save();
    }

    private void RebuildStyleChoices()
    {
        // The pictures use the variant being displayed: System shows the one the operating system has chosen.
        var mode = ThemeService.NormalizeMode(Mode);
        var light = mode == ThemeService.System
            ? Avalonia.Application.Current?.ActualThemeVariant == Avalonia.Styling.ThemeVariant.Light
            : mode == ThemeService.Light;
        var palette = ThemeService.Palette(Colours, light);
        StyleChoices.Clear();
        foreach (var recipe in UiStyleService.All)
            StyleChoices.Add(StyleChoice.For(recipe, palette, light, recipe.Name == Style));
    }

    /// <summary>Comfortable or Compact. Applied and saved as soon as it changes.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsDensityComfortable), nameof(IsDensityCompact))]
    private string _density;

    public bool IsDensityComfortable => Density == UiDensityService.Comfortable;
    public bool IsDensityCompact => Density == UiDensityService.Compact;

    /// <summary>The Density segments (Comfortable / Compact) set the density with their own name.</summary>
    [RelayCommand]
    private void SetDensity(string? density) => Density = UiDensityService.Normalize(density);

    partial void OnDensityChanged(string value)
    {
        var density = UiDensityService.Normalize(value);
        UiDensityService.Apply(density);
        UiScaleService.Settings.Density = density;
        UiScaleService.Save();
    }

    public string StyleHint =>
        "Style changes how panels, buttons and fields are drawn. Mode and Colours still pick every colour, and layout, " +
        "text size, images and reports stay the same.";

    private void ApplyAppearance()
    {
        var mode = ThemeService.NormalizeMode(Mode);
        var colours = ThemeService.NormalizeColours(Colours);
        ThemeService.Apply(mode, colours);
        UiScaleService.Settings.Theme = mode;
        UiScaleService.Settings.Colours = colours;
        UiScaleService.Save();
    }

    public string ThemeHint =>
        "\"System\" follows your operating system's light or dark setting. Colours change only the palette; " +
        "text size and layout stay the same. To add your own colours, put a theme JSON file in this folder " +
        "and restart Olympus:";

    /// <summary>The folder for your own theme JSON files, shown on its own line under <see cref="ThemeHint"/>.</summary>
    public string ThemeFolderPath => ThemeService.UserFolder;

    // ------------------------------------------------------------- display

    public IReadOnlyList<string> ScaleModes { get; } = new[] { AutomaticScaleMode, FixedScaleMode };

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsAutomaticScale), nameof(IsFixedScale), nameof(HasDisplayChanges),
        nameof(TextSize), nameof(TextSizeMinimum), nameof(TextSizeMaximum), nameof(TextSizeText))]
    private string _scaleMode;

    public bool IsAutomaticScale => ScaleMode != FixedScaleMode;
    public bool IsFixedScale => ScaleMode == FixedScaleMode;

    /// <summary>Automatic mode: percentage applied on top of the fitted scale (70–150 %).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SizeAdjustmentText), nameof(HasDisplayChanges), nameof(TextSize), nameof(TextSizeText))]
    private double _sizeAdjustment;

    /// <summary>Fixed mode: the scale itself (50–200 %).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FixedScaleText), nameof(HasDisplayChanges), nameof(TextSize), nameof(TextSizeText))]
    private double _fixedScale;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasDisplayChanges))]
    private bool _startFullScreen;

    /// <summary>
    ///     The one Text size slider: the size adjustment (70–150 %) while the scale is automatic, the fixed scale
    ///     (50–200 %) once Advanced › UI scale is Fixed size. It waits for Apply (a live change would resize the
    ///     page under the slider while it is dragged, and write the settings file on every step).
    /// </summary>
    public double TextSize
    {
        get => IsFixedScale ? FixedScale : SizeAdjustment;
        set
        {
            if (IsFixedScale) FixedScale = value;
            else SizeAdjustment = value;
        }
    }

    public double TextSizeMinimum => IsFixedScale ? 50 : 70;
    public double TextSizeMaximum => IsFixedScale ? 200 : 150;
    public string TextSizeText => IsFixedScale ? FixedScaleText : SizeAdjustmentText;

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

    /// <summary>Your signature picture (printed on reports you sign); null until your account is loaded.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSignatureEditor))]
    private SignatureEditorViewModel? _signature;

    /// <summary>True when the Signature group of your profile is shown.</summary>
    public bool HasSignatureEditor => Signature is not null;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasProfileMessage))]
    private string? _profileMessage;

    public bool HasProfileMessage => !string.IsNullOrWhiteSpace(ProfileMessage);

    private void LoadProfile()
    {
        var userId = GlobalConfig.currentUser?.UserId;
        _ = Loading.Run("your account", () => UserManager.GetUser(userId), found =>
        {
            var user = found ?? GlobalConfig.currentUser;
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
            Signature = user?.UserId is { } id ? new SignatureEditorViewModel(id) : null;
        });
    }

    [RelayCommand]
    private void SaveProfile()
    {
        ProfileMessage = null;
        ProfileMessage = Attempt(() =>
        {
            // Username and access level are kept as they are: only an administrator changes those (Admin page).
            var user = UserManager.GetUser(GlobalConfig.currentUser?.UserId)
                       ?? throw new InvalidOperationException("Your account could not be found.");
            user.FirstName = FirstName.NullIfBlank();
            user.LastName = LastName.NullIfBlank();
            user.Title = UserTitle.NullIfBlank();
            user.Role = Role.NullIfBlank();
            user.EMail = Email.NullIfBlank();
            user.PhoneNumber = Phone.NullIfBlank();
            user.OfficeNumber = Office.NullIfBlank();
            UserManager.UpdateUser(user);
        }, "Could not save your profile.");
        if (ProfileMessage is not null) return;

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

        PasswordMessage = Attempt(
            () => UserManager.ChangePassword(GlobalConfig.currentUser?.UserId, CurrentPassword, NewPassword!),
            "Could not change the password.");
        if (PasswordMessage is not null) return;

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

    private void Notify(string message, bool success = true) => NotifyUser("Settings", message, success);

}

/// <summary>A colour family's card on Settings › Appearance: its name and a small swatch of its colours.</summary>
public partial class ColourSwatch : ObservableObject
{
    public ColourSwatch(string name, IBrush background, IBrush surface, IBrush accent, bool selected)
    {
        Name = name;
        Background = background;
        Surface = surface;
        Accent = accent;
        _isSelected = selected;
    }

    public string Name { get; }
    public IBrush Background { get; }
    public IBrush Surface { get; }
    public IBrush Accent { get; }

    /// <summary>The family in use; its card is outlined with the accent.</summary>
    [ObservableProperty] private bool _isSelected;

    /// <summary>The swatch of <paramref name="family"/> from its theme file's colours; transparent where the theme lacks one.</summary>
    internal static ColourSwatch For(string family, ThemeDefinition? theme, bool selected) =>
        new(family, Pick(theme, "WindowBackgroundColor"), Pick(theme, "SurfaceRaisedColor"),
            Pick(theme, "AccentColor", "PrimaryColor"), selected);

    private static IBrush Pick(ThemeDefinition? theme, params string[] keys)
    {
        foreach (var key in keys)
            if (theme?.Colors.TryGetValue(key, out var text) == true && Color.TryParse(text, out var colour))
                return new ImmutableSolidColorBrush(colour);
        return Brushes.Transparent;
    }
}

/// <summary>
///     One card of the Style picker in Settings › Appearance: the style's name and description, and the materials its
///     small picture is drawn with (the style's own, for the colours in use, whatever style the app is in).
/// </summary>
public partial class StyleChoice : ObservableObject
{
    private StyleChoice(string name, string description, bool selected)
    {
        Name = name;
        Description = description;
        _isSelected = selected;
    }

    public string Name { get; }
    public string Description { get; }
    public IBrush Backdrop { get; private init; } = Brushes.Transparent;
    public IBrush Sidebar { get; private init; } = Brushes.Transparent;
    public IBrush Panel { get; private init; } = Brushes.Transparent;
    public IBrush PanelEdge { get; private init; } = Brushes.Transparent;
    public IBrush Line { get; private init; } = Brushes.Transparent;
    public IBrush Current { get; private init; } = Brushes.Transparent;
    public IBrush Button { get; private init; } = Brushes.Transparent;
    public IBrush ButtonEdge { get; private init; } = Brushes.Transparent;
    public Avalonia.CornerRadius PanelRadius { get; private init; }
    public Avalonia.CornerRadius ControlRadius { get; private init; }
    public BoxShadows PanelShadow { get; private init; }
    public BoxShadows ButtonShadow { get; private init; }

    /// <summary>The style in use; its card is outlined with the accent.</summary>
    [ObservableProperty] private bool _isSelected;

    internal static StyleChoice For(Olympus_2.Services.UiStyles.StyleRecipe recipe, Func<string, Color> palette, bool light, bool selected)
    {
        var m = UiStyleService.Resolve(recipe, palette, light);
        // The picture is small: radii are drawn at about a third, so a rounder style still reads as rounder.
        Avalonia.CornerRadius Radius(string key, double modern) =>
            new(Math.Round((m.Radii.TryGetValue(key, out var r) ? r : modern) / 3));
        BoxShadows Shadow(string key) => m.Shadows.TryGetValue(key, out var s) ? Olympus_2.Services.UiStyles.Shade.Build(s) : default;
        IBrush Brush(string key) => m.Brushes[key].ToBrush();
        return new StyleChoice(recipe.Name, recipe.Description, selected)
        {
            Backdrop = Brush(Olympus_2.Services.UiStyles.Material.WindowBackdrop),
            Sidebar = Brush(Olympus_2.Services.UiStyles.Material.SidebarSurface),
            Panel = Brush(Olympus_2.Services.UiStyles.Material.PanelSurface),
            PanelEdge = Brush(Olympus_2.Services.UiStyles.Material.PanelEdge),
            Button = Brush(Olympus_2.Services.UiStyles.Material.PrimaryFace),
            ButtonEdge = Brush(Olympus_2.Services.UiStyles.Material.ButtonEdge),
            Line = new ImmutableSolidColorBrush(palette("MutedColor")),
            Current = new ImmutableSolidColorBrush(palette("AccentColor")),
            PanelRadius = Radius(Olympus_2.Services.UiStyles.Material.PanelRadius, 16),
            ControlRadius = Radius(Olympus_2.Services.UiStyles.Material.LgRadius, 10),
            PanelShadow = Shadow(Olympus_2.Services.UiStyles.Material.SurfaceShadow),
            ButtonShadow = Shadow(Olympus_2.Services.UiStyles.Material.ControlShadow)
        };
    }
}
