using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using Olympus_2.Services.Notifications;

namespace Olympus_2.Services;

/// <summary>Settings › Appearance as it travels in a settings file (SET.10).</summary>
public sealed class PortableAppearance
{
    public string? Mode { get; set; }
    public string? Colours { get; set; }
    public string? Style { get; set; }
    public bool ReduceTransparency { get; set; }
    public string? Density { get; set; }
    public string? ColourCoding { get; set; }
}

/// <summary>
/// Export My Settings / Import My Settings (SET.10): the settings that follow a person to another computer, in one JSON file:
/// appearance, accessibility, region, start page, notification choices and the sidebar's pages. Text size and window,
/// simulation, the DICOM listener and the sync connection belong to the computer and are never in it. Any part may be missing
/// (left as it is on import).
/// </summary>
public sealed class PortableSettings
{
    public const string FormatName = "olympus-settings";
    public const int CurrentVersion = 1;
    public const string Extension = "olympus-settings.json";

    /// <summary>Always <see cref="FormatName"/> in a file Olympus wrote (<see cref="ToJson"/> sets it); a file without it is refused.</summary>
    public string Format { get; set; } = "";
    public int Version { get; set; } = CurrentVersion;
    public DateTime Exported { get; set; }
    public PortableAppearance? Appearance { get; set; }
    public AccessibilityOptions? Accessibility { get; set; }
    public RegionOptions? Region { get; set; }
    public string? StartOn { get; set; }

    /// <summary>The notification choices (read state and the summary's last day are left out).</summary>
    public NotificationUserState? Notifications { get; set; }

    /// <summary>The sidebar's hidden pages, order and start collapsed (SET.15).</summary>
    public SidebarLayout? Sidebar { get; set; }

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public string ToJson()
    {
        Format = FormatName;
        return JsonSerializer.Serialize(this, Options);
    }

    /// <summary>Reads a settings file; <see cref="InvalidDataException"/> with a sentence for the user when it is not one.</summary>
    public static PortableSettings Read(string json)
    {
        PortableSettings? file;
        try
        {
            file = JsonSerializer.Deserialize<PortableSettings>(json, Options);
        }
        catch (JsonException e)
        {
            throw new InvalidDataException("This file is not an Olympus settings file.", e);
        }
        if (file is null || file.Format != FormatName) throw new InvalidDataException("This file is not an Olympus settings file.");
        if (file.Version > CurrentVersion)
            throw new InvalidDataException("This settings file was made by a newer Olympus. Update Olympus, then import it again.");
        if (file.Notifications is { } n)
        {
            n.Read = new();
            n.LastSummaryDay = null;
        }
        return file;
    }

    /// <summary>"olympus-settings-jsmith-2026-12-11.olympus-settings.json".</summary>
    public static string FileNameFor(string? username, DateTime when) =>
        $"olympus-settings-{(string.IsNullOrWhiteSpace(username) ? "me" : username.Trim())}-{when:yyyy-MM-dd}.{Extension}";
}
