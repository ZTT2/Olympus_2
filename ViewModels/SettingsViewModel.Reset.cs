using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>
/// Reset Section (SET.11): the button in a section's heading puts only that section back to its defaults, with one Undo for the
/// whole section, and records it in the change history.
/// </summary>
public partial class SettingsViewModel
{
    /// <summary>The sections a reset applies to, and how each resets; filled as sections register (<see cref="RegisterReset"/>).</summary>
    private readonly Dictionary<string, Func<Action?>> _resets = new(StringComparer.Ordinal);

    /// <summary>The shown section (or one of its merged child sections) has defaults to go back to: Reset Section shows in its heading.</summary>
    public bool CanResetSection => CurrentSection?.Key is { } key && SubKeysOf(key).Any(k => _resets.ContainsKey(k));

    /// <summary>
    /// A section that can be reset: <paramref name="reset"/> puts its defaults in place and returns the action that undoes it
    /// (null when nothing changed or the reset failed).
    /// </summary>
    private void RegisterReset(string section, Func<Action?> reset) => _resets[section] = reset;

    private void RegisterResets()
    {
        RegisterReset(AppearanceSection, ResetAppearance);
        RegisterReset(ShortcutsSection, ResetShortcuts);
        RegisterReset(DisplaySection, ResetDisplayWithUndo);
        RegisterReset(StartSection, () =>
        {
            var before = StartOn;
            if (before == StartPageState.Dashboard || GlobalConfig.currentUser is not { UserId: { } id }) return null;
            SaveStartPage(id, StartPageState.Dashboard);
            return () => SaveStartPage(id, before);
        });
        RegisterReset(NotificationsSection, () =>
        {
            ResetNotifications();
            return null;   // it offers its own Undo
        });
    }

    /// <summary>Reset Section: the shown section (and its merged child sections) back to defaults, with Undo.</summary>
    [RelayCommand]
    private void ResetSection()
    {
        if (CurrentSection is not { } section) return;
        var resets = SubKeysOf(section.Key).Where(k => _resets.ContainsKey(k)).Select(k => _resets[k]).ToList();
        if (resets.Count == 0) return;
        var undos = new List<Action>();
        if (!Try("Settings", () =>
            {
                foreach (var reset in resets)
                    if (reset() is { } u) undos.Add(u);
            }, failure: $"{section.Title} could not be reset.")) return;
        RecordChange(section.Key, section.Title, "Your choices", "Defaults");
        if (undos.Count > 0) OfferUndo($"{section.Title} reset to defaults", () =>
        {
            for (var i = undos.Count - 1; i >= 0; i--) undos[i]();
        });
    }

    private Action? ResetAppearance()
    {
        var (mode, colours, style, transparency, density, coding) = (Mode, Colours, Style, ReduceTransparency, Density, ColourCoding);
        Mode = ThemeService.Dark;
        Colours = ThemeService.Olympus;
        Style = UiStyleService.DefaultName;
        ReduceTransparency = false;
        Density = UiDensityService.Comfortable;
        ColourCoding = ColourCodingService.Balanced;
        return () =>
        {
            Mode = mode;
            Colours = colours;
            Style = style;
            ReduceTransparency = transparency;
            Density = density;
            ColourCoding = coding;
        };
    }

    private Action? ResetDisplayWithUndo()
    {
        var (scaleMode, adjustment, fixedScale, fullScreen) = (ScaleMode, SizeAdjustment, FixedScale, StartFullScreen);
        ResetDisplay();
        return () =>
        {
            ScaleMode = scaleMode;
            SizeAdjustment = adjustment;
            FixedScale = fixedScale;
            StartFullScreen = fullScreen;
            ApplyDisplay();
        };
    }
}
