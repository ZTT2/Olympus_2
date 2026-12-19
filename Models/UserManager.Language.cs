using System;
using System.Globalization;
using System.Linq;
using Olympus.Sync.Contracts;
using Olympus_2.Data;
using Olympus_2.Models.Audit;

namespace Olympus_2.Models;

/// <summary>The language of an account's client pages (B3.10, <c>Users.Language</c>): the web client and Daily QC. Physicist screens stay English.</summary>
public static partial class UserManager
{
    /// <summary>The stored language of an account: a known code, else English.</summary>
    public static string LanguageOf(int? userId)
    {
        if (userId is null) return ClientLanguages.English;
        using var connection = Db.Open();
        if (!Db.HasColumn(connection, "Users", ClientLanguages.Column)) return ClientLanguages.English;
        return ClientLanguages.Of(Db.Query(connection, "SELECT Language FROM Users WHERE ID = $id", r => r.Str(0), ("$id", userId)).FirstOrDefault());
    }

    /// <summary>Sets an account's language: the account itself, or an administrator for anyone. Audited (field <c>Language</c>).</summary>
    public static void SetLanguage(int userId, string code)
    {
        if (!ClientLanguages.IsKnown(code)) throw new ArgumentException("Choose one of the languages.", nameof(code));
        if (GlobalConfig.currentUser is not { UserId: { } me } user || (me != userId && !user.IsAdministrator))
            throw new UnauthorizedAccessException("You can change only your own language.");
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var before = Db.Query(transaction, "SELECT Language FROM Users WHERE ID = $id", r => r.Str(0), ("$id", userId)).FirstOrDefault();
        var stored = code == ClientLanguages.English ? null : code;
        if (before == stored) return;
        Db.Execute(transaction, "UPDATE Users SET Language = $l WHERE ID = $id", ("$l", stored), ("$id", userId));
        AuditTrail.Record(transaction, "User", userId.ToString(CultureInfo.InvariantCulture), AuditTrail.Changed, "Language",
            ClientLanguages.Of(before), code);
        transaction.Commit();
    }
}
