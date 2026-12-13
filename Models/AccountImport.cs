using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Models.Import;
using Olympus_2.Services;

namespace Olympus_2.Models;

/// <summary>What a column of an imported accounts file fills (Import Accounts…, ADM.12); <see cref="Ignore"/> fills nothing.</summary>
public enum AccountImportField
{
    Ignore,
    FirstName,
    LastName,
    Username,
    Email,
    Phone,
    AccessLevel,
    JobTitle,
    Sites,
    DailyQc,
    ActiveUntil
}

/// <summary>A field an accounts file column can be mapped to, with the header names that map to it on their own.</summary>
public sealed record AccountImportFieldInfo(AccountImportField Field, string Label, params string[] Headers) : ICsvField
{
    IReadOnlyList<string> ICsvField.Headers => Headers;

    public bool IsIgnore => Field == AccountImportField.Ignore;

    public override string ToString() => Label;
}

/// <summary>One row of an accounts file as Preview shows it: the account it creates, or why it is skipped.</summary>
public sealed record AccountImportRow
{
    /// <summary>The row in the file (the header is row 1).</summary>
    public int RowNumber { get; init; }

    /// <summary>The account to create (no ID, must change its password at first sign-in).</summary>
    public required User User { get; init; }

    /// <summary>The sites a client account may view (IDs of existing sites).</summary>
    public IReadOnlyList<int> SiteIds { get; init; } = Array.Empty<int>();

    public IReadOnlyList<string> Problems { get; init; } = Array.Empty<string>();

    /// <summary>Notes that don't stop the row ("Username made from the email").</summary>
    public IReadOnlyList<string> Notes { get; init; } = Array.Empty<string>();

    public bool IsSkipped => Problems.Count > 0;

    /// <summary>"Jane Lee · jlee".</summary>
    public string AccountText => $"{User.DisplayName} · {User.Username}";

    /// <summary>"Client · North Clinic, Lakeshore Hospital".</summary>
    public string DetailText { get; init; } = string.Empty;

    public string ActionText => IsSkipped ? "Skipped" : "Create";

    public string ProblemsText => string.Join(" ", Problems);

    public bool HasNotes => !IsSkipped && Notes.Count > 0;

    public string NotesText => string.Join(" ", Notes);
}

/// <summary>
/// An account Import Accounts created, with its own temporary password (made at random, shown to the administrator once,
/// never stored in plain text); it must be changed at first sign-in.
/// </summary>
public sealed record ImportedAccount(string Username, string TemporaryPassword);

/// <summary>The checked rows of an accounts file.</summary>
public sealed record AccountImportPlan(IReadOnlyList<AccountImportRow> Rows)
{
    public IReadOnlyList<AccountImportRow> Ready => Rows.Where(r => !r.IsSkipped).ToList();

    public int Skipped => Rows.Count(r => r.IsSkipped);

    /// <summary>"12 accounts to create · 2 rows skipped".</summary>
    public string Summary =>
        string.Join(" · ", new[]
        {
            Ready.Count == 0 ? "No accounts to create" : $"{Ready.Count.Plural("account")} to create",
            Skipped == 0 ? null : $"{Skipped.Plural("row")} skipped"
        }.Where(t => t is not null));
}

/// <summary>
/// Import Accounts… (ADM.12): checks each row of a CSV file of names, access levels and sites before anything is saved. It
/// only creates accounts: a username that already exists is skipped, never changed. Administrator accounts are not imported
/// (add them one at a time). Uses the shared CSV import parts (<see cref="CsvMapping"/>, shared block #17).
/// </summary>
public static class AccountImport
{
    public static readonly IReadOnlyList<AccountImportFieldInfo> Fields = new AccountImportFieldInfo[]
    {
        new(AccountImportField.Ignore, "(don't import)"),
        new(AccountImportField.FirstName, "First name", "firstname", "first", "givenname", "forename"),
        new(AccountImportField.LastName, "Last name", "lastname", "last", "surname", "familyname"),
        new(AccountImportField.Username, "Username", "username", "user", "login", "userid", "account"),
        new(AccountImportField.Email, "Email", "email", "emailaddress", "mail"),
        new(AccountImportField.Phone, "Phone", "phone", "phonenumber", "telephone", "mobile"),
        new(AccountImportField.AccessLevel, "Access level", "accesslevel", "access", "level", "accounttype"),
        new(AccountImportField.JobTitle, "Job title", "role", "jobtitle", "position", "job"),
        new(AccountImportField.Sites, "Sites (separated by ;)", "sites", "site", "sitenames", "facility", "facilities", "location"),
        new(AccountImportField.DailyQc, "Can enter Daily QC", "dailyqc", "canenterdailyqc", "qc", "technologist"),
        new(AccountImportField.ActiveUntil, "Active until", "activeuntil", "enddate", "accessends", "expires", "until"),
    };

    public static AccountImportFieldInfo Info(AccountImportField field) => Fields.First(f => f.Field == field);

    /// <summary>The access levels an import may give; an administrator is added one at a time.</summary>
    public static readonly IReadOnlyList<int> ImportableLevels = new[] { AccessLevels.Client, AccessLevels.Physicist, AccessLevels.Trainee };

    public static List<AccountImportField> GuessMapping(IReadOnlyList<string> headers) =>
        CsvMapping.Guess(headers, Fields, Info(AccountImportField.Ignore)).Select(f => f.Field).ToList();

    /// <summary>Why a mapping can't be previewed (no name column, a field chosen twice), or null.</summary>
    public static string? MappingProblem(IReadOnlyList<AccountImportField> mapping)
    {
        if (!mapping.Contains(AccountImportField.FirstName) && !mapping.Contains(AccountImportField.LastName))
            return "Choose the column with the first or last name.";
        return CsvMapping.ChosenTwiceProblem(mapping.Select(Info));
    }

