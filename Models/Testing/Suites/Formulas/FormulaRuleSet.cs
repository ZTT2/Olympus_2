namespace Olympus_2.Models.Testing.Suites.Formulas;

/// <summary>
/// The formula rules a test session is evaluated with (WP-69, architecture.md D13x), stored as <c>TestSessions.FormulaRules</c>:
/// NULL is <see cref="Original"/>, 2 is <see cref="Revised"/>. A signed or completed test session keeps the rules it was saved
/// with, so it shows and reports exactly as it did; drafts, new test sessions, the designer and trial runs use <see cref="FormulaRuleSets.Newest"/>.
/// </summary>
public enum FormulaRuleSet
{
    /// <summary>
    /// The rules before WP-69, kept exactly: <c>=</c> and <c>!=</c> within 1e-9 of the larger magnitude (at least 1), <c>&lt;</c>
    /// and <c>&gt;</c> exact, <c>&lt;=</c> and <c>&gt;=</c> within an absolute 1e-9; <c>and</c> and <c>or</c> evaluate both sides; a
    /// repeated constant id: the last wins in page cells and <c>applies</c>, the first in test formulas, limits and <c>when</c>.
    /// </summary>
    Original = 1,

    /// <summary>
    /// One tolerance for every comparison (1e-9 of the larger magnitude plus 1e-12), with <c>&lt;</c>, <c>&gt;</c>, <c>&lt;=</c> and
    /// <c>&gt;=</c> defined from it (A07-05); <c>and</c> and <c>or</c> stop when the left side decides (A07-06); the first of a
    /// repeated constant id wins everywhere (A07-09).
    /// </summary>
    Revised = 2
}

/// <summary>Reads and writes <see cref="FormulaRuleSet"/> as the <c>TestSessions.FormulaRules</c> column.</summary>
public static class FormulaRuleSets
{
    /// <summary>The rules every new evaluation uses.</summary>
    public const FormulaRuleSet Newest = FormulaRuleSet.Revised;

    /// <summary>The column value a save by this build writes.</summary>
    public const int NewestStored = (int)Newest;

    /// <summary>The rules of a stored column value: NULL (or anything below 2) is <see cref="FormulaRuleSet.Original"/>, 2 or more is <see cref="FormulaRuleSet.Revised"/> (above 2, see <see cref="IsNewer"/>).</summary>
    public static FormulaRuleSet Of(int? stored) => stored is >= (int)FormulaRuleSet.Revised ? FormulaRuleSet.Revised : FormulaRuleSet.Original;

    /// <summary>
    /// True for a column value newer than this build knows (a newer Olympus saved it, over sync). Such a test session is read as
    /// <see cref="FormulaRuleSet.Revised"/>, the newest rules this build has, but opens read-only, cannot be saved and reports with a note.
    /// </summary>
    public static bool IsNewer(int? stored) => stored > NewestStored;

    /// <summary>The notice and the refusal for a test session saved with newer rules (<see cref="IsNewer"/>).</summary>
    public const string NewerRulesText = "This test was evaluated with newer formula rules; open it in a newer Olympus to change it.";

    /// <summary>The note printed on the report of a test session saved with newer rules (<see cref="IsNewer"/>).</summary>
    public const string NewerReportText =
        "This test was evaluated with newer formula rules than this version of Olympus has. This report shows it with this version's rules; make it in a newer Olympus to match the test exactly.";

    /// <summary>The column value of <paramref name="rules"/>: NULL for <see cref="FormulaRuleSet.Original"/>.</summary>
    public static int? Stored(FormulaRuleSet rules) => rules == FormulaRuleSet.Original ? null : (int)rules;
}
