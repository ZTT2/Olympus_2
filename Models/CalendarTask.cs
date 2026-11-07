using System;
using System.IO;
using Avalonia.Media.Imaging;

namespace Olympus_2.Models;

/// <summary>A task shown on the dashboard calendar. Deleted once it is both completed and approved.</summary>
public class CalendarTask
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public DateTime StartAt { get; set; }
    public DateTime EndAt { get; set; }
    public string? Notes { get; set; }

    public int AssignedUserId { get; set; }
    public string AssignedUserName { get; set; } = string.Empty;
    public int CreatedByUserId { get; set; }

    public bool IsCompleted { get; set; }
    public DateTime? CompletedAt { get; set; }

    public bool IsApproved { get; set; }
    public int? ApprovedByUserId { get; set; }
    public DateTime? ApprovedAt { get; set; }

    public string TimeRangeText => StartAt.Date == EndAt.Date
        ? $"{StartAt:h:mm tt} – {EndAt:h:mm tt}"
        : $"{StartAt:MMM d, h:mm tt} – {EndAt:MMM d, h:mm tt}";

    public string StatusText => IsApproved ? "Approved"
        : IsCompleted ? "Completed – awaiting approval"
        : "Open";
}

/// <summary>An image attached to a task. The bytes live in the database, not on disk.</summary>
public class TaskAttachment
{
    public int Id { get; set; }
    public int TaskId { get; set; }
    public string FileName { get; set; } = string.Empty;
    public string ContentType { get; set; } = string.Empty;
    public byte[] Data { get; set; } = Array.Empty<byte>();
    public DateTime AddedAt { get; set; }

    /// <summary>Decoded once when loaded so the UI does not re-decode on every binding pass.</summary>
    public Bitmap? Thumbnail { get; private set; }

    public void LoadThumbnail()
    {
        try
        {
            using var stream = new MemoryStream(Data);
            Thumbnail = new Bitmap(stream);
        }
        catch (Exception)
        {
            Thumbnail = null; // Not a decodable image; the UI falls back to the file name.
        }
    }
}
