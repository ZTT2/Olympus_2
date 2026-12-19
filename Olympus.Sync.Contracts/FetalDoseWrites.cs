using System.Text.Json.Nodes;

namespace Olympus.Sync.Contracts;

/// <summary>
/// A site asks its physicist for a fetal dose estimate (B3.08). Two rows: a <c>ClientRequests</c> row of kind <see cref="Kind"/>, which every
/// client account of the site sees like any request and which names no patient (its <c>PreferredTo</c> is the answer-by day), and a
/// <see cref="Table"/> row with the patient and the exams, which only the account that asked and staff pull (owner <c>CreatedByUserID</c>).
/// Staff answer with the letter inside that row (<c>Letter</c>, a PDF) and set the request to <see cref="Answered"/>.
/// </summary>
public static class FetalDoseWrites
{
    public const string Table = "FetalDoseRequests";

    /// <summary>The <c>ClientRequests.Kind</c> of a fetal dose request.</summary>
    public const string Kind = "Fetal dose";

    /// <summary>The request's status once the letter is in the requester's row.</summary>
    public const string Answered = "Answered";

    /// <summary>How soon the site needs the answer: the next day, or within five days.</summary>
    public const string Urgent = "Urgent", Routine = "Routine";

    public const int UrgentDays = 1, RoutineDays = 5;

    /// <summary>The longest MRN, name and exams text (characters); a note uses <see cref="ClientWrites.MaxNoteLength"/>.</summary>
    public const int MaxMrnLength = 32, MaxNameLength = 200, MaxExamsLength = 500;

    /// <summary>A pregnancy's weeks: 0 to 45.</summary>
    public const int MaxWeeks = 45;

    public static bool IsFetalDose(string? kind) => kind == Kind;

    /// <summary>Days from asking to the answer-by day.</summary>
    public static int DaysFor(string? urgency) => urgency == Urgent ? UrgentDays : RoutineDays;

    /// <summary>The <c>ClientRequests</c> condition of a fetal dose request: an answer-by day, and nothing that could name the patient.</summary>
    internal const string RequestRule =
        "(Kind = '" + Kind + "' AND TestIssueID IS NULL AND PreferredFrom IS NULL AND PreferredTo IS NOT NULL AND Note IS NULL AND EventDate IS NULL " +
        "AND Modality IS NULL AND Make IS NULL AND Model IS NULL AND SerialNumber IS NULL AND Room IS NULL)";

    public static IReadOnlyList<ClientWriteRule> Rules { get; } =
    [
        // B3.08: the patient and the exams, on the account's own fetal dose request. Insert only; the letter and the answer are staff's.
        new(Table, ClientWriteKind.Insert,
            ["RequestID", "PatientMrn", "PatientName", "PatientBirthDate", "ExamDate", "Exams", "GestationalWeeks", "Urgency", "Note",
             "CreatedByUserID", "CreatedByName", "CreatedDate"],
            After: "RequestID IS NOT NULL AND PatientMrn IS NOT NULL AND ExamDate IS NOT NULL AND Exams IS NOT NULL AND Urgency IN ('" + Urgent + "', '" + Routine + "')",
            OwnColumn: "CreatedByUserID", NameColumn: "CreatedByName", OwnLink: ("RequestID", "CreatedByUserID"), StampColumn: "CreatedDate"),
    ];

    /// <summary>Null when the values of a fetal dose row are ones a client may write, else the reason (<see cref="ClientWrites.ValueProblem"/> calls it).</summary>
    public static string? ValueProblem(string table, JsonObject row)
    {
        if (!string.Equals(table, Table, StringComparison.OrdinalIgnoreCase)) return null;
        foreach (var (column, max, required) in new[] { ("PatientMrn", MaxMrnLength, true), ("Exams", MaxExamsLength, true), ("PatientName", MaxNameLength, false),
                     ("Note", ClientWrites.MaxNoteLength, false) })
        {
            if (row[column] is null && !required) continue;
            if (Text(row, column) is not { } text || text.Trim().Length == 0 || text.Length > max) return $"{column} is empty or longer than {max} characters";
        }
        if (row["GestationalWeeks"] is { } weeks && (weeks is not JsonValue v || v.GetValueKind() != System.Text.Json.JsonValueKind.Number
                                                  || !double.TryParse(v.ToJsonString(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var w) || w < 0 || w > MaxWeeks))
            return $"GestationalWeeks is not a number from 0 to {MaxWeeks}";
        return null;
    }

    private static string? Text(JsonObject row, string column) => row[column] is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;
}
