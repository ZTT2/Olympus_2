using System.Collections.Generic;
using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Threading;
using Olympus_2.Data;

namespace Olympus_2.Services;

/// <summary>
/// User-tunable display settings, stored as display-settings.json in the Olympus data folder.
/// The file is created with defaults on first launch so it can be edited by hand.
/// </summary>
public sealed class DisplaySettings
{
    /// <summary>Logical resolution the views were designed for. Every other screen is scaled relative to this.</summary>
    public double ReferenceWidth { get; set; } = 2560;
    public double ReferenceHeight { get; set; } = 1440;

    /// <summary>Lower bound so text stays readable on small laptop panels (layouts reflow below this).</summary>
    public double MinScale { get; set; } = 0.6;

    /// <summary>Upper bound so very large / low-DPI displays do not get comically large controls.</summary>
    public double MaxScale { get; set; } = 2.5;

    /// <summary>Multiplier applied after auto-detection (e.g. 1.1 = everything 10% larger).</summary>
    public double UserScaleMultiplier { get; set; } = 1.0;

    /// <summary>Fixed scale that bypasses auto-detection entirely (null = automatic).</summary>
    public double? ScaleOverride { get; set; }

    /// <summary>Launch full screen (true) or maximized with normal window controls (false).</summary>
    public bool StartFullScreen { get; set; } = true;

    /// <summary>
    ///     Settings › Appearance › Mode: "Dark", "Light" or "System" (follow the operating system). Files saved
    ///     before Mode and Colours were separate may hold a full theme name ("Nord Dark"); loading splits it.
    /// </summary>
    public string Theme { get; set; } = ThemeService.Dark;

    /// <summary>Settings › Appearance › Colours: the colour family ("Olympus", "Nord", …).</summary>
    public string Colours { get; set; } = ThemeService.Olympus;

    /// <summary>Settings › Appearance › Style: how surfaces, buttons and inputs are drawn ("Crystal", the default; "Modern", …).</summary>
    public string Style { get; set; } = UiStyleService.DefaultName;

    /// <summary>
    ///     The design system version these settings were last moved to (<see cref="Services.DesignSystem" />). 0 in a file saved
    ///     before it: loading moves the Style to Crystal once.
    /// </summary>
    public int DesignSystem { get; set; }

    /// <summary>Settings › Appearance › Reduce transparency: the translucent styles (StyleRecipe.Translucent) draw their panels solid.</summary>
    public bool ReduceTransparency { get; set; }

    /// <summary>Settings › Appearance › Density: "Comfortable" (as designed) or "Compact" (lower rows, smaller paddings).</summary>
    public string Density { get; set; } = UiDensityService.Comfortable;

    /// <summary>The Sim Med panels that were in their own windows, and where, to reopen them with the page (D153).</summary>
    public List<Models.SimMed.SimMedPanelPlacement> SimMedPanels { get; set; } = [];

    /// <summary>The Sim Med rig boards of this installation (D156).</summary>
    public Models.SimMed.SimMedDeviceSettings SimMedDevices { get; set; } = new();

    /// <summary>Sim Med turns its page dark while a scenario runs (SMD-06); the rest of the app keeps its theme.</summary>
    public bool SimMedDarkWhileLive { get; set; } = true;

    /// <summary>Settings › Accessibility (SET.07).</summary>
    public AccessibilityOptions Accessibility { get; set; } = new();

    /// <summary>Settings › Exports (Q17): where and under which name PDF, CSV and ZIP exports are filed.</summary>
    public ExportOptions Exports { get; set; } = new();

    /// <summary>Settings › Writing aids (Q25, Q60, Q61).</summary>
    public WritingOptions Writing { get; set; } = new();

    /// <summary>Settings › Region (SET.01): date format, clock, first day of the week and decimal separator.</summary>
    public RegionOptions Region { get; set; } = new();

    /// <summary>Settings › Text size and window › Field mode (SET.18).</summary>
    public FieldModeOptions FieldMode { get; set; } = new();
}

/// <summary>
/// Detects the monitor the app is shown on and computes one uniform scale factor so the UI
/// occupies the same proportion of the screen on every monitor and OS.
///
/// Avalonia already converts physical pixels to device-independent pixels (DIPs) using the OS
/// scaling setting (Windows display scaling, macOS Retina, GNOME/KDE scale). This service works
/// in DIPs, so a 4K panel at 150% and a 1440p panel at 100% both resolve to 2560x1440 DIPs and
/// render identically, while a 1080p panel at 100% gets a 0.75x scale instead of overflowing.
///
/// Overrides (highest priority first):
///   1. OLYMPUS_UI_SCALE environment variable, e.g. OLYMPUS_UI_SCALE=1.25
///   2. ScaleOverride in display-settings.json
///   3. Automatic detection x UserScaleMultiplier
/// </summary>
public static class UiScaleService
{
    private const string SettingsFileName = "display-settings.json";

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public static DisplaySettings Settings { get; } = LoadSettings();

