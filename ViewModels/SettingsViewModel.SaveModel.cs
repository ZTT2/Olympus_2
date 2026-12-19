using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using Avalonia.Media;
using CommunityToolkit.Mvvm.Input;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// Settings' one way to save (SET-03). Choices (segments, cards, toggles) apply at once and offer Undo. The form sections (profile,
/// password) and the Text size wait: a footer bar shows only while the shown section has something unsaved ("Unsaved · 2 changes:
/// Email, Phone · Discard · Save", Ctrl+S), and leaving the page asks first (<see cref="IPageLeaveGuard"/>).
/// </summary>
public partial class SettingsViewModel : IPageLeaveGuard
{
    private static readonly HashSet<string> FooterTriggers = new(StringComparer.Ordinal)
    {
        nameof(CurrentSection), nameof(FirstName), nameof(LastName), nameof(UserTitle), nameof(Role), nameof(Email), nameof(Phone),
        nameof(Office), nameof(CurrentPassword), nameof(NewPassword), nameof(ConfirmPassword), nameof(ScaleMode),
        nameof(SizeAdjustment), nameof(FixedScale), nameof(StartFullScreen), nameof(Mode), nameof(Colours), nameof(Style),
        nameof(Density), nameof(HasDisplayChanges)
    };

    /// <summary>The profile as last read or saved; null until the Profile section has been read.</summary>
    private string?[]? _savedProfile;

    private string?[] ProfileValues() => [FirstName, LastName, UserTitle, Role, Email, Phone, Office];

    private static readonly string[] ProfileLabels = ["First name", "Last name", "Title", "Role", "Email", "Phone", "Office"];

    /// <summary>The labels of the profile fields changed since the profile was read or saved.</summary>
    public IReadOnlyList<string> ProfileChanges =>
        _savedProfile is null
            ? Array.Empty<string>()
            : ProfileValues().Select((v, i) => (v, i)).Where(p => (p.v ?? "") != (_savedProfile[p.i] ?? ""))
                .Select(p => ProfileLabels[p.i]).ToList();

    public bool IsProfileDirty => ProfileChanges.Count > 0;

    private void RememberSavedProfile() => _savedProfile = ProfileValues();

    /// <summary>The shown section has something unsaved: the footer bar shows.</summary>
    public bool ShowsFooter => CurrentSection?.Key switch
    {
        ProfileSection => IsProfileDirty || IsPasswordDirty,
        PasswordSection => IsPasswordDirty,
        AppearanceSection or DisplaySection => HasDisplayChanges,
        _ => false
    };

    /// <summary>The footer bar's sentence: what is unsaved.</summary>
    public string FooterText => CurrentSection?.Key switch
    {
        ProfileSection when IsProfileDirty => $"Unsaved · {(ProfileChanges.Count == 1 ? "1 change" : $"{ProfileChanges.Count} changes")}: " +
                                              string.Join(", ", ProfileChanges),
        ProfileSection when IsPasswordDirty => CanChangePassword ? "Ready to change your password." : "Fill all three boxes to change your password.",
        PasswordSection => CanChangePassword ? "Ready to change your password." : "Fill all three boxes to change your password.",
        AppearanceSection or DisplaySection => "Not applied · " + DisplayChangeText,
        _ => string.Empty
    };

    /// <summary>The footer's main button: Save, Change Password or Apply.</summary>
    public string FooterSaveText => CurrentSection?.Key switch
    {
        ProfileSection when !IsProfileDirty && IsPasswordDirty => "Change Password",
        PasswordSection => "Change Password",
        AppearanceSection or DisplaySection => "Apply",
        _ => "Save"
    };

    public bool CanFooterSave => CurrentSection?.Key switch
    {
        ProfileSection when !IsProfileDirty && IsPasswordDirty => CanChangePassword,
        PasswordSection => CanChangePassword,
        _ => true
    };

    /// <summary>The footer's Save (Ctrl+S): saves the shown section's form.</summary>
    [RelayCommand]
    private void SaveSection()
    {
        if (!ShowsFooter || !CanFooterSave) return;
        switch (CurrentSection?.Key)
        {
            case ProfileSection when IsProfileDirty: SaveProfile(); break;
            case ProfileSection when IsPasswordDirty: ChangePassword(); break;
            case PasswordSection: ChangePassword(); break;
            case AppearanceSection or DisplaySection: ApplyDisplay(); break;
        }
    }

    /// <summary>The footer's Discard: puts the shown section back as it was saved.</summary>
    [RelayCommand]
    private void DiscardSection()
    {
        switch (CurrentSection?.Key)
        {
            case ProfileSection:
                if (IsProfileDirty) DiscardProfile();
                if (IsPasswordDirty) DiscardPassword();
                break;
            case PasswordSection: DiscardPassword(); break;
            case AppearanceSection or DisplaySection: DiscardDisplay(); break;
        }
    }

