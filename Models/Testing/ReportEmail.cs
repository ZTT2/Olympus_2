using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Olympus_2.Data;

namespace Olympus_2.Models.Testing;

/// <summary>An email address with an optional display name ("Jane Doe &lt;jane@clinic.org&gt;").</summary>
public sealed record EmailAddress(string Address, string? Name = null);

/// <summary>A file attached to an email.</summary>
public sealed record EmailAttachment(string FileName, byte[] Content, string ContentType = "application/pdf");

/// <summary>An email draft to open in the mail app (glossary: report email). Nothing is sent from Olympus.</summary>
public sealed record EmailDraft(
    IReadOnlyList<EmailAddress> To,
    IReadOnlyList<EmailAddress> Cc,
    string Subject,
    string Body,
    IReadOnlyList<EmailAttachment> Attachments);

/// <summary>
/// The report email (Email Report… on the Test Results tab, Email Reports on the site visit plan): its subject, body and
/// recipients from the site contacts. Pure: nothing here reads the database.
/// </summary>
public static class ReportEmail
{
    /// <summary>
    /// The body text, with tokens: <c>{contact}</c> (the first recipient's contact name, else "&lt;site&gt; team"), <c>{site}</c>,
    /// <c>{unit}</c> (the unit, or "3 units"), <c>{date}</c> (the test date), <c>{reports}</c> (one line per report) and
    /// <c>{physicist}</c>. A constant for now: the user edits the text in the compose dialog before opening it.
    /// </summary>
    public const string DefaultBodyTemplate =
        "Dear {contact},\n\nAttached are the performance test results for {site}:\n{reports}\n\nPlease let us know if you have any questions.\n\nKind regards,\n{physicist}";

    /// <summary>The token names <see cref="Expand"/> knows.</summary>
    public static IReadOnlyList<string> Tokens { get; } = ["contact", "site", "unit", "date", "reports", "physicist"];

    /// <summary>"Test Hospital – Siemens Ysio performance test report – 2026-12-08".</summary>
    public static string Subject(string site, string unit, DateTime date) =>
        $"{site} – {unit} performance test report – {Day(date)}";

    /// <summary>"Test Hospital – site visit performance test reports – 2026-12-08" (several reports in one email).</summary>
    public static string VisitSubject(string site, DateTime date) =>
        $"{site} – site visit performance test reports – {Day(date)}";

    /// <summary>
    /// Fills a body template: each known <c>{token}</c> takes its value; an unknown token stays as written, so a typo shows
    /// in the compose dialog instead of disappearing. Line endings become \n.
    /// </summary>
    public static string Expand(string template, IReadOnlyDictionary<string, string> values) =>
        Regex.Replace(template.Replace("\r\n", "\n", StringComparison.Ordinal), @"\{([A-Za-z]+)\}",
            m => values.TryGetValue(m.Groups[1].Value, out var v) ? v : m.Value);

    /// <summary>The token values of a report email.</summary>
    public static Dictionary<string, string> Values(string site, string? contactName, string unit, DateTime date,
        IEnumerable<string> reportLines, string? physicist) => new(StringComparer.Ordinal)
    {
        ["contact"] = string.IsNullOrWhiteSpace(contactName) ? $"{site} team" : contactName.Trim(),
        ["site"] = site,
        ["unit"] = unit,
        ["date"] = Day(date),
        ["reports"] = string.Join("\n", reportLines.Select(l => "- " + l)),
        ["physicist"] = physicist?.Trim() ?? string.Empty,
    };

    /// <summary>The site's contacts that have a valid email address, in the given order (primary first).</summary>
    public static IReadOnlyList<SiteContact> WithEmail(IEnumerable<SiteContact> contacts) =>
        contacts.Where(c => !string.IsNullOrWhiteSpace(c.Email) && SiteContacts.IsEmail(c.Email.Trim())).ToList();

    /// <summary>The contact the report goes to at first: the primary contact when it has an email address, else the first contact that has one; null when none has.</summary>
    public static SiteContact? DefaultRecipient(IEnumerable<SiteContact> contacts)
    {
        var withEmail = WithEmail(contacts);
        return withEmail.FirstOrDefault(c => c.IsPrimary) ?? withEmail.FirstOrDefault();
    }

    /// <summary>
    /// Reads a list of addresses typed as "a@x.org; b@y.org" (semicolons, commas or spaces between them). Null with
    /// <paramref name="problem"/> set when one is not an email address. A known contact's address gets the contact's name.
    /// </summary>
    public static IReadOnlyList<EmailAddress>? ParseAddresses(string? text, IEnumerable<SiteContact> contacts, out string? problem)
    {
        problem = null;
        var names = contacts.Where(c => !string.IsNullOrWhiteSpace(c.Email))
            .GroupBy(c => c.Email!.Trim(), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First().Name, StringComparer.OrdinalIgnoreCase);
        var result = new List<EmailAddress>();
        foreach (var part in (text ?? string.Empty).Split([';', ',', ' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            if (!SiteContacts.IsEmail(part))
            {
                problem = $"\"{part}\" doesn't look like an email address.";
                return null;
            }

            if (result.Any(a => a.Address.Equals(part, StringComparison.OrdinalIgnoreCase))) continue;
            result.Add(new EmailAddress(part, names.GetValueOrDefault(part).NullIfBlank()));
        }

        return result;
    }

    /// <summary>Adds an address to a typed list ("a@x.org; b@y.org") unless it is there already.</summary>
    public static string AddAddress(string? text, string address)
    {
        var current = (text ?? string.Empty).Trim().TrimEnd(';', ',').Trim();
        var parts = current.Split([';', ',', ' '], StringSplitOptions.RemoveEmptyEntries);
        if (parts.Any(p => p.Equals(address, StringComparison.OrdinalIgnoreCase))) return current;
        return current.Length == 0 ? address : $"{current}; {address}";
    }

    private static string Day(DateTime date) => date.ToIsoDay();
}
