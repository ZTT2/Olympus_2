using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using FellowOakDicom;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Audit;

namespace Olympus_2.Services.Dicom;

/// <summary>The software version and part serials an image file names (Q13); null where the file says nothing.</summary>
public sealed record DeviceParts(string? SoftwareVersion, string? DetectorSerial, string? TubeSerial);

/// <summary>The DICOM fields a make writes its detector and tube serial numbers in; null = only the standard field is read.</summary>
public sealed record MakePartTags(string? Detector, string? Tube);

/// <summary>
/// Which DICOM fields tell the software version, the detector and the X-ray tube of the device that made an image (Q13). Software
/// Versions (0018,1020) and Detector ID (0018,700A) are standard; the standard has no tube serial number except X-Ray Source ID
/// (0018,9367) in multi-energy CT, so most makes keep it in a private field. An administrator sets that field for a make (a synced
/// setting); nothing is guessed when it is not set. Read from the source file while a series is saved: the saved copy keeps no
/// private fields.
/// </summary>
public static class DevicePartTags
{
    public const string SettingKey = "DevicePartTags";

    private const string StandardSoftware = "0018,1020", StandardDetector = "0018,700A", StandardTube = "0018,9367";

    /// <summary>The fields of each make, by the make's name as the units store it.</summary>
    public static IReadOnlyDictionary<string, MakePartTags> Load() => Parse(AppSettings.Get(SettingKey));

    public static IReadOnlyDictionary<string, MakePartTags> Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return Empty;
        try
        {
            return new Dictionary<string, MakePartTags>(JsonSerializer.Deserialize<Dictionary<string, MakePartTags>>(json) ?? new(), StringComparer.OrdinalIgnoreCase);
        }
        catch (JsonException)
        {
            return Empty;
        }
    }

    private static readonly IReadOnlyDictionary<string, MakePartTags> Empty = new Dictionary<string, MakePartTags>(StringComparer.OrdinalIgnoreCase);

    /// <summary>The fields set for a make: the same name, or one name holding the other ("Siemens" and "SIEMENS Healthineers").</summary>
    public static MakePartTags For(string? make, IReadOnlyDictionary<string, MakePartTags> all) =>
        string.IsNullOrWhiteSpace(make) ? new MakePartTags(null, null)
        : all.TryGetValue(make.Trim(), out var exact) ? exact
        : all.Where(p => p.Key.Contains(make.Trim(), StringComparison.OrdinalIgnoreCase) || make.Contains(p.Key, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(p => p.Key.Length).Select(p => p.Value).FirstOrDefault() ?? new MakePartTags(null, null);

    /// <summary>Saves a make's fields for the practice (administrators only); both empty removes the make.</summary>
    public static void Save(string make, string? detector, string? tube)
    {
        if (GlobalConfig.currentUser?.IsAdministrator != true) throw new UnauthorizedAccessException("Only an administrator sets these fields.");
        var tags = new MakePartTags(Checked(detector), Checked(tube));
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var stored = AppSettings.Get(transaction, SettingKey);
        var all = new SortedDictionary<string, MakePartTags>(Parse(stored).ToDictionary(p => p.Key, p => p.Value), StringComparer.OrdinalIgnoreCase);
        var before = all.GetValueOrDefault(make.Trim());
        if (tags.Detector is null && tags.Tube is null) all.Remove(make.Trim());
        else all[make.Trim()] = tags;
        AppSettings.Set(transaction, SettingKey, JsonSerializer.Serialize(all));
        AuditTrail.RecordChanges(transaction, "AppSettings", SettingKey, new (string, string?, string?)[]
        {
            ($"{make.Trim()} detector", before?.Detector, tags.Detector), ($"{make.Trim()} tube", before?.Tube, tags.Tube)
        });
        transaction.Commit();
    }

    private static string? Checked(string? text) => string.IsNullOrWhiteSpace(text) ? null
        : Normalise(text) ?? throw new ArgumentException($"\"{text.Trim()}\" is not a field of the device. Type a private field, as 0019,1010, or one of group 0018.");

    /// <summary>
    /// "(0019,10B2)", "0019 10b2" and "001910B2" as "0019,10B2"; null when it is not a private field (odd group) or a field of group 0018.
    /// Every other group can name the patient, the staff or the study, so it is never read as a part, whatever the stored setting says.
    /// </summary>
    public static string? Normalise(string? text)
    {
        var hex = new string((text ?? "").Where(char.IsAsciiHexDigit).ToArray());
        var other = (text ?? "").Any(c => !char.IsAsciiHexDigit(c) && !char.IsWhiteSpace(c) && c is not ('(' or ')' or ','));
        if (other || hex.Length != 8) return null;
        var group = ushort.Parse(hex.AsSpan(0, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        return group == 0x0018 || group % 2 == 1 ? $"{hex[..4]},{hex[4..]}".ToUpperInvariant() : null;
    }

    /// <summary>What the file says of its device's software and parts, with the make's own fields before the standard ones.</summary>
    public static DeviceParts Read(DicomDataset ds, MakePartTags make) => new(
        Find(ds, StandardSoftware),
        (Normalise(make.Detector) is { } d ? Find(ds, d) : null) ?? Find(ds, StandardDetector),
        (Normalise(make.Tube) is { } t ? Find(ds, t) : null) ?? Find(ds, StandardTube));

    /// <summary>The first text value of a field, in the data set or in its sequences (enhanced images keep the device there).</summary>
    private static string? Find(DicomDataset ds, string tag, int depth = 0)
    {
        var group = ushort.Parse(tag.AsSpan(0, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        var element = ushort.Parse(tag.AsSpan(5, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        foreach (var item in ds)
            if (item.Tag.Group == group && item.Tag.Element == element && item is DicomElement value && Text(value) is { } text)
                return text;
        if (depth >= 4) return null;
        foreach (var sequence in ds.OfType<DicomSequence>())
            foreach (var inner in sequence.Items.Take(2))
                if (Find(inner, tag, depth + 1) is { } found) return found;
        return null;
    }

    private const int MaxLength = 120;

    private static string? Text(DicomElement element)
    {
        // A private field of an unknown type is read as text; a value that is not text (a number block, a picture) is not a serial number.
        if (element is DicomOtherByte or DicomUnknown && element.Length > MaxLength) return null;
        string text;
        try
        {
            text = element is DicomOtherByte or DicomUnknown
                ? System.Text.Encoding.ASCII.GetString(element.Buffer.Data)
                : string.Join(" ", Enumerable.Range(0, element.Count).Select(element.Get<string>).Where(v => !string.IsNullOrWhiteSpace(v)).Select(v => v.Trim()));
        }
        catch (Exception e) when (e is DicomDataException or InvalidCastException or FormatException or NotSupportedException)
        {
            return null;
        }

        text = text.Trim().Trim('\0').Trim();
        if (text.Length == 0 || text.Any(char.IsControl)) return null;
        return text.Length > MaxLength ? text[..MaxLength] : text;
    }
}
