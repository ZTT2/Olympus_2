using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus.Sync.Contracts;
using Olympus_2.Data;
using Olympus_2.Models.Audit;

namespace Olympus_2.Models;

/// <summary>What kind of place holds a contact (Q73), in the order the dialog lists them.</summary>
public enum ContactPlaceKind
{
    Site,
    FollowUp,
    ExportSchedule,
    QueuedEmail
}

/// <summary>
/// One place that names the contact: the contact row of a site (with its notice rules and the open conversations that go to it), an
/// open follow-up it is responsible for, or an export schedule or waiting email of the signed-in account.
/// </summary>
public sealed record ContactPlace(ContactPlaceKind Kind, string Id, string Title, string Detail, int NoticeRules = 0, int OpenConversations = 0)
{
    /// <summary>The place, plus each notice rule and open conversation that moves with it.</summary>
    public int Count => 1 + NoticeRules + OpenConversations;
}

/// <summary>The person who takes over: a name and how to reach them.</summary>
public sealed record ContactPerson(string Name, string? Email, string? Phone)
{
    public string Label => string.IsNullOrWhiteSpace(Email) ? Name : $"{Name} · {Email}";
}

/// <summary>
/// Replace a contact everywhere (Q73). The same person is a site contact with the same email address, or with the same name when one of
/// the two has no address. Each site keeps its contact row with the role, the notice rules and the primary mark, and the row gets the
/// new person. Everything changes in one transaction with the history; the account's own export schedules (a file) follow after it.
/// A scheduled email trusts a site contact only when an administrator wrote the row last (D353), so a replacement by a physicist gives
/// the new address no trust: the sync service sees who wrote the row.
/// </summary>
public static class ContactReplacement
{
    private const string Entity = "SiteContact";

    private sealed record Row(int Id, int SiteId, string Name, string? Role, string? Phone, string? Email, bool IsPrimary, string? Receives);

