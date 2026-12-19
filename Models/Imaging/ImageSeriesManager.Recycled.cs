using System;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models.Audit;

namespace Olympus_2.Models.Imaging;

// The recycled image guard's stored side (B4.13): each file's pixel and SOP UID fingerprints, and the note a physicist wrote to
// acknowledge a warning. Staff only; the fingerprints are hashes, never the UID or the pixels.
public static partial class ImageSeriesManager
{
    /// <summary>The longest acknowledgement note kept.</summary>
    public const int RecycleNoteMaxLength = 500;

    private static void EnsureRecycleColumns(SqliteConnection connection)
    {
        Db.EnsureColumns(connection, "ImageSeriesFiles", ("PixelSha256", "TEXT"), ("SopUidHash", "TEXT"));
        Db.EnsureColumns(connection, "ImageSeries", ("RecycleNote", "TEXT"));
        Db.Execute(connection, "CREATE INDEX IF NOT EXISTS IX_ImageSeriesFiles_Pixel ON ImageSeriesFiles(PixelSha256)");
        Db.Execute(connection, "CREATE INDEX IF NOT EXISTS IX_ImageSeriesFiles_Sop ON ImageSeriesFiles(SopUidHash)");
    }

    /// <summary>The note that acknowledged the recycled image warning of this series; null when none was written.</summary>
    public static string? RecycleNoteOf(int seriesId) =>
        Db.QueryFirst("SELECT RecycleNote FROM ImageSeries WHERE ID = $id", r => r.Str(0), ("$id", seriesId));

    /// <summary>
    /// Writes the note that acknowledges what the recycled image guard found about a series (audited). The note is required.
    /// Allowed on a series of a signed test: it adds no image and changes no result.
    /// </summary>
    public static void AcknowledgeRecycled(int seriesId, string note)
    {
        ClientAccess.EnsureCanEdit();
        var text = (note ?? string.Empty).Trim();
        if (text.Length == 0) throw new ArgumentException("Write a note to acknowledge the warning.", nameof(note));
        if (text.Length > RecycleNoteMaxLength) text = text[..RecycleNoteMaxLength];
        using var c = Db.Open();
        using var tx = Db.BeginWrite(c);
        var before = Db.QueryFirst(tx, "SELECT RecycleNote FROM ImageSeries WHERE ID = $id", r => (Found: true, Note: r.Str(0)), ("$id", seriesId));
        if (!before.Found) throw new InvalidOperationException("That image series no longer exists.");
        var now = DateTime.UtcNow;
        Db.Execute(tx, "UPDATE ImageSeries SET RecycleNote = $n, ModifiedAt = $now WHERE ID = $id", ("$n", text), ("$now", now), ("$id", seriesId));
        AuditTrail.Record(tx, Entity, IdText(seriesId), AuditTrail.Changed, "RecycledImageNote", before.Note, text, now);
        tx.Commit();
    }
}
