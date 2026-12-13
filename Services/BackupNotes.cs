using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace Olympus_2.Services;

/// <summary>
/// What the administrator noted about one backup file (ADM.04, ADM.07): kept forever (automatic cleanup leaves it), a short
/// label, and the result of the last Verify.
/// </summary>
public sealed record BackupNote
{
    /// <summary>Keep forever: <see cref="BackupService.Prune"/> never deletes this backup.</summary>
    public bool Pinned { get; init; }

    /// <summary>A short label ("Year-end 2026", "Before the big import"); null when none.</summary>
    public string? Label { get; init; }

    /// <summary>When Verify last ran (local time); null when never.</summary>
    public DateTime? VerifiedAt { get; init; }

    /// <summary>Whether the last Verify passed.</summary>
    public bool VerifiedOk { get; init; }

    /// <summary>What the last Verify found: the table counts, or what is wrong.</summary>
    public string? VerifiedMessage { get; init; }

    /// <summary>Nothing noted: the entry can be left out of the file.</summary>
    public bool IsEmpty => !Pinned && Label is null && VerifiedAt is null;
}

/// <summary>
/// The backup notes (ADM.04, ADM.07): one JSON file beside the backups in the Backups folder (<see cref="FileName"/>), keyed by
/// backup file name, so the notes move with the folder and never touch the database. An unreadable file reads as no notes;
/// entries of backups that no longer exist are dropped when the file is next written. Local to this computer, never synced.
/// </summary>
public static class BackupNotes
{
    public const string FileName = "Backup notes.json";

    /// <summary>The longest label kept; a longer one is cut.</summary>
    public const int MaxLabelLength = 60;

    private static readonly System.Threading.Lock Gate = new();
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    private static string PathIn(string folder) => Path.Combine(folder, FileName);

    /// <summary>The notes in <paramref name="folder"/> by backup file name (case ignored); empty when there are none.</summary>
    public static Dictionary<string, BackupNote> Read(string folder)
    {
        lock (Gate) return ReadLocked(folder);
    }

    private static Dictionary<string, BackupNote> ReadLocked(string folder)
    {
        var notes = new Dictionary<string, BackupNote>(StringComparer.OrdinalIgnoreCase);
        try
        {
            var path = PathIn(folder);
            if (!File.Exists(path)) return notes;
            if (JsonSerializer.Deserialize<Dictionary<string, BackupNote>>(File.ReadAllText(path)) is { } stored)
                foreach (var (name, note) in stored) notes[name] = note;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            LogService.Warn($"The backup notes ({FileName}) could not be read", e);
        }

        return notes;
    }

    /// <summary>The file names of the backups kept forever.</summary>
    public static HashSet<string> PinnedNames(string folder) =>
        Read(folder).Where(n => n.Value.Pinned).Select(n => n.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>Keeps <paramref name="fileName"/> forever (or lets automatic cleanup remove it again).</summary>
    public static void SetPinned(string folder, string fileName, bool pinned) => Change(folder, fileName, n => n with { Pinned = pinned });

    /// <summary>Sets the label (blank removes it; trimmed and cut to <see cref="MaxLabelLength"/>).</summary>
    public static void SetLabel(string folder, string fileName, string? label) =>
        Change(folder, fileName, n => n with { Label = CleanLabel(label) });

    /// <summary>Records a Verify result at <paramref name="at"/>.</summary>
    public static void RecordVerify(string folder, string fileName, BackupCheck check, DateTime at) =>
        Change(folder, fileName, n => n with { VerifiedAt = at, VerifiedOk = check.IsValid, VerifiedMessage = check.Message });

    internal static string? CleanLabel(string? label)
    {
        var text = label?.Trim();
        if (string.IsNullOrEmpty(text)) return null;
        return text.Length > MaxLabelLength ? text[..MaxLabelLength] : text;
    }

    private static void Change(string folder, string fileName, Func<BackupNote, BackupNote> change)
    {
        lock (Gate)
        {
            var notes = ReadLocked(folder);
            notes[fileName] = change(notes.TryGetValue(fileName, out var note) ? note : new BackupNote());
            // Only notes of backups still in the folder are kept.
            var kept = notes.Where(n => !n.Value.IsEmpty && File.Exists(Path.Combine(folder, n.Key)))
                .OrderBy(n => n.Key, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(n => n.Key, n => n.Value, StringComparer.OrdinalIgnoreCase);
            Directory.CreateDirectory(folder);
            var path = PathIn(folder);
            var temp = path + ".partial";
            File.WriteAllText(temp, JsonSerializer.Serialize(kept, JsonOptions));
            File.Move(temp, path, overwrite: true);
        }
    }

    /// <summary>"Verified today", "Verified yesterday", "Verified 1 Dec" (or "Verify failed …"), for a backup row.</summary>
    public static string VerifiedText(BackupNote note, DateTime today)
    {
        if (note.VerifiedAt is not { } at) return "Not checked";
        var day = at.Date == today.Date ? "today" : at.Date == today.Date.AddDays(-1) ? "yesterday" : at.ToString("d MMM yyyy", CultureInfo.CurrentCulture);
        return note.VerifiedOk ? $"Verified {day}" : $"Verify failed {day}";
    }
}
