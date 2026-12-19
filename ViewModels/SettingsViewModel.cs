using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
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
        _passwordChangeRequired = GlobalConfig.currentUser?.PasswordResetRequired == true;
        CanUseMultiUserSync = GlobalConfig.currentUser is { IsAdministrator: false };
        // Each section is read when it is first shown (SET-06); a forced password change opens on Password.
        RegisterHistorySetters();
        RegisterResets();
        RegisterComputerOptionSetters();
        RegisterSidebarSetters();
        BuildSections();
        ShowSection(PasswordChangeRequired ? PasswordSection : AppearanceSection);
    }

    /// <summary>The password banner's Go to Password.</summary>
    [RelayCommand]
    private void GoToPassword() => ShowSection(PasswordSection);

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
    private void SetMode(string? mode) => ChooseWithUndo("Mode", Mode, ThemeService.NormalizeMode(mode), v => Mode = v);

    /// <summary>
    /// An appearance choice applies at once and offers Undo ("Style: Glass · Undo", SET-03); it is recorded in the change history
    /// under its name (SET.20).
    /// </summary>
    private void ChooseWithUndo(string what, string before, string after, Action<string> set, string section = AppearanceSection)
    {
        if (before == after) return;
        set(after);
        RecordChange(section, what, before, after, what, before);
        OfferUndo($"{what}: {after}", () => set(before));
    }

    /// <summary>One card per colour family, each with a small swatch of the family's background, surface and accent.</summary>
    public ObservableCollection<ColourSwatch> Swatches { get; } = new();

    /// <summary>A swatch card sets the colour family, exactly as the old Colours drop-down did.</summary>
    [RelayCommand]
    private void SelectColours(string? colours)
    {
        if (!string.IsNullOrWhiteSpace(colours))
            ChooseWithUndo("Colours", Colours, ThemeService.NormalizeColours(colours), v => Colours = v);
    }

    private void RebuildSwatches()
    {
        // The swatch shows the family in the variant being displayed (System shows the dark one).
        var light = ThemeService.NormalizeMode(Mode) == ThemeService.Light;
        Swatches.Clear();
        foreach (var family in ThemeService.ColourOptions)
            Swatches.Add(ColourSwatch.For(family, ThemeService.ThemeFor(ThemeService.Themes, family, light), family == Colours,
                ThemeService.Palette(family, light)));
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
        PushRoamingAppearance();
    }

    /// <summary>One card per style, each with a small picture of the style in the colours in use.</summary>
    public ObservableCollection<StyleChoice> StyleChoices { get; } = new();

    /// <summary>A style card sets the style.</summary>
    [RelayCommand]
    private void SelectStyle(string? style)
    {
        if (!string.IsNullOrWhiteSpace(style)) ChooseWithUndo("Style", Style, UiStyleService.Normalize(style), v => Style = v);
    }

    partial void OnStyleChanged(string value)
    {
        foreach (var choice in StyleChoices) choice.IsSelected = choice.Name == value;
        var style = UiStyleService.Normalize(value);
        UiStyleService.Apply(style);
        UiScaleService.Settings.Style = style;
        UiScaleService.Save();
        PushRoamingAppearance();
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
            StyleChoices.Add(StyleChoice.For(recipe, palette, light, recipe.Name == Style, Colours));
    }

    /// <summary>
    ///     Colour coding (item 9): Off, Quiet, Balanced or Bold: how much colour marks places, status and modalities. Saved per
    ///     account on this computer; applied and saved as soon as it changes.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsColourCodingOff), nameof(IsColourCodingQuiet), nameof(IsColourCodingBalanced), nameof(IsColourCodingBold))]
    private string _colourCoding = ColourCodingService.Level.ToString();

    public bool IsColourCodingOff => ColourCoding == ColourCodingService.Off;
    public bool IsColourCodingQuiet => ColourCoding == ColourCodingService.Quiet;
    public bool IsColourCodingBalanced => ColourCoding == ColourCodingService.Balanced;
    public bool IsColourCodingBold => ColourCoding == ColourCodingService.Bold;

    /// <summary>The Colour coding segments (Off / Quiet / Balanced / Bold) set the level with their own name.</summary>
    [RelayCommand]
    private void SetColourCoding(string? level) =>
        ChooseWithUndo("Colour coding", ColourCoding, ColourCodingService.Normalize(level), v => ColourCoding = v);

    partial void OnColourCodingChanged(string value)
    {
        var level = ColourCodingService.Parse(value);
        ColourCodingService.Apply(level);
        if (GlobalConfig.currentUser?.UserId is { } id)
            ColourCodingStore.Default.Save(id, ColourCodingState.Chosen(level));
        PushRoamingAppearance();
    }

    /// <summary>The sidebar sections with their hue, for the Colour coding key.</summary>
    public IReadOnlyList<SectionHue> ColourCodingSections { get; } =
        ColourCodingService.Sections.Where(s => s.Key != ColourCodingService.Account).ToList();

    /// <summary>The modality groups, for the Colour coding key's modality tags.</summary>
    public IReadOnlyList<ModalityHue> ColourCodingModalities => ColourCodingService.Modalities;

    public string ColourCodingHint =>
        "How much colour marks places, status and modalities. Status always keeps its word, and teal stays the colour of " +
        "the main button, focus and selection. Off is the look without colour coding. Kept for your account on this computer.";

    /// <summary>Comfortable or Compact. Applied and saved as soon as it changes.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsDensityComfortable), nameof(IsDensityCompact))]
    private string _density;

    public bool IsDensityComfortable => Density == UiDensityService.Comfortable;
    public bool IsDensityCompact => Density == UiDensityService.Compact;

    /// <summary>The Density segments (Comfortable / Compact) set the density with their own name.</summary>
    [RelayCommand]
    private void SetDensity(string? density) =>
        ChooseWithUndo("Density", Density, UiDensityService.Normalize(density), v => Density = v);

    partial void OnDensityChanged(string value)
    {
        var density = UiDensityService.Normalize(value);
        UiDensityService.Apply(density);
        AccessibilityService.Refresh();   // larger targets stay on top of the density's sizes (SET.07)
        UiScaleService.Settings.Density = density;
        UiScaleService.Save();
        PushRoamingAppearance();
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
        PushRoamingAppearance();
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
        PushRoamingAppearance();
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
    [ObservableProperty] private bool _hasAccount;

    /// <summary>Your signature picture (printed on reports you sign); null until your account is loaded.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSignatureEditor))]
    private SignatureEditorViewModel? _signature;

    /// <summary>True when the Signature group of your profile is shown.</summary>
    public bool HasSignatureEditor => Signature is not null;

    /// <summary>Your certificate for PDF signatures on this computer (Q88); null for an account that signs no tests, or without a secret store.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSigningCertificate))]
    private SigningCertificateViewModel? _signingCertificate;

    public bool HasSigningCertificate => SigningCertificate is not null;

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
            PasswordChangeRequired = PasswordChangeRequired || user?.PasswordResetRequired == true;
            Signature = user?.UserId is { } id
                ? new SignatureEditorViewModel(id, stampName: string.IsNullOrWhiteSpace(user.Title) ? user.DisplayName : $"{user.DisplayName}, {user.Title}")
                : null;
            SigningCertificate = user is { CanUsePhysicistApplications: true } && Services.Reporting.SigningCertificates.For(user.Username) is { } certificates
                ? new SigningCertificateViewModel(certificates)
                : null;
            RememberSavedProfile();
            RefreshUnlockPin();
            LoadLanguage();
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

        RememberSavedProfile();
        OnPropertyChanged(nameof(IsProfileDirty));
        OnPropertyChanged(nameof(ShowsFooter));
        UserAuthentication.NotifyCurrentUserUpdated();
        Notify("Profile saved");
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
