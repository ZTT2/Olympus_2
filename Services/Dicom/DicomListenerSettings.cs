using System;
using System.IO;
using System.Text.Json;
using Olympus_2.Data;

namespace Olympus_2.Services.Dicom;

/// <summary>
/// This computer's DICOM listener (Settings › DICOM Listener, idea DCM.19): whether scanners may send images to Olympus, the AE title
/// they call it by, the port and the folder the images are written to. Stored as <c>dicom-listener.json</c> in the data folder (like
/// <c>compute-settings.json</c>): it belongs to this installation, is never synced and is not in the AppSettings table.
/// </summary>
/// <param name="Enabled">Receive images from scanners. Off by default: the port is bound only while this is on.</param>
/// <param name="AeTitle">The called AE title a sender must use (1 to 16 characters, compared exactly after trimming).</param>
/// <param name="Port">The TCP port (1 to 65535).</param>
/// <param name="ImportFolder">Where received images go, one folder per series; blank means <see cref="DefaultImportFolder"/>.</param>
public sealed record DicomListenerSettings(bool Enabled, string AeTitle, int Port, string? ImportFolder)
{
    public const string FileName = "dicom-listener.json";
    public const string DefaultAeTitle = "OLYMPUS";
    public const int DefaultPort = 11112;
    public const int MaximumAeTitleLength = 16;

    /// <summary>The default import folder's name, inside the data folder.</summary>
    public const string InboxFolderName = "DicomInbox";

    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    /// <summary>Off, OLYMPUS, 11112, the data folder's DicomInbox.</summary>
    public static DicomListenerSettings Default => new(false, DefaultAeTitle, DefaultPort, null);

    /// <summary><c>DicomInbox</c> in this installation's data folder.</summary>
    public static string DefaultImportFolder => Path.Combine(GlobalConfig.appFolder, InboxFolderName);

    /// <summary>The folder images are written to: the chosen one, or <see cref="DefaultImportFolder"/> when none is chosen.</summary>
    public string ImportFolderPath => string.IsNullOrWhiteSpace(ImportFolder) ? DefaultImportFolder : ImportFolder.Trim();

    /// <summary>
    /// The clinical AE title (phantomless QA, B4.06): images a scanner or PACS sends to this AE title are measured for their noise level
    /// and dropped, never written to disk (<see cref="ClinicalNoiseMonitor"/>). Blank (the default) turns it off. Must differ from
    /// <see cref="AeTitle"/>.
    /// </summary>
    public string? ClinicalAeTitle { get; init; }

    /// <summary>The clinical AE title trimmed, or null when it is blank (off).</summary>
    public string? TrimmedClinicalAeTitle => string.IsNullOrWhiteSpace(ClinicalAeTitle) ? null : ClinicalAeTitle.Trim();

    /// <summary>Null when the clinical AE title is blank or usable, otherwise one sentence saying why not.</summary>
    public static string? ClinicalAeTitleProblem(string? clinicalAeTitle, string? aeTitle)
    {
        if (string.IsNullOrWhiteSpace(clinicalAeTitle)) return null;
        if (AeTitleProblem(clinicalAeTitle) is { } problem) return "Clinical AE title: " + char.ToLowerInvariant(problem[0]) + problem[1..];
        return string.Equals(clinicalAeTitle.Trim(), (aeTitle ?? string.Empty).Trim(), StringComparison.Ordinal)
            ? "The clinical AE title must differ from the AE title."
            : null;
    }

    /// <summary>The AE title as it is compared and shown (trimmed).</summary>
    public string TrimmedAeTitle => (AeTitle ?? string.Empty).Trim();

    /// <summary>Null when the AE title is usable, otherwise one sentence saying why not.</summary>
    public static string? AeTitleProblem(string? aeTitle)
    {
        var trimmed = (aeTitle ?? string.Empty).Trim();
        if (trimmed.Length == 0) return "Enter an AE title.";
        if (trimmed.Length > MaximumAeTitleLength) return $"The AE title can have at most {MaximumAeTitleLength} characters.";
        foreach (var c in trimmed)
        {
            // DICOM AE: the default character repertoire without control characters and without the backslash.
            if (c < ' ' || c > '~' || c == '\\') return "The AE title can have only letters, digits, spaces and plain punctuation (no backslash).";
        }
        return null;
    }

    /// <summary>Null when the port is usable, otherwise one sentence saying why not.</summary>
    public static string? PortProblem(int port) => port is >= 1 and <= 65535 ? null : "The port must be a whole number from 1 to 65535.";

    /// <summary>The first problem of these settings (AE title, then port), or null when they can be used.</summary>
    public string? Problem => AeTitleProblem(AeTitle) ?? ClinicalAeTitleProblem(ClinicalAeTitle, AeTitle) ?? PortProblem(Port);

    /// <summary>The settings stored in the data folder, or <see cref="Default"/> when there are none or they can't be read (logged).</summary>
    public static DicomListenerSettings Load() => Load(GlobalConfig.appFolder);

    /// <summary>The settings stored in <paramref name="appFolder"/>, or <see cref="Default"/>; an unusable AE title or port reads as its default.</summary>
    public static DicomListenerSettings Load(string appFolder)
    {
        var path = Path.Combine(appFolder, FileName);
        try
        {
            if (File.Exists(path) && JsonSerializer.Deserialize<DicomListenerSettings>(File.ReadAllText(path), Options) is { } read)
            {
                return read with
                {
                    AeTitle = AeTitleProblem(read.AeTitle) is null ? read.TrimmedAeTitle : DefaultAeTitle,
                    Port = PortProblem(read.Port) is null ? read.Port : DefaultPort,
                    ImportFolder = string.IsNullOrWhiteSpace(read.ImportFolder) ? null : read.ImportFolder.Trim(),
                    ClinicalAeTitle = ClinicalAeTitleProblem(read.ClinicalAeTitle, read.AeTitle) is null ? read.TrimmedClinicalAeTitle : null,
                };
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
        {
            LogService.Warn($"Using the default DICOM listener settings ({FileName} unreadable)", e);
        }
        return Default;
    }

    /// <summary>Saves the settings to the data folder; false (logged) when the file can't be written. Refuses settings with a <see cref="Problem"/>.</summary>
    public static bool Save(DicomListenerSettings settings) => Save(settings, GlobalConfig.appFolder);

    /// <summary>Saves the settings to <paramref name="appFolder"/>; false (logged) when the file can't be written.</summary>
    public static bool Save(DicomListenerSettings settings, string appFolder)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (settings.Problem is { } problem) throw new ArgumentException(problem, nameof(settings));
        var stored = settings with
        {
            AeTitle = settings.TrimmedAeTitle,
            ImportFolder = string.IsNullOrWhiteSpace(settings.ImportFolder) ? null : settings.ImportFolder.Trim(),
            ClinicalAeTitle = settings.TrimmedClinicalAeTitle,
        };
        try
        {
            Directory.CreateDirectory(appFolder);
            File.WriteAllText(Path.Combine(appFolder, FileName), JsonSerializer.Serialize(stored, Options));
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            LogService.Error($"Could not save {FileName}", e);
            return false;
        }
    }
}
