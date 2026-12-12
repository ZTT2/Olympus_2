using System;
using System.Collections.Generic;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>
/// Settings › Accessibility (SET.07) and Settings › Region (SET.01), both kept for this computer in <c>display-settings.json</c>,
/// applied and saved as soon as they change, with Undo and a line in the change history.
/// </summary>
public partial class SettingsViewModel
{
    public const string AccessibilitySection = "accessibility";
    public const string RegionSection = "region";

    private bool _loadingComputerOptions;

    // ------------------------------------------------------------- accessibility

    [ObservableProperty] private bool _reduceMotion;
    [ObservableProperty] private bool _thickFocusRing;
    [ObservableProperty] private bool _statusIcons = true;
    [ObservableProperty] private bool _largeTargets;

    private void LoadAccessibility()
    {
        _loadingComputerOptions = true;
        var a = UiScaleService.Settings.Accessibility ?? new AccessibilityOptions();
        (ReduceMotion, ThickFocusRing, StatusIcons, LargeTargets) = (a.ReduceMotion, a.ThickFocusRing, a.StatusIcons, a.LargeTargets);
        _loadingComputerOptions = false;
    }

    partial void OnReduceMotionChanged(bool value) => AccessibilityChanged("Reduce motion", value);
    partial void OnThickFocusRingChanged(bool value) => AccessibilityChanged("Thick focus ring", value);
    partial void OnStatusIconsChanged(bool value) => AccessibilityChanged("Icons on status pills", value);
    partial void OnLargeTargetsChanged(bool value) => AccessibilityChanged("Larger click targets", value);

    private AccessibilityOptions AccessibilityChoice => new()
    {
        ReduceMotion = ReduceMotion, ThickFocusRing = ThickFocusRing, StatusIcons = StatusIcons, LargeTargets = LargeTargets
    };

    private void AccessibilityChanged(string what, bool value)
    {
        if (_loadingComputerOptions) return;
        SaveAccessibility(AccessibilityChoice);
        RecordChange(AccessibilitySection, what, OnOff(!value), OnOff(value), "a11y:" + what, (!value).ToString());
        OfferUndo($"{what}: {OnOff(value)}", () => SetAccessibility(what, !value));
    }

    private static void SaveAccessibility(AccessibilityOptions options)
    {
        UiScaleService.Settings.Accessibility = options.Copy();
        UiScaleService.Save();
        AccessibilityService.Apply(options);
    }

    /// <summary>Sets one accessibility switch by its label (Undo and the change history).</summary>
    private void SetAccessibility(string what, bool value)
    {
        switch (what)
        {
            case "Reduce motion": ReduceMotion = value; break;
            case "Thick focus ring": ThickFocusRing = value; break;
            case "Icons on status pills": StatusIcons = value; break;
            case "Larger click targets": LargeTargets = value; break;
        }
    }

    /// <summary>All four switches at once, without one Undo each (Reset Section, import).</summary>
    private void PutAccessibility(AccessibilityOptions options)
    {
        _loadingComputerOptions = true;
        (ReduceMotion, ThickFocusRing, StatusIcons, LargeTargets) =
            (options.ReduceMotion, options.ThickFocusRing, options.StatusIcons, options.LargeTargets);
        _loadingComputerOptions = false;
        SaveAccessibility(options);
    }

    // ------------------------------------------------------------- region

    public IReadOnlyList<string> DateFormatChoices => RegionService.DateFormats;
    public IReadOnlyList<string> ClockChoices => RegionService.Clocks;
    public IReadOnlyList<string> WeekStartChoices => RegionService.WeekStarts;
    public IReadOnlyList<string> DecimalChoices => RegionService.Decimals;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(RegionSample))] private string _dateFormat = RegionService.System;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(RegionSample))] private string _clock = RegionService.System;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(RegionSample))] private string _weekStart = RegionService.System;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(RegionSample))] private string _decimalSeparator = RegionService.System;

    private RegionOptions RegionChoice => new() { DateFormat = DateFormat, Clock = Clock, WeekStart = WeekStart, Decimal = DecimalSeparator };

    /// <summary>How dates, times and numbers look with the choices made: "Fri 2026-12-11 · 14:05 · 1,234.5 · week starts Monday".</summary>
    public string RegionSample => RegionService.Sample(RegionService.Build(RegionService.SystemCulture, RegionChoice), DateTime.Now);

    private void LoadRegion()
    {
        _loadingComputerOptions = true;
        var r = UiScaleService.Settings.Region ?? new RegionOptions();
        DateFormat = RegionService.Normalize(r.DateFormat, RegionService.DateFormats);
        Clock = RegionService.Normalize(r.Clock, RegionService.Clocks);
        WeekStart = RegionService.Normalize(r.WeekStart, RegionService.WeekStarts);
        DecimalSeparator = RegionService.Normalize(r.Decimal, RegionService.Decimals);
        _loadingComputerOptions = false;
    }

    partial void OnDateFormatChanged(string? oldValue, string newValue) => RegionChanged("Date format", "region:date", oldValue, newValue);
    partial void OnClockChanged(string? oldValue, string newValue) => RegionChanged("Clock", "region:clock", oldValue, newValue);
    partial void OnWeekStartChanged(string? oldValue, string newValue) => RegionChanged("First day of the week", "region:week", oldValue, newValue);
    partial void OnDecimalSeparatorChanged(string? oldValue, string newValue) => RegionChanged("Decimal separator", "region:decimal", oldValue, newValue);

    private void RegionChanged(string what, string key, string? before, string after)
    {
        if (_loadingComputerOptions || after is null) return;
        SaveRegion(RegionChoice);
        RecordChange(RegionSection, what, before ?? RegionService.System, after, key, before ?? RegionService.System);
    }

    private static void SaveRegion(RegionOptions options)
    {
        UiScaleService.Settings.Region = options.Copy();
        UiScaleService.Save();
        RegionService.Apply(options);
    }

    private void PutRegion(RegionOptions options)
    {
        UiScaleService.Settings.Region = options.Copy();
        LoadRegion();
        SaveRegion(options);
    }

    private void RegisterComputerOptionSetters()
    {
        foreach (var what in new[] { "Reduce motion", "Thick focus ring", "Icons on status pills", "Larger click targets" })
            RegisterHistorySetter("a11y:" + what, v => SetAccessibility(what, bool.Parse(v)));
        RegisterHistorySetter("region:date", v => DateFormat = v);
        RegisterHistorySetter("region:clock", v => Clock = v);
        RegisterHistorySetter("region:week", v => WeekStart = v);
        RegisterHistorySetter("region:decimal", v => DecimalSeparator = v);

        RegisterReset(AccessibilitySection, () =>
        {
            var before = AccessibilityChoice;
            if (before.SameAs(new AccessibilityOptions())) return null;
            PutAccessibility(new AccessibilityOptions());
            return () => PutAccessibility(before);
        });
        RegisterReset(RegionSection, () =>
        {
            var before = RegionChoice;
            if (RegionService.IsSystem(before)) return null;
            PutRegion(new RegionOptions());
            return () => PutRegion(before);
        });
    }

    /// <summary>The sample in the region of this computer, for tests.</summary>
    internal static string RegionSampleFor(RegionOptions options, DateTime now) =>
        RegionService.Sample(RegionService.Build(CultureInfo.InvariantCulture, options), now);
}
