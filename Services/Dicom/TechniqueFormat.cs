using System.Collections.Generic;
using System.Globalization;

namespace Olympus_2.Services.Dicom;

/// <summary>
/// Formats the technique values (kVp, mA, TR and so on) shown over an image. Pure, so the rule can be tested
/// without a window.
/// </summary>
public static class TechniqueFormat
{
    /// <summary>
    /// The technique names in the order the corner text lists them. The reconstruction (method and strength, e.g. "SAFIRE2 3") is the
    /// line after the kernel; an FBP image has none.
    /// </summary>
    public static readonly IReadOnlyList<string> CornerOrder = new[]
    {
        "kVp", "mA", "Exposure (mAs)", "Sequence", "TR", "TE", "TI", "Flip angle", "Kernel", PrivateReconstruction.TechniqueName,
        "Slice thickness", "CTDIvol", "Pitch", "FOV", "Field strength", "Coil",
    };

    /// <summary>The unit shown after a technique value with the given name; empty when it has none.</summary>
    public static string Unit(string name) => name switch
    {
        "kVp" => "kV",
        "mA" => "mA",
        "Exposure (mAs)" => "mAs",
        "CTDIvol" => "mGy",
        "Slice thickness" or "FOV" or "SID" or "SOD" => "mm",
        "TR" or "TE" or "TI" => "ms",
        "Flip angle" => "°",
        "Field strength" => "T",
        _ => string.Empty,
    };

    /// <summary>
    /// A CTDIvol for display: two decimals, a point, then the unit ("9.85 mGy"), whatever the culture. Display only: the
    /// stored and exported value keeps all its digits.
    /// </summary>
    public static string CtdivolText(double mgy) => mgy.ToString("0.00", CultureInfo.InvariantCulture) + " " + Unit("CTDIvol");

    /// <summary>
    /// The value with its unit, e.g. "120 kV" or "90°". A value that is not a number is returned as it is.
    /// Numbers are shown to six decimal places at most, in the current culture; CTDIvol to two decimals
    /// (<see cref="CtdivolText"/>).
    /// </summary>
    public static string Value(string name, string raw)
    {
        if (!double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var v))
        {
            return raw;
        }

        if (name == "CTDIvol")
        {
            return CtdivolText(v);
        }

        var number = v.ToString("0.######", CultureInfo.CurrentCulture);
        var unit = Unit(name);
        if (unit.Length == 0)
        {
            return number;
        }

        return unit == "°" ? number + unit : number + " " + unit;
    }

    /// <summary>
    /// The value for the corner text: <see cref="Value"/> with a short caption in front for a few names
    /// (for example "Slice 5 mm"). Names with no caption return the value alone.
    /// </summary>
    public static string Corner(string name, string raw)
    {
        var value = Value(name, raw);
        var caption = name switch
        {
            "kVp" or "mA" or "Exposure (mAs)" or "Kernel" or PrivateReconstruction.TechniqueName or "Sequence" or "Coil" or "Field strength" => null,
            "Slice thickness" => "Slice",
            "Flip angle" => "Flip",
            _ => name,
        };

        return caption is null ? value : caption + " " + value;
    }
}