    public static bool SamePerson(string? name, string? email, string? otherName, string? otherEmail)
    {
        string? a = email.NullIfBlank()?.Trim(), b = otherEmail.NullIfBlank()?.Trim();
        return a is not null && b is not null
            ? string.Equals(a, b, StringComparison.OrdinalIgnoreCase)
            : string.Equals(name?.Trim(), otherName?.Trim(), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Every person who is a contact of a site, once each, by name: the choices for who takes over.</summary>
    public static List<ContactPerson> People(ContactPerson? except = null)
    {
        ClientAccess.EnsureCanEdit();
        return Db.Query("SELECT Name, Email, Phone FROM SiteContacts ORDER BY Name COLLATE NOCASE, Email IS NULL",
                r => new ContactPerson(r.Str(0) ?? string.Empty, r.Str(1), r.Str(2)))
            .Where(p => except is null || !SamePerson(p.Name, p.Email, except.Name, except.Email))
            .DistinctBy(p => (p.Email.NullIfBlank() ?? p.Name).Trim().ToUpperInvariant()).ToList();
    }

    /// <summary>Every place that names <paramref name="person"/>, as the dialog shows them before anything changes.</summary>
    public static List<ContactPlace> Places(ContactPerson person, int userId, ExportScheduleStore? store = null)
    {
        ClientAccess.EnsureCanEdit();
        var places = new List<ContactPlace>();
        using var connection = Db.Open();
        using var transaction = connection.BeginTransaction(deferred: true);
        var conversations = OpenConversations(transaction);
        foreach (var row in Rows(transaction).Where(r => SamePerson(r.Name, r.Email, person.Name, person.Email)))
        {
            var site = Db.Query(transaction, "SELECT SiteName, ArchivedDate FROM Sites WHERE ID = $id", r => (Name: r.Str(0), Archived: r.Str(1)), ("$id", row.SiteId)).FirstOrDefault();
            var kinds = ContactNotices.Parse(row.Receives);
            var open = kinds.Contains(ContactNotices.Messages, StringComparer.OrdinalIgnoreCase) ? conversations.GetValueOrDefault(row.SiteId) : 0;
            var detail = new List<string>();
            if (!string.Equals(row.Name.Trim(), person.Name.Trim(), StringComparison.OrdinalIgnoreCase)) detail.Add("as " + row.Name);
            if (row.Role.NullIfBlank() is { } role) detail.Add(role);
            if (row.IsPrimary) detail.Add("primary contact");
            if (kinds.Count > 0) detail.Add("receives " + string.Join(", ", kinds));
            if (open > 0) detail.Add(open.Plural("open conversation"));
            places.Add(new ContactPlace(ContactPlaceKind.Site, Text(row.Id), (site.Name ?? "Site") + (site.Archived is null ? "" : SiteArchive.NameSuffix),
                string.Join(" · ", detail), kinds.Count, open));
        }

        places = places.OrderBy(p => p.Title, StringComparer.CurrentCultureIgnoreCase).ToList();
        places.AddRange(Db.Query(transaction, $"""
                                               SELECT i.ID, i.TestName, u.Make, u.Model, t.SiteName FROM TestIssues i JOIN TestSessions s ON s.ID = i.SessionID
                                               LEFT JOIN Units u ON u.ID = s.UnitID LEFT JOIN Sites t ON t.ID = CAST(u.SiteID AS INTEGER)
                                               WHERE i.ResolvedDate IS NULL AND TRIM(i.Responsible) = $name COLLATE NOCASE ORDER BY t.SiteName, i.ID
                                               """, r => new ContactPlace(ContactPlaceKind.FollowUp, Text(r.GetInt32(0)), r.Str(1) ?? "Follow-up",
            string.Join(" · ", new[] { "responsible for this open follow-up", $"{r.Str(2)} {r.Str(3)}".Trim(), r.Str(4) }.Where(t => !string.IsNullOrWhiteSpace(t)))),
            ("$name", person.Name.Trim())));
        if (person.Email.NullIfBlank()?.Trim() is { } address)
        {
            places.AddRange((store ?? ExportScheduleStore.Default).Load(userId).Schedules.Select((s, i) => (Schedule: s, Index: i))
                .Where(x => Holds(x.Schedule.Recipients, address))
                .Select(x => new ContactPlace(ContactPlaceKind.ExportSchedule, Text(x.Index), x.Schedule.ListName.NullIfBlank() ?? ExportSchedules.SourceLabel(x.Schedule.Source),
                    string.Join(" · ", new[] { "your export schedule", x.Schedule.SiteName, ExportSchedules.When(x.Schedule) }.Where(t => !string.IsNullOrWhiteSpace(t))))));
            places.AddRange(Queued(transaction, userId).Where(q => Holds(ExportSchedules.ParseAddresses(q.Recipients), address))
                .Select(q => new ContactPlace(ContactPlaceKind.QueuedEmail, Text(q.Id), q.Subject.NullIfBlank() ?? "Email",
                    $"your email that waits to be sent on {q.SendAt.ToLocalTime().ToString("d MMM yyyy", CultureInfo.CurrentCulture)}")));
        }

        return places;
    }

    /// <summary>"J. Rivera is on 4 sites, 3 notice rules and 2 open conversations."</summary>
    public static string Summary(ContactPerson person, IReadOnlyList<ContactPlace> places)
    {
        var parts = new (int Count, string Word)[]
            {
                (places.Count(p => p.Kind == ContactPlaceKind.Site), "site"), (places.Sum(p => p.NoticeRules), "notice rule"),
                (places.Sum(p => p.OpenConversations), "open conversation"), (places.Count(p => p.Kind == ContactPlaceKind.FollowUp), "open follow-up"),
                (places.Count(p => p.Kind == ContactPlaceKind.ExportSchedule), "export schedule"), (places.Count(p => p.Kind == ContactPlaceKind.QueuedEmail), "waiting email")
            }
            .Where(p => p.Count > 0).Select(p => p.Count.Plural(p.Word)).ToList();
        return parts.Count switch
        {
            0 => $"{person.Name} is in no place.",
            1 => $"{person.Name} is on {parts[0]}.",
            _ => $"{person.Name} is on {string.Join(", ", parts.Take(parts.Count - 1))} and {parts[^1]}."
        };
    }

    /// <summary>Why the replacement cannot be made, or null. An address is needed where the old contact is written to.</summary>
    public static string? Problem(ContactPerson old, ContactPerson next, IReadOnlyCollection<ContactPlace> places)
    {
        if (places.Count == 0) return "Choose at least one place.";
        if (SiteContacts.Problem(new SiteContact { Name = next.Name, Email = next.Email, Phone = next.Phone }) is { } problem) return problem;
        if (string.Equals(old.Name.Trim(), next.Name.Trim(), StringComparison.OrdinalIgnoreCase)
            && string.Equals(old.Email?.Trim() ?? "", next.Email?.Trim() ?? "", StringComparison.OrdinalIgnoreCase)) return "This is the same person. Type who takes over.";
        var address = next.Email.NullIfBlank()?.Trim();
        var isSentTo = places.Any(p => p.NoticeRules > 0 || p.Kind is ContactPlaceKind.ExportSchedule or ContactPlaceKind.QueuedEmail);
        if (address is null && isSentTo) return "Type an email address. The places you chose send email to this contact.";
        if (address is not null && places.Any(p => p.Kind is ContactPlaceKind.ExportSchedule or ContactPlaceKind.QueuedEmail) && !MailBridge.IsAddress(address))
            return $"\"{address}\" is not an email address.";
        return null;
    }

    /// <summary>What an account that is not an administrator must know about scheduled emails to the new address (D353), or null.</summary>
    public static string? TrustNote(User? user, ContactPerson next, IReadOnlyCollection<ContactPlace> places) =>
        user is null || user.IsAdministrator || next.Email.NullIfBlank() is null ? null
        : "Scheduled emails go to the new address only after an administrator saves this contact or approves the address."
          + (places.Any(p => p.Kind is ContactPlaceKind.ExportSchedule or ContactPlaceKind.QueuedEmail) ? " Until then, the scheduled emails below fail." : "");

    /// <summary>Puts <paramref name="next"/> in each of <paramref name="places"/>. A place that changed since the preview is left alone; returns how many changed.</summary>
    public static int Replace(ContactPerson old, ContactPerson next, IReadOnlyCollection<ContactPlace> places, int userId, ExportScheduleStore? store = null)
    {
        ClientAccess.EnsureCanEdit();
        if (Problem(old, next, places) is { } problem) throw new ArgumentException(problem);
        next = new ContactPerson(next.Name.Trim(), next.Email.NullIfBlank()?.Trim(), next.Phone.NullIfBlank()?.Trim());
        var changed = 0;
        var address = old.Email.NullIfBlank()?.Trim();
        HashSet<string> Chosen(ContactPlaceKind kind) => places.Where(p => p.Kind == kind).Select(p => p.Id).ToHashSet(StringComparer.Ordinal);

        using (var connection = Db.Open())
        using (var transaction = Db.BeginWrite(connection))
        {
            var sites = Chosen(ContactPlaceKind.Site);
            var rows = Rows(transaction);
            foreach (var row in rows.Where(r => sites.Contains(Text(r.Id)) && SamePerson(r.Name, r.Email, old.Name, old.Email)))
            {
                ReplaceAtSite(transaction, row, next, rows);
                changed++;
            }

            foreach (var id in Chosen(ContactPlaceKind.FollowUp))
            {
                if (Db.Execute(transaction, "UPDATE TestIssues SET Responsible = $new WHERE ID = $id AND ResolvedDate IS NULL AND TRIM(Responsible) = $old COLLATE NOCASE",
                        ("$new", next.Name), ("$id", int.Parse(id, CultureInfo.InvariantCulture)), ("$old", old.Name.Trim())) == 0) continue;
                AuditTrail.Record(transaction, "TestIssue", id, AuditTrail.Changed, "Responsible", old.Name.Trim(), next.Name);
                changed++;
            }

            var emails = Chosen(ContactPlaceKind.QueuedEmail);
            if (address is not null && emails.Count > 0)
                foreach (var queued in Queued(transaction, userId).Where(q => emails.Contains(Text(q.Id))))
                {
                    var before = ExportSchedules.ParseAddresses(queued.Recipients);
                    if (!Holds(before, address)) continue;
                    Db.Execute(transaction, "UPDATE ScheduledSends SET Recipients = $r WHERE ID = $id AND UserID = $u AND State = 'Queued'",
                        ("$r", string.Join(", ", Swap(before, address, next.Email!))), ("$id", queued.Id), ("$u", userId));
                    changed++;
                }

            transaction.Commit();
        }

        var schedules = Chosen(ContactPlaceKind.ExportSchedule);
        if (address is null || schedules.Count == 0) return changed;
        store ??= ExportScheduleStore.Default;
        var state = store.Load(userId);
        foreach (var schedule in state.Schedules.Where((s, i) => schedules.Contains(Text(i)) && Holds(s.Recipients, address)))
        {
            schedule.Recipients = Swap(schedule.Recipients, address, next.Email!);
            changed++;
        }

        if (!store.Save(userId, state)) throw new InvalidOperationException("The other places changed, but your export schedules could not be saved. Change their recipients in Settings.");
        return changed;
    }

    /// <summary>
    /// The site's row gets the new person and keeps its role, notes, notice rules and primary mark. When the new person is a contact of
    /// the site already, that row takes over the notice rules and the primary mark, and the old row goes, so nobody is listed twice.
    /// </summary>
    private static void ReplaceAtSite(SqliteTransaction transaction, Row row, ContactPerson next, List<Row> all)
    {
        var there = all.FirstOrDefault(r => r.SiteId == row.SiteId && r.Id != row.Id && SamePerson(r.Name, r.Email, next.Name, next.Email));
        if (there is null)
        {
            Db.Execute(transaction, "UPDATE SiteContacts SET Name = $n, Email = $e, Phone = $p WHERE ID = $id", ("$n", next.Name), ("$e", next.Email), ("$p", next.Phone), ("$id", row.Id));
            AuditTrail.RecordChanges(transaction, Entity, Text(row.Id), [("Name", row.Name, next.Name), ("Email", row.Email, next.Email), ("Phone", row.Phone, next.Phone)], DateTime.UtcNow);
            return;
        }

        string? before = ContactNotices.Normalize(there.Receives), receives = ContactNotices.Join(ContactNotices.Parse(there.Receives).Union(ContactNotices.Parse(row.Receives), StringComparer.OrdinalIgnoreCase));
        var primary = there.IsPrimary || row.IsPrimary;
        Db.Execute(transaction, "DELETE FROM SiteContacts WHERE ID = $id", ("$id", row.Id));
        AuditTrail.Record(transaction, Entity, Text(row.Id), AuditTrail.Deleted, "Name", row.Name, null);
        if (before == receives && primary == there.IsPrimary) return;   // the row stays as the last person saved it, with the trust that gave it
        Db.Execute(transaction, "UPDATE SiteContacts SET Receives = $r, IsPrimary = $p WHERE ID = $id", ("$r", receives), ("$p", primary ? 1 : 0), ("$id", there.Id));
        AuditTrail.RecordChanges(transaction, Entity, Text(there.Id),
            [("Receives", before, receives), ("IsPrimary", there.IsPrimary ? "Yes" : "No", primary ? "Yes" : "No")], DateTime.UtcNow);
    }

    private static List<Row> Rows(SqliteTransaction transaction) =>
        Db.Query(transaction, "SELECT ID, SiteID, Name, Role, Phone, Email, IsPrimary, Receives FROM SiteContacts ORDER BY ID",
            r => new Row(r.GetInt32(0), r.Int(1) ?? 0, r.Str(2) ?? string.Empty, r.Str(3), r.Str(4), r.Str(5), r.Bool(6) ?? false, r.Str(7)));

    private static List<(int Id, string Subject, string Recipients, DateTime SendAt)> Queued(SqliteTransaction transaction, int userId) =>
        !Db.TableExists(transaction.Connection!, "ScheduledSends") ? [] :
        Db.Query(transaction, "SELECT ID, Subject, Recipients, SendAt FROM ScheduledSends WHERE UserID = $u AND State = 'Queued' AND Kind = $k ORDER BY SendAt",
            r => (r.GetInt32(0), r.Str(1) ?? string.Empty, r.Str(2) ?? string.Empty,
                DateTime.Parse(r.GetString(3), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal)), ("$u", userId), ("$k", ScheduledSends.KindEmail));

    /// <summary>Open conversations per site: a free message, a request that is not closed, a follow-up that is not resolved.</summary>
    private static Dictionary<int, int> OpenConversations(SqliteTransaction transaction)
    {
        if (!Db.TableExists(transaction.Connection!, "Conversations")) return [];
        return Db.Query(transaction, $"""
                                      SELECT c.SiteID, COUNT(*) FROM Conversations c
                                      LEFT JOIN ClientRequests q ON q.ID = c.RequestID LEFT JOIN TestIssues i ON i.ID = c.TestIssueID
                                      WHERE (c.RequestID IS NULL OR q.Status IN ('{ClientWrites.Open}', '{ClientWrites.Acknowledged}')) AND (c.TestIssueID IS NULL OR i.ResolvedDate IS NULL)
                                      GROUP BY c.SiteID
                                      """, r => (Site: r.Int(0) ?? 0, Count: r.GetInt32(1))).ToDictionary(x => x.Site, x => x.Count);
    }

    private static bool Holds(IEnumerable<string> addresses, string address) => addresses.Any(a => string.Equals(a.Trim(), address, StringComparison.OrdinalIgnoreCase));

    private static List<string> Swap(IEnumerable<string> addresses, string old, string next) =>
        addresses.Select(a => string.Equals(a.Trim(), old, StringComparison.OrdinalIgnoreCase) ? next : a).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

    private static string Text(int id) => id.ToString(CultureInfo.InvariantCulture);
}
