using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Olympus_2.Services.Assistant;

/// <summary>
/// The text check before anything goes to the Claude API (<see cref="ClaudeClient"/>): patient identifiers are cut out. Olympus never
/// sends patient records to the API; this guards free text a user types or a document holds. Removed: the value after a patient
/// label (patient name, patient ID, MRN, date of birth, DOB, accession number, NHS number, SSN), e-mail addresses and telephone
/// numbers. Each removal is replaced by <see cref="Removed"/>. Pure.
/// </summary>
public static partial class AssistantPrivacy
{
    /// <summary>What stands in the text where a value was cut out.</summary>
    public const string Removed = "[removed]";

    // "Patient: Jane Doe", "MRN 1234567", "DOB 1950-01-02", "Accession no. A12345": the label and the rest of its line or clause.
    // A bare "patient" counts only with a colon ("patient dose" stays).
    [GeneratedRegex(@"\b(patient(?:'s)?\s*(?:name|id|no\.?|number)|patient(?=\s*:)|pt\.?\s*name|mrn|medical\s+record\s+(?:no\.?|number)|date\s+of\s+birth|d\.?o\.?b\.?|birth\s*date|accession(?:\s*(?:no\.?|number|#))?|nhs\s*(?:no\.?|number)|ssn|social\s+security\s+(?:no\.?|number))(?![A-Za-z])\s*[:#=]?\s*(?<value>[^\n,;?]+)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex LabelledIdentifier();

    [GeneratedRegex(@"[A-Z0-9._%+-]+@[A-Z0-9.-]+\.[A-Z]{2,}", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Email();

    // A telephone number: "(555) 123-4567" / "555.123.4567" style, or an international "+44 20 7946 0958" (a + first). Plain rows of
    // numbers in a spec sheet ("40 50 60 70 kV") are not touched.
    [GeneratedRegex(@"(?<![\w.])(?:\+\d{1,3}(?:[\s.-]?\(?\d{1,4}\)?){2,5}|\(?\d{3}\)?[\s.-]\d{3}[\s.-]\d{4})(?![\w.])", RegexOptions.CultureInvariant)]
    private static partial Regex Phone();

    /// <summary>The text with patient identifiers, e-mail addresses and telephone numbers cut out, and how many were cut.</summary>
    public static (string Text, int RemovedCount) Scrub(string? text)
    {
        if (string.IsNullOrEmpty(text)) return (string.Empty, 0);
        var count = 0;
        string Cut(Match m)
        {
            count++;
            return m.Groups.Count > 1 && m.Groups[1].Success ? m.Groups[1].Value + " " + Removed : Removed;
        }

        var result = LabelledIdentifier().Replace(text, Cut);
        result = Email().Replace(result, Cut);
        result = Phone().Replace(result, m => CountDigits(m.Value) >= 10 ? Cut(m) : m.Value);
        return (result, count);
    }

    /// <summary>
    /// The labelled patient identifiers in <paramref name="text"/> (B3.29 patient-detail scan): the label as written ("MRN", "Patient name")
    /// and where its value stands. The same labels <see cref="Scrub"/> cuts out. Pure.
    /// </summary>
    public static IReadOnlyList<(string Label, int Start, int Length)> LabelledIdentifiers(string? text)
    {
        if (string.IsNullOrEmpty(text)) return [];
        return LabelledIdentifier().Matches(text)
            .Select(m => (Label: m.Groups[1].Value.Trim(), Start: m.Groups["value"].Index, Length: m.Groups["value"].Value.TrimEnd().Length))
            .Where(x => x.Length > 0)
            .ToList();
    }

    private static int CountDigits(string s)
    {
        var n = 0;
        foreach (var c in s)
            if (char.IsAsciiDigit(c)) n++;
        return n;
    }
}
