using System;
using System.Collections.Generic;
using System.Globalization;
using Olympus_2.Data;
using Olympus_2.Models.Audit;

namespace Olympus_2.Models.Messages;

/// <summary>
/// The practice's quick replies for messages (option 6, D???; table <c>QuickReplies</c>, synced, staff only): a short name and a
/// text whose {site}, {unit} and {date} are filled in from the conversation. Administrators and physicists add, change and remove
/// them; client accounts never see them (they get fixed quick asks, <see cref="QuickAsks"/>). Changes are audited (QuickReply).
/// </summary>
public static class QuickReplies
{
    private const string Entity = "QuickReply";

    /// <summary>The client's fixed quick asks: a name and the text it puts in the message box.</summary>
    public static IReadOnlyList<(string Name, string Body)> QuickAsks { get; } =
    [
        ("When can you come?", "When can you visit {site}? Please let us know a date."),
        ("Report question", "We have a question about the report for {unit}:"),
        ("Service done", "The service engineer has been for {unit}. Can you retest it?"),
    ];

    /// <summary>Built-in quick replies offered until the practice saves its own.</summary>
    public static IReadOnlyList<QuickReply> Defaults { get; } =
    [
        new(0, "We will plan it", "Thank you. We have your request for {site} and will plan the visit. We will confirm the date soon.", 0),
        new(0, "Visit booked", "Your visit to {site} is booked for {date}.", 1),
        new(0, "Please send the service report", "Please attach the engineer's service report for {unit}, so we can plan the retest.", 2),
    ];

    /// <summary>The practice's quick replies in their order; the built-in ones when none are saved (or the table is missing).</summary>
    public static IReadOnlyList<QuickReply> All()
    {
        using var connection = Db.Open();
        if (!Db.TableExists(connection, "QuickReplies")) return Defaults;
        var saved = Db.Query(connection, "SELECT ID, Name, Body, SortOrder FROM QuickReplies ORDER BY SortOrder, ID",
            r => new QuickReply(r.Int(0) ?? 0, r.Str(1) ?? string.Empty, r.Str(2) ?? string.Empty, r.Int(3) ?? 0));
        return saved.Count == 0 ? Defaults : saved;
    }

    /// <summary>Adds a quick reply at the end, or changes one (<paramref name="id"/> set); staff only. Returns its ID.</summary>
    public static int Save(int? id, string name, string body, DateTime now)
    {
        ClientAccess.EnsureCanEdit(GlobalConfig.currentUser);
        if (GlobalConfig.currentUser is null) throw new UnauthorizedAccessException(ClientAccess.ClientMessage);
        var title = name.NullIfBlank() ?? throw new ArgumentException("Give the quick reply a name.", nameof(name));
        var text = body.NullIfBlank() ?? throw new ArgumentException("Write the quick reply's text.", nameof(body));
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        int saved;
        if (id is { } existing)
        {
            if (Db.Execute(transaction, "UPDATE QuickReplies SET Name = $n, Body = $b WHERE ID = $id", ("$n", title), ("$b", text), ("$id", existing)) == 0)
                throw new InvalidOperationException("That quick reply no longer exists.");
            AuditTrail.Record(transaction, Entity, Key(existing), AuditTrail.Changed, "Name", null, title);
            saved = existing;
        }
        else
        {
            var order = Db.ScalarLong(transaction, "SELECT COALESCE(MAX(SortOrder), -1) + 1 FROM QuickReplies");
            saved = (int)Db.Insert(transaction, "INSERT INTO QuickReplies (Name, Body, SortOrder, CreatedDate) VALUES ($n, $b, $o, $d)",
                ("$n", title), ("$b", text), ("$o", order), ("$d", now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)));
            AuditTrail.Record(transaction, Entity, Key(saved), AuditTrail.Created, "Name", null, title);
        }
        transaction.Commit();
        return saved;
    }

    /// <summary>Removes a saved quick reply (staff only).</summary>
    public static void Remove(int id)
    {
        ClientAccess.EnsureCanEdit(GlobalConfig.currentUser);
        if (GlobalConfig.currentUser is null) throw new UnauthorizedAccessException(ClientAccess.ClientMessage);
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var name = Db.Query(transaction, "SELECT Name FROM QuickReplies WHERE ID = $id", r => r.Str(0), ("$id", id));
        Db.Execute(transaction, "DELETE FROM QuickReplies WHERE ID = $id", ("$id", id));
        if (name.Count > 0) AuditTrail.Record(transaction, Entity, Key(id), AuditTrail.Deleted, "Name", name[0], null);
        transaction.Commit();
    }

    /// <summary>The text with {site}, {unit} and {date} filled in (a placeholder with no value is left as typed).</summary>
    public static string Fill(string body, string? site, string? unit, DateTime? date) =>
        body.Replace("{site}", site ?? "{site}", StringComparison.Ordinal)
            .Replace("{unit}", unit ?? "{unit}", StringComparison.Ordinal)
            .Replace("{date}", date?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "{date}", StringComparison.Ordinal);

    private static string Key(int id) => id.ToString(CultureInfo.InvariantCulture);
}