    /// <summary>Raised after <see cref="Save"/> so open windows re-apply scale and window mode.</summary>
    public static event EventHandler? SettingsChanged;

    private static string SettingsPath => Path.Combine(GlobalConfig.appFolder, SettingsFileName);

    /// <summary>Writes the current settings to display-settings.json and tells open windows to re-apply them.</summary>
    public static bool Save()
    {
        Sanitize(Settings);
        var ok = true;
        try
        {
            Directory.CreateDirectory(GlobalConfig.appFolder);
            File.WriteAllText(SettingsPath, JsonSerializer.Serialize(Settings, JsonOptions));
        }
        catch (Exception e)
        {
            LogService.Error($"Could not save {SettingsPath}", e);
            ok = false;
        }

        SettingsChanged?.Invoke(null, EventArgs.Empty);
        return ok;
    }

    /// <summary>True when OLYMPUS_UI_SCALE holds a usable (positive number) scale, which overrides the saved scale settings.</summary>
    public static bool EnvironmentOverridesScale => TryGetEnvScale(out _);

    private static bool TryGetEnvScale(out double scale)
    {
        var env = Environment.GetEnvironmentVariable("OLYMPUS_UI_SCALE");
        return double.TryParse(env, NumberStyles.Float, CultureInfo.InvariantCulture, out scale) && scale > 0;
    }

    public static double CurrentScale { get; private set; } = 1.0;

    /// <summary>Raised when <see cref="Update"/> records a different scale, so secondary windows follow the main window.</summary>
    public static event EventHandler<double>? ScaleChanged;

    /// <summary>Human-readable description of the last detection, written to the console log.</summary>
    public static string LastDetection { get; private set; } = "not yet detected";

    /// <summary>Scale for a logical (DIP) area, applying overrides and clamping.</summary>
    public static double ComputeScale(Size logicalArea)
    {
        var forced = GetForcedScale();
        if (forced is { } f)
            return f;

        if (logicalArea.Width <= 0 || logicalArea.Height <= 0)
            return CurrentScale;

        var widthRatio = logicalArea.Width / Settings.ReferenceWidth;
        var heightRatio = logicalArea.Height / Settings.ReferenceHeight;

        // Fit the reference canvas inside the screen. On 16:10 or 3:2 displays (MacBooks,
        // Surface) the width limits the scale and the extra height becomes usable space.
        var scale = Math.Min(widthRatio, heightRatio) * Settings.UserScaleMultiplier;
        return Math.Clamp(scale, Settings.MinScale, Settings.MaxScale);
    }

    /// <summary>Logical (DIP) size of a screen: physical pixels divided by the OS scaling factor.</summary>
    public static Size LogicalSize(Screen screen)
    {
        var scaling = screen.Scaling > 0 ? screen.Scaling : 1.0;
        return new Size(screen.Bounds.Width / scaling, screen.Bounds.Height / scaling);
    }

    /// <summary>Records and returns the scale for the given screen (and optional actual client area).</summary>
    public static double Update(Screen? screen, Size? clientArea)
    {
        double scale;
        if (screen is not null)
        {
            var logical = LogicalSize(screen);

            // If the window is smaller than the monitor (windowed mode, macOS menu bar, etc.)
            // fit to the area actually available so nothing is cut off.
            var target = logical;
            if (clientArea is { Width: > 0, Height: > 0 } c &&
                (c.Width < logical.Width - 1 || c.Height < logical.Height - 1))
                target = new Size(Math.Min(c.Width, logical.Width), Math.Min(c.Height, logical.Height));

            scale = ComputeScale(target);
            LastDetection = string.Format(CultureInfo.InvariantCulture,
                "{0}: {1}x{2} px @ {3:0.##}x OS scaling = {4:0}x{5:0} DIP, using {6:0}x{7:0} -> UI scale {8:0.###}{9}",
                string.IsNullOrWhiteSpace(screen.DisplayName) ? (screen.IsPrimary ? "Primary display" : "Display") : screen.DisplayName,
                screen.Bounds.Width, screen.Bounds.Height, screen.Scaling,
                logical.Width, logical.Height, target.Width, target.Height, scale,
                GetForcedScale() is null ? string.Empty : " (forced)");
        }
        else
        {
            scale = ComputeScale(clientArea ?? default);
            LastDetection = string.Format(CultureInfo.InvariantCulture,
                "No screen info; client area {0:0}x{1:0} DIP -> UI scale {2:0.###}",
                clientArea?.Width ?? 0, clientArea?.Height ?? 0, scale);
        }

        var changed = Math.Abs(scale - CurrentScale) >= 0.001;
        CurrentScale = scale;
        if (changed && ScaleChanged is { } handlers)
        {
            // Each window follows on its own: one that throws must not stop the others, nor the main window, which
            // applies its own transform after this returns.
            foreach (var handler in handlers.GetInvocationList().Cast<EventHandler<double>>())
            {
                try
                {
                    handler(null, scale);
                }
                catch (Exception e)
                {
                    LogService.Error("A window could not follow the UI scale change", e);
                }
            }
        }
        return scale;
    }

