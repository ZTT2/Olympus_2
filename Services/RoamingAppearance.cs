using System;
using System.Text.Json;
using Olympus_2.Data;
using Olympus_2.Models;

namespace Olympus_2.Services;

/// <summary>
/// Follow My Account (SET.17): a staff account may make Settings › Appearance and the text size follow it to every computer
/// through sync, instead of staying per computer. The choice is the account's <c>AccountPreferences.Appearance</c> row value:
/// present = on. While on, each appearance or text size change is written there (<see cref="Push"/>), and at sign-in on any
/// computer the stored values are put in place (<see cref="ApplyForSignedIn"/>). Off clears it; this computer keeps what it shows.
/// </summary>
public static class RoamingAppearance
{
    /// <summary>The roaming values: the appearance of <see cref="PortableAppearance"/> plus the text size.</summary>
    public sealed class Values
    {
        public PortableAppearance Appearance { get; set; } = new();

        /// <summary>The Text size adjustment (0.7–1.5) while the scale is automatic.</summary>
        public double? TextSize { get; set; }

        /// <summary>The design system version the values were stored under (<see cref="Services.DesignSystem" />); 0 before it.</summary>
        public int DesignSystem { get; set; }
    }

    private static readonly JsonSerializerOptions Json = new() { DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull };

    /// <summary>True when the signed-in account's appearance follows it.</summary>
    public static bool IsOn => AccountPreferences.Appearance() is not null;

    /// <summary>The appearance and text size in force on this computer (colour coding is the signed-in account's).</summary>
    public static Values Capture()
    {
        var s = UiScaleService.Settings;
        return new Values
        {
            Appearance = new PortableAppearance
            {
                Mode = ThemeService.NormalizeMode(s.Theme), Colours = ThemeService.NormalizeColours(s.Colours), Style = UiStyleService.Normalize(s.Style),
                ReduceTransparency = s.ReduceTransparency, Density = UiDensityService.Normalize(s.Density),
                ColourCoding = ColourCodingService.Level.ToString()
            },
            TextSize = Math.Round(s.UserScaleMultiplier, 2),
            DesignSystem = DesignSystem.Version
        };
    }

    public static string ToJson(Values values) => JsonSerializer.Serialize(values, Json);

    /// <summary>The stored values; null for empty or unreadable text.</summary>
    public static Values? Read(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            return JsonSerializer.Deserialize<Values>(json, Json);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Turns Follow My Account on (stores what this computer shows now) or off. False when no staff account is signed in.</summary>
    public static bool Turn(bool on) => AccountPreferences.SaveAppearance(on ? ToJson(Capture()) : null);

    /// <summary>While Follow My Account is on, stores what this computer shows now (only when it changed).</summary>
    public static void Push()
    {
        if (AccountPreferences.Appearance() is not { } stored) return;
        var now = ToJson(Capture());
        if (now != stored) AccountPreferences.SaveAppearance(now);
    }

    /// <summary>
    /// At sign-in: when the signed-in account's appearance follows it, puts its mode, colours, style, transparency, density,
    /// colour coding and text size in place on this computer (saved in its display settings). Field mode keeps its own style.
    /// Returns true when something was applied. Call on the UI thread.
    /// </summary>
    public static bool ApplyForSignedIn()
    {
        if (Read(AccountPreferences.Appearance()) is not { } values) return false;
        // Stored before the current design system (an older version wrote it): Crystal and Balanced once, then stored
        // again under the current version, so it is not moved back at the next sign-in (D-NEW-DS).
        var migrated = DesignSystem.Migrate(values);
        var s = UiScaleService.Settings;
        var a = values.Appearance;
        s.Theme = ThemeService.NormalizeMode(a.Mode ?? s.Theme);
        s.Colours = ThemeService.NormalizeColours(a.Colours ?? s.Colours);
        s.Style = UiStyleService.Normalize(a.Style ?? s.Style);
        s.ReduceTransparency = a.ReduceTransparency;
        s.Density = UiDensityService.Normalize(a.Density ?? s.Density);
        if (values.TextSize is { } size) s.UserScaleMultiplier = Math.Clamp(size, 0.7, 1.5);
        ThemeService.Apply(s.Theme, s.Colours);
        UiStyleService.Apply(FieldMode.StyleFor(FieldMode.Current, s.Style));
        UiStyleService.Refresh();
        UiDensityService.Apply(s.Density);
        AccessibilityService.Refresh();
        if (a.ColourCoding is not null && GlobalConfig.currentUser?.UserId is { } id)
        {
            var level = ColourCodingService.Parse(a.ColourCoding);
            ColourCodingService.Apply(level);
            ColourCodingStore.Default.Save(id, ColourCodingState.Chosen(level));
        }
        UiScaleService.Save();
        if (migrated) Push();
        return true;
    }
}