    private void DiscardProfile()
    {
        if (_savedProfile is not { } saved) return;
        (FirstName, LastName, UserTitle, Role, Email, Phone, Office) = (saved[0], saved[1], saved[2], saved[3], saved[4], saved[5], saved[6]);
        ProfileMessage = null;
    }

    private void DiscardDisplay()
    {
        var settings = Services.UiScaleService.Settings;
        ScaleMode = settings.ScaleOverride is > 0 ? FixedScaleMode : AutomaticScaleMode;
        SizeAdjustment = Math.Round(settings.UserScaleMultiplier * 100);
        FixedScale = Math.Round((settings.ScaleOverride ?? Services.UiScaleService.CurrentScale) * 100);
        StartFullScreen = settings.StartFullScreen;
    }

    /// <summary>The Text size as saved, in the slider's units for the scale mode shown (null after a change of mode).</summary>
    private double? SavedTextSize
    {
        get
        {
            var s = Services.UiScaleService.Settings;
            var savedFixed = s.ScaleOverride is > 0;
            if (savedFixed != IsFixedScale) return null;
            return Math.Round((IsFixedScale ? s.ScaleOverride ?? 1 : s.UserScaleMultiplier) * 100);
        }
    }

    /// <summary>"Text size 100 % → 110 %", and what else waits for Apply.</summary>
    public string DisplayChangeText
    {
        get
        {
            var parts = new List<string>();
            if (SavedTextSize is not { } saved) parts.Add($"UI scale {ScaleMode}");
            else if (Math.Abs(saved - TextSize) > 0.4)
                parts.Add(string.Create(CultureInfo.CurrentCulture, $"Text size {saved:0} % → {TextSize:0} %"));
            if (StartFullScreen != Services.UiScaleService.Settings.StartFullScreen)
                parts.Add(StartFullScreen ? "Full screen on" : "Full screen off");
            return string.Join(", ", parts);
        }
    }

    /// <summary>The live preview's scale (SET-04): the pending Text size against the one in use, so it shows before Apply.</summary>
    public ITransform PreviewTransform
    {
        get
        {
            var scale = SavedTextSize is { } saved && saved > 0 ? Math.Clamp(TextSize / saved, 0.5, 2) : 1;
            return new ScaleTransform(scale, scale);
        }
    }

    /// <summary>The preview's caption: "Dark · Olympus · Modern · 110 %".</summary>
    public string PreviewCaption => string.Create(CultureInfo.CurrentCulture, $"{Mode} · {Colours} · {Style} · {Density} · {TextSize:0} %");

    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.PropertyName is null || !FooterTriggers.Contains(e.PropertyName)) return;
        OnPropertyChanged(nameof(ProfileChanges));
        OnPropertyChanged(nameof(IsProfileDirty));
        OnPropertyChanged(nameof(ShowsFooter));
        OnPropertyChanged(nameof(FooterText));
        OnPropertyChanged(nameof(FooterSaveText));
        OnPropertyChanged(nameof(CanFooterSave));
        OnPropertyChanged(nameof(DisplayChangeText));
        OnPropertyChanged(nameof(PreviewTransform));
        OnPropertyChanged(nameof(PreviewCaption));
    }

    /// <summary>Anything unsaved on the page (any section, not only the one shown).</summary>
    public bool HasUnsavedChanges => IsProfileDirty || IsPasswordDirty || HasDisplayChanges;

    /// <summary>Leaving with unsaved changes asks first: Discard Changes leaves, Stay keeps the page.</summary>
    public bool TryLeave(Action leave)
    {
        ArgumentNullException.ThrowIfNull(leave);
        if (!HasUnsavedChanges) return true;
        var what = new List<string>();
        if (IsProfileDirty) what.Add("your profile");
        if (IsPasswordDirty) what.Add("the password boxes");
        if (HasDisplayChanges) what.Add("the text size");
        SimulationDialog.CreateDialog("Leave Settings without saving?",
                $"You have unsaved changes in {string.Join(" and ", what)}. They are lost if you leave now.")
            .WithPrimaryButton("Discard Changes", () =>
            {
                SimulationDialog.Close(true);
                DiscardProfile();
                DiscardPassword();
                DiscardDisplay();
                leave();
            }, DialogButtonStyle.Destructive)
            .WithCancelButton("Stay", () => SimulationDialog.Close(false))
            .Dismissible()
            .Show();
        return false;
    }
}
