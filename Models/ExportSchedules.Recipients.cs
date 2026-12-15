using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus.Sync.Contracts;
using Olympus_2.Data;

namespace Olympus_2.Models;

// Who a scheduled email may go to (Q80): the sync service applies one rule (MailBridge.RecipientRule); the dialog shows the same words and says, for each
// address, which part of the rule it depends on.
public static partial class ExportSchedules
{
    /// <summary>The email addresses of the practice's staff accounts (a profile address counts only once its owner confirmed it).</summary>
    public static List<string> StaffAddresses() =>
        UserManager.GetUsers().Select(u => u.EMail?.Trim()).OfType<string>().Where(e => e.Length > 0).ToList();

    /// <summary>The addresses of the accounts that may see site groups: administrators and physicists.</summary>
    public static List<string> GroupReaders() =>
        UserManager.GetUsers().Where(ClientAccess.CanEdit).Select(u => u.EMail?.Trim()).OfType<string>().Where(e => e.Length > 0).ToList();

    /// <summary>The email addresses of the site contacts.</summary>
    public static List<string> ContactAddresses()
    {
        try
        {
            return Db.Query("SELECT Email FROM SiteContacts WHERE Email IS NOT NULL AND TRIM(Email) <> ''", r => r.GetString(0).Trim());
        }
        catch (SqliteException)
        {
            return [];
        }
    }

    /// <summary>
    /// One line per typed address that says which part of the rule decides it: a staff address (it counts only after its owner confirmed it in Settings),
    /// a site contact (only if an administrator added it) or neither (only if an administrator approved the address or its domain). Empty when no address is typed.
    /// </summary>
    public static IReadOnlyList<string> RecipientNotes(IEnumerable<string> recipients, IReadOnlyCollection<string> staff, IReadOnlyCollection<string> contacts) =>
        recipients.Select(a =>
            staff.Contains(a, StringComparer.OrdinalIgnoreCase) ? $"{a}: a staff address. It counts only after that person confirmed it by a code (Settings > Notifications)."
            : contacts.Contains(a, StringComparer.OrdinalIgnoreCase) ? $"{a}: a site contact. It counts only if an administrator added it."
            : $"{a}: not a staff address or a site contact. It counts only if an administrator approved the address or its domain.").ToList();
}