    /// <summary>
    /// Checks every row: the account it creates with <paramref name="defaultLevel"/> when the file has no access level, or why
    /// it is skipped (no name, a username taken or used twice, an unknown access level or site).
    /// </summary>
    /// <param name="existingUsernames">Usernames already on this installation.</param>
    /// <param name="sites">Every site (ID and name), to find the named ones.</param>
    public static AccountImportPlan Plan(CsvTable table, IReadOnlyList<AccountImportField> mapping, int defaultLevel,
        IEnumerable<string> existingUsernames, IReadOnlyList<Sites> sites)
    {
        ArgumentNullException.ThrowIfNull(table);
        var taken = new HashSet<string>(existingUsernames.Where(u => !string.IsNullOrWhiteSpace(u)).Select(u => u.Trim()), StringComparer.OrdinalIgnoreCase);
        var inFile = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var siteByName = sites.Where(s => s.SiteID is not null && !string.IsNullOrWhiteSpace(s.Name))
            .GroupBy(s => s.Name!.Norm()).ToDictionary(g => g.Key, g => g.First());
        var rows = new List<AccountImportRow>();

        for (var index = 0; index < table.Rows.Count; index++)
        {
            var cells = table.Rows[index];
            string? Get(AccountImportField field) => CsvMapping.Cell(cells, mapping, field);
            var rowNumber = index + 2;
            var problems = new List<string>();
            var notes = new List<string>();

            var first = Get(AccountImportField.FirstName);
            var last = Get(AccountImportField.LastName);
            var email = Get(AccountImportField.Email);
            if (first is null && last is null) problems.Add("The row has no name.");

            // ---- access level: the file's, else the default; never an administrator
            var level = defaultLevel;
            if (Get(AccountImportField.AccessLevel) is { } levelText)
            {
                var match = AccessLevels.All.FirstOrDefault(a => string.Equals(a.Value, levelText, StringComparison.OrdinalIgnoreCase));
                if (match.Value is null) problems.Add($"Access level \"{levelText}\" is not Client, Physicist or Trainee.");
                else if (!ImportableLevels.Contains(match.Key)) problems.Add("Administrator accounts are not imported: add them one at a time.");
                else level = match.Key;
            }

            // ---- username: the file's, else made from the email or the name
            var username = Get(AccountImportField.Username);
            if (username is null && (first is not null || last is not null))
            {
                username = UsernameFor(first, last, email);
                notes.Add(email is not null && email.Contains('@') ? "Username made from the email." : "Username made from the name.");
            }
            if (username is not null)
            {
                if (username.Contains(' ')) problems.Add($"Username \"{username}\" has a space.");
                else if (taken.Contains(username)) problems.Add($"\"{username}\" already has an account.");
                else if (inFile.TryGetValue(username, out var earlier)) problems.Add($"\"{username}\" is also on row {earlier}.");
                else inFile[username] = rowNumber;
            }

            // ---- sites (client accounts only)
            var siteIds = new List<int>();
            var siteNames = new List<string>();
            if (Get(AccountImportField.Sites) is { } sitesText)
            {
                var names = sitesText.Split(new[] { ';', '|', '\n' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                if (level != AccessLevels.Client) notes.Add("Sites left out: only client accounts have sites.");
                else
                    foreach (var name in names)
                    {
                        if (siteByName.TryGetValue(name.Norm(), out var site))
                        {
                            if (!siteIds.Contains(site.SiteID!.Value)) { siteIds.Add(site.SiteID.Value); siteNames.Add(site.Name!); }
                        }
                        else problems.Add($"There is no site \"{name}\".");
                    }
            }

            var dailyQc = false;
            if (Get(AccountImportField.DailyQc) is { } qcText)
            {
                dailyQc = qcText.Norm() is "yes" or "y" or "true" or "1" or "x";
                if (dailyQc && level != AccessLevels.Client) { dailyQc = false; notes.Add("Daily QC left out: only client accounts enter it."); }
            }

            var activeUntil = EquipmentImport.ParseDate(Get(AccountImportField.ActiveUntil), "Active until", problems);

            var user = new User
            {
                FirstName = first, LastName = last, Username = username ?? string.Empty, EMail = email,
                PhoneNumber = Get(AccountImportField.Phone), Role = Get(AccountImportField.JobTitle), AccessLevel = level,
                CanEnterDailyQc = dailyQc, ActiveUntil = activeUntil, PasswordResetRequired = true
            };
            var detail = AccessLevels.Name(level) + (siteNames.Count > 0 ? " · " + string.Join(", ", siteNames) : string.Empty)
                         + (dailyQc ? " · Daily QC" : string.Empty)
                         + (activeUntil is { } until ? $" · until {until:yyyy-MM-dd}" : string.Empty);
            rows.Add(new AccountImportRow
            {
                RowNumber = rowNumber, User = user, SiteIds = siteIds, Problems = problems, Notes = notes, DetailText = detail
            });
        }
        return new AccountImportPlan(rows);
    }

    /// <summary>The part of the email before @ ("jlee@north.org" → "jlee"), else the first initial and last name ("jlee"), letters and digits only.</summary>
    public static string UsernameFor(string? first, string? last, string? email)
    {
        static string Clean(string text) => new string(text.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());
        if (email is not null && email.IndexOf('@') is > 0 and var at && Clean(email[..at]) is { Length: > 0 } fromEmail) return fromEmail;
        var name = Clean((first is { Length: > 0 } f ? f[..1] : string.Empty) + (last ?? string.Empty));
        return name.Length > 0 ? name : Clean(first ?? string.Empty);
    }
}
