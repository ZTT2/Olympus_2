using System;
using System.Collections.Generic;
using System.Globalization;
using Olympus_2.Data;
using Olympus_2.Models.Audit;

namespace Olympus_2.Models;

/// <summary>ADM.16: an account's permission overrides (administrators only, audited).</summary>
public static partial class UserManager
{
    public const string PermissionsRefusal = "Only an administrator can change an account's permissions.";

    public const string PermissionsLevelRefusal =
        "Only a physicist account's permissions can be changed. Other access levels keep their preset.";

    /// <summary>
    /// Replaces the account's permission overrides (Administration › Permissions). Values equal to the account's access level
    /// preset are not stored; only a physicist account takes overrides. A change writes one audit row under the account, field
    /// <c>PermissionOverrides</c>, naming each changed permission before and after. Returns false when nothing changed.
    /// </summary>
    public static bool SetPermissionOverrides(int userId, IReadOnlyDictionary<Permission, bool> overrides)
    {
        ClientAccess.EnsureAdministrator(PermissionsRefusal);
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var before = Db.QueryFirst(transaction, $"SELECT {Columns} FROM Users WHERE ID = $id", Read, ("$id", userId))
                     ?? throw new InvalidOperationException("That account no longer exists.");
        var text = Permissions.Format(before.AccessLevel, overrides);
        if (text is not null && before.AccessLevel != Permissions.OverridableLevel) throw new InvalidOperationException(PermissionsLevelRefusal);
        if (string.Equals(text, before.PermissionOverrides, StringComparison.Ordinal)) return false;
        Db.Execute(transaction, "UPDATE Users SET PermissionOverrides = $p WHERE ID = $id", ("$p", text), ("$id", userId));
        AuditTrail.RecordChanges(transaction, "User", userId.ToString(CultureInfo.InvariantCulture),
            new (string, string?, string?)[] { ("PermissionOverrides", Permissions.Describe(before.PermissionOverrides), Permissions.Describe(text)) });
        transaction.Commit();
        return true;
    }
}
