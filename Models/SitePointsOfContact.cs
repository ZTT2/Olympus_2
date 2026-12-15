using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net.Mail;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models.Audit;

namespace Olympus_2.Models;

/// <summary>A person to contact about a site: the site's contact, its radiation safety officer, its facilities manager, and so on.</summary>
public sealed class SiteContact
{
    public int? Id { get; set; }
    public int SiteId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Role { get; set; }
    public string? Phone { get; set; }
    public string? Email { get; set; }
    public string? Notes { get; set; }

    /// <summary>The contact shown first, and used when a single contact is needed. At most one per site.</summary>
    public bool IsPrimary { get; set; }

    /// <summary>The notices this contact receives (SWS.14): <see cref="ContactNotices"/> kinds joined by "; ", or null.</summary>
    public string? Receives { get; set; }
}

/// <summary>
/// Contacts for each site, kept in the Sites table's database. Editing is limited to physicists; the rules for a
/// valid contact are checked here so every screen gets the same answer.
/// </summary>
public static class SiteContacts
{
    private const string Entity = "SiteContact";

    public static void CreateTables()
    {
        using var connection = Db.Open();
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS SiteContacts (
                                   ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                                   SiteID  INTEGER NOT NULL,
                                   Name  TEXT NOT NULL,
                                   Role  TEXT,
                                   Phone  TEXT,
                                   Email  TEXT,
                                   Notes  TEXT,
                                   IsPrimary  INTEGER NOT NULL DEFAULT 0);
                               """);
        Db.Execute(connection, "CREATE INDEX IF NOT EXISTS IX_SiteContacts_Site ON SiteContacts(SiteID)");
        // Who receives which notice (SWS.14).
        Db.EnsureColumns(connection, "SiteContacts", ("Receives", "TEXT"));
    }

    /// <summary>Why a contact can't be saved, or null when it is valid.</summary>
    public static string? Problem(SiteContact contact)
    {
        if (string.IsNullOrWhiteSpace(contact.Name)) return "Enter the contact's name.";
        if (contact.Name.Trim().Length > 120) return "The name is too long (120 characters at most).";
        if (!string.IsNullOrWhiteSpace(contact.Email) && !IsEmail(contact.Email.Trim())) return "That email address doesn't look valid.";
        if (!string.IsNullOrWhiteSpace(contact.Phone) && !HasEnoughDigits(contact.Phone)) return "That phone number needs at least 7 digits.";
        return null;
    }

    public static bool IsEmail(string text)
    {
        try
        {
            var address = new MailAddress(text);
            return address.Address.Equals(text, StringComparison.Ordinal) && text.Contains('.', StringComparison.Ordinal);
        }
        catch (FormatException)
        {
            return false;
        }
    }

    private static bool HasEnoughDigits(string phone)
    {
        var digits = 0;
        foreach (var c in phone) if (char.IsDigit(c)) digits++;
        return digits >= 7;
    }

    /// <summary>A site's contacts, primary first, then by name.</summary>
    public static List<SiteContact> ForSite(int siteId) =>
        Db.Query("""
                 SELECT ID, SiteID, Name, Role, Phone, Email, Notes, IsPrimary, Receives FROM SiteContacts
                 WHERE SiteID = $s ORDER BY IsPrimary DESC, Name COLLATE NOCASE
                 """, Read, ("$s", siteId));

    /// <summary>The contacts that name the site themselves, for a report: not those of a duplicate that was merged into it (<see cref="RecordedPlaces"/>).</summary>
    internal static List<SiteContact> NamingSite(int siteId) =>
        Db.Query($"""
                  SELECT ID, SiteID, Name, Role, Phone, Email, Notes, IsPrimary, Receives FROM SiteContacts c
                  WHERE {RecordedPlaces.NamedUid("SiteContacts", "c", "SiteID", "Sites")} IS (SELECT Uid FROM Sites WHERE ID = $s) ORDER BY IsPrimary DESC, Name COLLATE NOCASE
                  """, Read, ("$s", siteId));

    private static SiteContact Read(SqliteDataReader r) => new()
    {
        Id = r.Int(0), SiteId = r.Int(1) ?? 0, Name = r.Str(2) ?? string.Empty, Role = r.Str(3), Phone = r.Str(4),
        Email = r.Str(5), Notes = r.Str(6), IsPrimary = r.Bool(7) ?? false, Receives = r.Str(8)
    };

    /// <summary>Adds or updates a contact. Making one primary clears the flag on the site's other contacts.</summary>
    public static int Save(SiteContact contact)
    {
        ClientAccess.EnsureCanEdit();
        if (Problem(contact) is { } problem) throw new ArgumentException(problem, nameof(contact));
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var id = Save(transaction, contact);
        transaction.Commit();
        return id;
    }

    /// <summary><see cref="Save(SiteContact)"/> inside the caller's transaction (the caller has checked the account and the contact).</summary>
    internal static int Save(SqliteTransaction transaction, SiteContact contact)
    {
        var now = DateTime.UtcNow;
        var previous = contact.Id is { } existing
            ? Db.Query(transaction, "SELECT ID, SiteID, Name, Role, Phone, Email, Notes, IsPrimary, Receives FROM SiteContacts WHERE ID = $id",
                Read, ("$id", existing))
            : new List<SiteContact>();
        var before = previous.Count > 0 ? previous[0] : null;

        (string Name, object? Value)[] values =
        [
            ("$site", contact.SiteId), ("$name", contact.Name.Trim()), ("$role", contact.Role.NullIfBlank()),
            ("$phone", contact.Phone.NullIfBlank()), ("$email", contact.Email.NullIfBlank()), ("$notes", contact.Notes.NullIfBlank()),
            ("$primary", contact.IsPrimary ? 1 : 0), ("$receives", ContactNotices.Normalize(contact.Receives))
        ];

        if (contact.IsPrimary)
            Db.Execute(transaction, "UPDATE SiteContacts SET IsPrimary = 0 WHERE SiteID = $site AND IsPrimary = 1",
                ("$site", contact.SiteId));

        string entityId;
        if (contact.Id is null)
        {
            contact.Id = (int)Db.Insert(transaction, """
                                    INSERT INTO SiteContacts (SiteID, Name, Role, Phone, Email, Notes, IsPrimary, Receives)
                                    VALUES ($site, $name, $role, $phone, $email, $notes, $primary, $receives)
                                    """, values);
            entityId = contact.Id.Value.ToString(CultureInfo.InvariantCulture);
            AuditTrail.Record(transaction, Entity, entityId, AuditTrail.Created, "Name", null, contact.Name.Trim(), now);
        }
        else
        {
            Db.Execute(transaction, """
                                    UPDATE SiteContacts SET SiteID = $site, Name = $name, Role = $role, Phone = $phone, Email = $email,
                                        Notes = $notes, IsPrimary = $primary, Receives = $receives
                                    WHERE ID = $id
                                    """, values.Append(("$id", contact.Id)).ToArray());
            entityId = contact.Id.Value.ToString(CultureInfo.InvariantCulture);
            if (before is not null)
                AuditTrail.RecordChanges(transaction, Entity, entityId, new (string, string?, string?)[]
                {
                    ("Name", before.Name, contact.Name.Trim()), ("Role", before.Role, contact.Role.NullIfBlank()),
                    ("Phone", before.Phone, contact.Phone.NullIfBlank()), ("Email", before.Email, contact.Email.NullIfBlank()),
                    ("Notes", before.Notes, contact.Notes.NullIfBlank()),
                    ("IsPrimary", before.IsPrimary ? "Yes" : "No", contact.IsPrimary ? "Yes" : "No"),
                    ("Receives", ContactNotices.Normalize(before.Receives), ContactNotices.Normalize(contact.Receives)),
                }, now);
        }

        return contact.Id.Value;
    }

    /// <summary>Removes a contact. The removal is recorded with the contact's name.</summary>
    public static void Delete(int contactId)
    {
        ClientAccess.EnsureCanEdit();
        using var connection = Db.Open();
        var existing = Db.Query(connection, "SELECT ID, SiteID, Name, Role, Phone, Email, Notes, IsPrimary, Receives FROM SiteContacts WHERE ID = $id",
            Read, ("$id", contactId));
        using var transaction = Db.BeginWrite(connection);
        Db.Execute(transaction, "DELETE FROM SiteContacts WHERE ID = $id", ("$id", contactId));
        if (existing.Count > 0)
            AuditTrail.Record(transaction, Entity, contactId.ToString(CultureInfo.InvariantCulture), AuditTrail.Deleted,
                "Name", existing[0].Name, null);
        transaction.Commit();
    }

}

/// <summary>
/// Contact roles and who receives which notice (glossary: contact roles and notify rules, SWS.14). A contact's Role stays free
/// text; <see cref="StandardRoles"/> are the suggestions. <see cref="SiteContact.Receives"/> holds the notice kinds, and the
/// email drafts (Email Reports, a follow-up notice) address the contacts that receive that kind, else the primary contact.
/// </summary>
public static class ContactNotices
{
    public const string Reports = "Reports";
    public const string FollowUps = "Follow-ups";
    public const string Billing = "Billing";

    /// <summary>
    /// Messages by email (MSG.20): the contact gets the practice's messages in the site's conversations by email and may answer by
    /// email; the sync service sends and reads them (D330).
    /// </summary>
    public const string Messages = Olympus.Sync.Contracts.MailBridge.MessagesKind;

    /// <summary>The notice kinds in the order the editor lists them.</summary>
    public static IReadOnlyList<string> Kinds { get; } = new[] { Reports, FollowUps, Billing, Messages };

    /// <summary>The role suggestions in the contact editor.</summary>
    public static IReadOnlyList<string> StandardRoles { get; } = new[]
    {
        "Radiation Safety Officer", "Chief Technologist", "Imaging Manager", "Billing", "Facilities Manager", "Medical Director"
    };

    /// <summary>The stored text's kinds (known kinds only, in <see cref="Kinds"/> order).</summary>
    public static IReadOnlyList<string> Parse(string? stored)
    {
        if (string.IsNullOrWhiteSpace(stored)) return Array.Empty<string>();
        var parts = stored.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return Kinds.Where(k => parts.Contains(k, StringComparer.OrdinalIgnoreCase)).ToList();
    }

    /// <summary>The text to store: the known kinds joined by "; ", or null.</summary>
    public static string? Normalize(string? stored) => Join(Parse(stored));

    public static string? Join(IEnumerable<string> kinds)
    {
        var list = kinds.ToList();
        var text = string.Join("; ", Kinds.Where(k => list.Contains(k, StringComparer.OrdinalIgnoreCase)));
        return text.Length == 0 ? null : text;
    }

    /// <summary>The text to store from the editor's three ticks.</summary>
    public static string? Join(bool reports, bool followUps, bool billing, bool messages = false) =>
        Join(new[] { reports ? Reports : null, followUps ? FollowUps : null, billing ? Billing : null, messages ? Messages : null }.OfType<string>());

    public static bool Receives(SiteContact contact, string kind) => Parse(contact.Receives).Contains(kind, StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Who an email of <paramref name="kind"/> goes to: the contacts with an email address that receive it; when none does, the
    /// primary contact (else the first with an email address).
    /// </summary>
    public static IReadOnlyList<SiteContact> RecipientsFor(IEnumerable<SiteContact> contacts, string kind)
    {
        var withEmail = contacts.Where(c => !string.IsNullOrWhiteSpace(c.Email)).ToList();
        var chosen = withEmail.Where(c => Receives(c, kind)).ToList();
        if (chosen.Count > 0) return chosen;
        var fallback = withEmail.OrderByDescending(c => c.IsPrimary).FirstOrDefault();
        return fallback is null ? Array.Empty<SiteContact>() : new[] { fallback };
    }
}
