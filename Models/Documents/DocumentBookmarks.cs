using System;
using System.Collections.Generic;
using Olympus_2.Data;
using Olympus_2.Services;

namespace Olympus_2.Models.Documents;

/// <summary>A named page of a Resources document ("Module 1 · p. 14"): what Pick bookmark offers when citing a page (block #23).</summary>
public sealed record DocumentBookmark(int Id, int ResourceId, int? Page, string Label, string? CreatedBy)
{
    public string Display => Page is { } p ? $"{Label} · p. {p}" : Label;
}

/// <summary>Bookmarks of Resources documents (block #23). Staff only.</summary>
public static class DocumentBookmarks
{
    public static List<DocumentBookmark> Of(int resourceId) =>
        Db.Query("SELECT ID, ResourceID, Page, Label, CreatedBy FROM DocumentBookmarks WHERE ResourceID = $r ORDER BY Page, Label COLLATE NOCASE",
            reader => new DocumentBookmark(reader.GetInt32(0), reader.GetInt32(1), reader.Int(2), reader.Str(3) ?? "", reader.Str(4)),
            ("$r", resourceId));

    public static int Add(int resourceId, int? page, string label)
    {
        ClientAccess.EnsureCanEdit();
        if (string.IsNullOrWhiteSpace(label)) throw new ArgumentException("Enter a name for the bookmark.", nameof(label));
        using var connection = Db.Open();
        return (int)Db.Insert(connection, """
                                          INSERT INTO DocumentBookmarks (ResourceID, Page, Label, CreatedBy, CreatedAt)
                                          VALUES ($r, $p, $l, $by, $at)
                                          """,
            ("$r", resourceId), ("$p", page is > 0 ? page : null), ("$l", label.Trim()),
            ("$by", GlobalConfig.currentUser?.DisplayName), ("$at", DateTime.UtcNow));
    }

    public static void Delete(int bookmarkId)
    {
        ClientAccess.EnsureCanEdit();
        Db.Execute("DELETE FROM DocumentBookmarks WHERE ID = $id", ("$id", bookmarkId));
    }
}
