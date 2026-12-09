using Olympus_2.Controls;
using Olympus_2.Models.Dosimetry;
using Olympus_2.Models.Qc;

namespace Olympus_2.ViewModels;

/// <summary>
/// The QC page's words and tones. Staff see the physicist's terms; a site technologist who reaches the page through
/// Daily QC's View last 4 weeks sees the plain words of the Daily QC page (DQC-05, <see cref="DailyQcWords"/>). One
/// colour per meaning on both (DQC-08): Due = info, Missed = warn, Out of limit = bad, Done = ok.
/// </summary>
public sealed record QcWords(
    string OutOfLimit,
    string Recorded,
    string Families,
    string Health,
    string NoChecklist,
    string NoUnitsHint,
    string NoChecksHint,
    string NoChecklistTitle,
    string CoverageLabel,
    string CoverageHint,
    string NoChecklistLine)
{
    /// <summary>The physicist's words.</summary>
    public static readonly QcWords Staff = new(
        "Out of limit", "Recorded (not judged)", "Model families", "Health", "No checklist",
        "Add the site's units in the Equipment Manager to record their QC.",
        "Add checks one by one, or start from the standard checks for its modality.",
        "This unit has no QC checklist yet", "units with no checklist", "Open a room to add its standard checks",
        "No checks set up yet. Open the unit to set up its checks.");

    /// <summary>The site technologist's words (the Daily QC page's).</summary>
    public static readonly QcWords Technologist = new(
        DailyQcWords.Outside, "Logged (no range)", "Similar units", "On-time rate", "No checks set up yet",
        "Your medical physicist sets up the units and checks.",
        "Your medical physicist sets up the checks. Ask them to set up daily QC for this unit.",
        "No checks set up yet", "units with no checks set up yet", "Your medical physicist sets up the checks.",
        "No checks set up yet. Open the unit to ask your medical physicist to set them up.");

    /// <summary>The words for the signed-in account.</summary>
    public static QcWords For(bool technologist) => technologist ? Technologist : Staff;

    /// <summary>
    /// What a value typed so far would record as (QC-04's live pill): Pass or Fail for a judged check, Logged for one with
    /// no range; null while the box is empty or holds no number.
    /// </summary>
    public static string? LiveResult(QcCheck check, string? text)
    {
        if (!TryValue(text, out var value)) return null;
        return QualityControl.Evaluate(check, value) switch
        {
            QualityControl.Pass => "Pass",
            QualityControl.Fail => "Fail",
            _ => "Logged"
        };
    }

    /// <summary>The live pill's tone: Ok for Pass, Bad for Fail, Neutral otherwise.</summary>
    public static string LiveTone(QcCheck check, string? text) => LiveResult(check, text) switch
    {
        "Pass" => StatusBadgeCell.Ok,
        "Fail" => StatusBadgeCell.Bad,
        _ => StatusBadgeCell.Neutral
    };

    private static bool TryValue(string? text, out double value)
    {
        value = 0;
        return !string.IsNullOrWhiteSpace(text) && DoseWorksheet.TryNumber(text.Trim(), out value);
    }
}
