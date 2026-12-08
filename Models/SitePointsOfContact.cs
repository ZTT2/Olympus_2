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
                 SELECT ID, SiteID, Name, Role, Phone, Email, Notes, IsPrimary FROM SiteContacts
                 WHERE SiteID = $s ORDER BY IsPrimary DESC, Name COLLATE NOCASE
                 """, Read, ("$s", siteId));

    private static SiteContact Read(SqliteDataReader r) => new()
    {
        Id = r.Int(0), SiteId = r.Int(1) ?? 0, Name = r.Str(2) ?? string.Empty, Role = r.Str(3), Phone = r.Str(4),
        Email = r.Str(5), Notes = r.Str(6), IsPrimary = r.Bool(7) ?? false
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
            ? Db.Query(transaction, "SELECT ID, SiteID, Name, Role, Phone, Email, Notes, IsPrimary FROM SiteContacts WHERE ID = $id",
                Read, ("$id", existing))
            : new List<SiteContact>();
        var before = previous.Count > 0 ? previous[0] : null;

        (string Name, object? Value)[] values =
        [
            ("$site", contact.SiteId), ("$name", contact.Name.Trim()), ("$role", contact.Role.NullIfBlank()),
            ("$phone", contact.Phone.NullIfBlank()), ("$email", contact.Email.NullIfBlank()), ("$notes", contact.Notes.NullIfBlank()),
            ("$primary", contact.IsPrimary ? 1 : 0)
        ];

        if (contact.IsPrimary)
            Db.Execute(transaction, "UPDATE SiteContacts SET IsPrimary = 0 WHERE SiteID = $site AND IsPrimary = 1",
                ("$site", contact.SiteId));

        string entityId;
        if (contact.Id is null)
        {
            contact.Id = (int)Db.Insert(transaction, """
                                    INSERT INTO SiteContacts (SiteID, Name, Role, Phone, Email, Notes, IsPrimary)
                                    VALUES ($site, $name, $role, $phone, $email, $notes, $primary)
                                    """, values);
            entityId = contact.Id.Value.ToString(CultureInfo.InvariantCulture);
            AuditTrail.Record(transaction, Entity, entityId, AuditTrail.Created, "Name", null, contact.Name.Trim(), now);
        }
        else
        {
            Db.Execute(transaction, """
                                    UPDATE SiteContacts SET SiteID = $site, Name = $name, Role = $role, Phone = $phone, Email = $email,
                                        Notes = $notes, IsPrimary = $primary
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
                }, now);
        }

        return contact.Id.Value;
    }

    /// <summary>Removes a contact. The removal is recorded with the contact's name.</summary>
    public static void Delete(int contactId)
    {
        ClientAccess.EnsureCanEdit();
        using var connection = Db.Open();
        var existing = Db.Query(connection, "SELECT ID, SiteID, Name, Role, Phone, Email, Notes, IsPrimary FROM SiteContacts WHERE ID = $id",
            Read, ("$id", contactId));
        using var transaction = Db.BeginWrite(connection);
        Db.Execute(transaction, "DELETE FROM SiteContacts WHERE ID = $id", ("$id", contactId));
        if (existing.Count > 0)
            AuditTrail.Record(transaction, Entity, contactId.ToString(CultureInfo.InvariantCulture), AuditTrail.Deleted,
                "Name", existing[0].Name, null);
        transaction.Commit();
    }

}
