using System;
using FellowOakDicom;

namespace Olympus_2.Services.Dicom;

/// <summary>
/// The markers that make a DICOM file recognisably simulated (phantom-simulation plan, section 2.7). Only
/// <see cref="DicomSimulationWriter"/> writes them; <see cref="IsSimulated(DicomDataset)"/> and the series loader
/// recognise a file by ANY one of them, so a file that lost most of them (a re-export, an anonymiser) is still caught.
/// </summary>
public static class SimulationMarkers
{
    /// <summary>Synthetic Data (0008,001C), CS. Written as the number because older dictionaries lack the name.</summary>
    public static readonly DicomTag SyntheticData = new(0x0008, 0x001C);

    public const string SyntheticDataYes = "YES";
    public const string ImageTypeToken = "SIMULATED";
    public const string PatientName = "SIMULATED^PHANTOM";
    public const string Manufacturer = "Olympus simulation";
    public const string PatientIdPrefix = "OLYMPUS-SIM-";
    public const string SerialPrefix = "SIM-";

    /// <summary>Private creator of the block that holds the study fingerprint JSON.</summary>
    public const string PrivateCreator = "OLYMPUS SIMULATION";

    /// <summary>Lowest and highest element of a private creator slot, (gggg,0010) to (gggg,00FF).</summary>
    private const ushort FirstCreatorElement = 0x10, LastCreatorElement = 0xFF;

    /// <summary>True when <paramref name="element"/> (of an odd group) is a private creator slot.</summary>
    public static bool IsCreatorSlot(ushort group, ushort element) =>
        (group & 1) == 1 && element is >= FirstCreatorElement and <= LastCreatorElement;

    /// <summary>True when the text of a private creator slot names this application's simulation block.</summary>
    public static bool IsSimulationCreator(string? value) => string.Equals(value?.Trim(), PrivateCreator, StringComparison.Ordinal);

    /// <summary>True when any marker is present in <paramref name="ds"/>.</summary>
    public static bool IsSimulated(DicomDataset ds)
    {
        if (Text(ds, SyntheticData) is { } synthetic && string.Equals(synthetic, SyntheticDataYes, StringComparison.OrdinalIgnoreCase)) return true;
        if (ds.TryGetValues<string>(DicomTag.ImageType, out var types) && types is not null)
            foreach (var type in types)
                if (HasImageTypeToken(type)) return true;
        if (string.Equals(Text(ds, DicomTag.PatientName), PatientName, StringComparison.OrdinalIgnoreCase)) return true;
        if (string.Equals(Text(ds, DicomTag.Manufacturer), Manufacturer, StringComparison.OrdinalIgnoreCase)) return true;
        foreach (var item in ds)
            if (IsCreatorSlot(item.Tag.Group, item.Tag.Element) && item is DicomElement e && e.Count > 0 && IsSimulationCreator(e.Get<string>(0)))
                return true;
        return false;
    }

    /// <summary>True when the backslash-joined Image Type has a SIMULATED value.</summary>
    public static bool HasImageTypeToken(string? imageType)
    {
        if (string.IsNullOrEmpty(imageType)) return false;
        foreach (var part in imageType.Split('\\'))
            if (string.Equals(part.Trim(), ImageTypeToken, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    private static string? Text(DicomDataset ds, DicomTag tag)
    {
        if (!ds.Contains(tag)) return null;
        try { return ds.GetString(tag)?.Trim(); }
        catch (DicomDataException) { return null; }
    }
}
