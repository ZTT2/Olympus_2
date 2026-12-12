using System.Collections.Generic;
using System.Linq;

namespace Olympus_2.Models.Training;

/// <summary>One line of the data a physicist entered for a measurement; one line of a case holds the mistake.</summary>
public sealed record MeterLine(string Label, string Value, bool IsMistake = false);

/// <summary>A test-equipment mistake case (SPH.08): the measurement, the data as entered, and why the wrong line is wrong.</summary>
public sealed record MeterCase(string Key, string Title, string Setting, IReadOnlyList<MeterLine> Lines, string Explanation)
{
    public int MistakeIndex => Lines.ToList().FindIndex(l => l.IsMistake);
}

/// <summary>
/// The test-equipment mistake gallery (SPH.08, pure): common meter errors (a missing temperature and pressure factor, another chamber's
/// calibration factor, the wrong kVp filter, a reversed dose-area product chamber, a unit slip). The trainee picks the wrong line.
/// </summary>
public static class MeterMistakes
{
    public static IReadOnlyList<MeterCase> All { get; } =
    [
        new("tp-factor", "Output with an open ion chamber", "Radiographic output at 80 kV, 100 cm, measured in a hot room.",
        [
            new("Chamber", "6 cc open air chamber, serial 2231"), new("Calibration factor (serial 2231)", "1.012"),
            new("Room temperature", "30 °C"), new("Pressure", "95.0 kPa"), new("Temperature and pressure factor k_TP", "1.000", true),
            new("Corrected reading", "10.3 mGy")
        ], "k_TP = (273.15 + T)/(293.15) × 101.325/P = 1.103 here, not 1.000: the reading is about 10 % low. An open chamber always needs it."),
        new("wrong-chamber", "Another chamber's calibration factor", "CTDI measurement with the 10 cm pencil chamber.",
        [
            new("Chamber", "10 cm pencil chamber, serial P-118"), new("Calibration factor", "0.954 (from certificate of serial P-102)", true),
            new("Temperature and pressure factor", "1.006"), new("Reading, centre", "9.8 mGy·cm"), new("Reading, periphery (mean)", "18.1 mGy·cm")
        ], "The factor belongs to another chamber (P-102). Each chamber has its own certificate; use P-118's factor."),
        new("kvp-filter", "Wrong filter on the kVp meter", "kVp accuracy on a general radiography room, set 80 kV.",
        [
            new("Meter", "Solid-state multimeter"), new("Beam quality setting", "Mo/Mo (mammography)", true), new("Set kV", "80"),
            new("Measured kV", "87.4"), new("Difference", "+9.3 %")
        ], "The meter was set to a mammography beam quality, so its kV calibration is for another spectrum. Set W (general radiography) and measure again."),
        new("dap-orientation", "Dose-area product chamber the wrong way", "DAP check on a fluoroscopy unit against a calibrated chamber.",
        [
            new("Reference chamber at the table", "2.10 mGy"), new("Field size at the chamber", "10 × 10 cm"),
            new("Transmission chamber mounting", "Entrance face toward the patient (turned around)", true), new("Displayed DAP", "24.6 µGy·m²"),
            new("Calculated DAP", "21.0 µGy·m²")
        ], "The transmission chamber was put back reversed after cleaning, so the displayed DAP includes backscatter and the wrong calibration side. Mount it with the entrance face toward the tube."),
        new("dap-unit", "A unit slip on dose-area product", "Patient dose audit from a fluoroscopy log.",
        [
            new("Displayed KAP", "25 µGy·m²"), new("Entered KAP", "25 mGy·cm²", true), new("Fluoroscopy time", "4.2 min"),
            new("Reference air kerma", "160 mGy")
        ], "1 µGy·m² = 10 mGy·cm², so the entered KAP is ten times too small. Copy the number and the unit together."),
        new("distance", "Inverse square to the wrong point", "Entrance dose from an output measured at 100 cm.",
        [
            new("Output at 100 cm", "0.052 mGy/mAs"), new("Exposure", "20 mAs"), new("Focus-to-detector distance", "110 cm"),
            new("Distance used for the inverse square", "110 cm (focus to detector)", true), new("Patient thickness", "22 cm")
        ], "Entrance dose is at the skin: the inverse square uses focus-to-skin (110 − 22 − table gap), not focus-to-detector.")
    ];

    /// <summary>True when <paramref name="index"/> is the case's wrong line.</summary>
    public static bool IsRight(MeterCase meterCase, int index) => meterCase is not null && index == meterCase.MistakeIndex;
}
