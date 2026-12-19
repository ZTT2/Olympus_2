using System.Text;
using Olympus.Sync.Contracts;
using Olympus.SyncService.Data;

namespace Olympus.SyncService.Links;

/// <summary>
/// The public patient dose page of a unit (B3.09): found by its code among the live <c>DoseExplainers</c> rows, shown only while it is not revoked
/// and the practice has expiring links on (<see cref="LinkRules.IsOn"/>). Plain HTML in the expiring links' style; every value is encoded.
/// </summary>
public static class DoseExplainerPage
{
    /// <summary>The content of the published page with this code, or null (unknown, revoked, unreadable, or pages turned off).</summary>
    public static DoseExplainerContent? Find(IRowStore store, string? code)
    {
        if (!DoseExplainerPages.IsCode(code) || !LinkRules.IsOn(store.Find)) return null;
        foreach (var row in store.LiveRows(DoseExplainerPages.Table))
        {
            var values = LinkRules.RowOf(row);
            if (LinkRules.Text(values, "Code") != code) continue;
            return LinkRules.Text(values, "RevokedDate") is null ? DoseExplainerPages.Read(LinkRules.Text(values, "Content")) : null;
        }
        return null;
    }

    public static string Render(DoseExplainerContent content)
    {
        static string T(string? value) => LinkPages.Text(Cut(value));
        var html = new StringBuilder($"<h1>Radiation dose of common exams</h1><p>{T(content.Practice)} · {T(content.Unit)}</p>");
        html.Append("<p>Every X-ray exam gives a small dose of radiation. Your doctor asks for an exam when its benefit is larger than this small risk. " +
                    "We all get radiation from nature every day: about 3 mSv a year.</p><dl>");
        foreach (var row in content.Rows.Take(DoseExplainerPages.MaxRows))
            html.Append($"<dt>{T(row.Exam)}</dt><dd>{T(row.Dose)}: {T(row.Comparison)}<br><small>{T(row.Source)}</small></dd>");
        html.Append("</dl>");
        if (!string.IsNullOrWhiteSpace(content.CheckedDate)) html.Append($"<p><small>Last checked by a medical physicist: {T(content.CheckedDate)}</small></p>");
        html.Append("<p><small>These are typical values for an adult. Your own dose depends on your size and the exam. Ask the staff if you have questions.</small></p>");
        return LinkPages.Page("Radiation dose", html.ToString());
    }

    private static string? Cut(string? value) => value is { Length: > DoseExplainerPages.MaxTextLength } ? value[..DoseExplainerPages.MaxTextLength] : value;
}