    /// <summary>Scales everything inside <paramref name="host"/> (laid out against the reference canvas) by <paramref name="scale"/>.</summary>
    public static void ApplyScale(LayoutTransformControl host, double scale)
    {
        host.LayoutTransform = new ScaleTransform(scale, scale);
        ApplyInputEdge(scale);
    }

    /// <summary>Resource key of the edge thickness of a text box (Styles/Controls.axaml), set by <see cref="ApplyScale"/>.</summary>
    public const string InputBorderThicknessKey = "InputBorderThickness";

    /// <summary>
    /// The width of an input's edge on the reference canvas at <paramref name="scale"/>: one pixel of the screen, so the edge stays a
    /// whole line when the UI is scaled down (a 1 px edge at 0.66 drew as a faint, partly missing line on the sign-in screen); never
    /// thinner than 1 and never thicker than 2.
    /// </summary>
    public static double InputEdgeWidth(double scale) => scale > 0 ? Math.Clamp(1 / scale, 1, 2) : 1;

    /// <summary>Sets the app's <see cref="InputBorderThicknessKey"/> resource for <paramref name="scale"/>.</summary>
    internal static void ApplyInputEdge(double scale)
    {
        if (Application.Current is not { } app) return;
        app.Resources[InputBorderThicknessKey] = new Thickness(InputEdgeWidth(scale));
    }

    /// <summary>
    /// For a secondary window (the DICOM viewer window, the side panel window): applies the main window's current scale
    /// to <paramref name="host"/> now and again whenever it changes, until <paramref name="window"/> closes.
    /// <paramref name="onScale"/> runs with each scale, e.g. to scale the window's minimum size.
    /// </summary>
    public static void FollowScale(Window window, LayoutTransformControl host, Action<double>? onScale = null)
    {
        void Apply(double scale)
        {
            ApplyScale(host, scale);
            onScale?.Invoke(scale);
        }

        void OnScaleChanged(object? sender, double scale)
        {
            if (Dispatcher.UIThread.CheckAccess()) Apply(scale);
            else Dispatcher.UIThread.Post(() => Apply(scale));
        }

        Apply(CurrentScale);
        ScaleChanged += OnScaleChanged;
        window.Closed += (_, _) => ScaleChanged -= OnScaleChanged;
    }

    private static double? GetForcedScale()
    {
        if (TryGetEnvScale(out var envScale))
            return Math.Clamp(envScale, 0.25, 4.0);

        if (Settings.ScaleOverride is double o && o > 0)
            return Math.Clamp(o, 0.25, 4.0);

        return null;
    }

    private static DisplaySettings LoadSettings()
    {
        var path = SettingsPath;
        try
        {
            if (File.Exists(path))
            {
                var loaded = JsonSerializer.Deserialize<DisplaySettings>(File.ReadAllText(path), JsonOptions);
                if (loaded is not null)
                {
                    // Saved before the current design system: Crystal once, Mode and Colours kept (D333).
                    if (DesignSystem.Migrate(loaded))
                    {
                        LogService.Info($"Display settings moved to design system {DesignSystem.Version} (style {loaded.Style})");
                        File.WriteAllText(path, JsonSerializer.Serialize(Sanitize(loaded), JsonOptions));
                    }
                    return Sanitize(loaded);
                }
            }

            var defaults = new DisplaySettings { DesignSystem = DesignSystem.Version };
            Directory.CreateDirectory(GlobalConfig.appFolder);
            File.WriteAllText(path, JsonSerializer.Serialize(defaults, JsonOptions));
            return defaults;
        }
        catch (Exception e)
        {
            LogService.Warn($"Could not read {path}, using defaults", e);
            return new DisplaySettings();
        }
    }

    internal static DisplaySettings Sanitize(DisplaySettings s)
    {
        if (s.ReferenceWidth <= 0) s.ReferenceWidth = 2560;
        if (s.ReferenceHeight <= 0) s.ReferenceHeight = 1440;
        if (s.MinScale <= 0) s.MinScale = 0.6;
        if (s.MaxScale < s.MinScale) s.MaxScale = Math.Max(s.MinScale, 2.5);
        if (s.UserScaleMultiplier <= 0) s.UserScaleMultiplier = 1.0;
        if (s.ScaleOverride is <= 0) s.ScaleOverride = null;
        // A full theme name from before Mode and Colours were separate: "Nord Dark" → Dark + Nord.
        if (!ThemeService.Modes.Contains(s.Theme?.Trim() ?? "", StringComparer.OrdinalIgnoreCase)
            && ThemeService.Find(s.Theme) is not null)
            (s.Theme, s.Colours) = ThemeService.Split(s.Theme);
        s.Theme = ThemeService.NormalizeMode(s.Theme);
        s.Colours = ThemeService.NormalizeColours(s.Colours);
        s.Style = UiStyleService.Normalize(s.Style);
        s.Density = UiDensityService.Normalize(s.Density);
        s.Exports ??= new ExportOptions();
        s.Writing ??= new WritingOptions();
        return s;
    }
}
