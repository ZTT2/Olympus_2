using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using Olympus_2.Data;
using Olympus_2.Models.Testing;

namespace Olympus_2.Services;

/// <summary>An autosaved test session read back: what was entered and when it was autosaved (UTC).</summary>
public sealed record RecoveredSession(DateTime SavedAtUtc, TestSession Session);

/// <summary>
/// The testing dialog's autosave files (test autosave): what is entered in an open, editable test session is written to one file
/// per account, unit and test session (<c>new</c> for a test not saved yet) in the data folder's <c>Recovery</c> folder, so a
/// half-done test survives a crash, a power cut or a closed laptop. Local only: never in the database, never synced, never
/// audited. The file is deleted when the test is saved or closed on purpose; the next time the testing dialog opens for that
/// unit (a new test) or that test session, a file left behind is offered back (Recover / Discard).
/// </summary>
public sealed class TestSessionRecovery
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = false };

    /// <summary>A store on <paramref name="folder"/> (tests pass a throw-away folder).</summary>
    public TestSessionRecovery(string folder) => Folder = folder;

    /// <summary>The app's store: <c>Recovery</c> in the data folder.</summary>
    public static TestSessionRecovery ForApp() => new(Path.Combine(GlobalConfig.appFolder, "Recovery"));

    /// <summary>The folder the files are written to.</summary>
    public string Folder { get; }

    /// <summary>The file of one account's work on one unit's test session (<paramref name="sessionId"/> null: a test not saved yet).</summary>
    public string PathFor(int userId, int unitId, int? sessionId) => Path.Combine(Folder,
        string.Create(CultureInfo.InvariantCulture, $"test-u{userId}-unit{unitId}-{(sessionId is { } id ? id.ToString(CultureInfo.InvariantCulture) : "new")}.json"));

    /// <summary>Writes the session to <paramref name="path"/> (through a temporary file, so a crash mid-write never leaves half a file).</summary>
    public static void Write(string path, TestSession session, DateTime savedAtUtc)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporary = path + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(new RecoveryFile(savedAtUtc, session), Json));
        File.Move(temporary, path, overwrite: true);
    }

    /// <summary><see cref="Write"/>; null when written, otherwise the error (a full disk or a locked file: the caller logs it and tries again).</summary>
    public static Exception? TryWrite(string path, TestSession session, DateTime savedAtUtc)
    {
        try
        {
            Write(path, session, savedAtUtc);
            return null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return e;
        }
    }

    /// <summary>The session autosaved at <paramref name="path"/>; null when there is none or it can't be read (logged, and the file deleted).</summary>
    public static RecoveredSession? Read(string path)
    {
        if (!File.Exists(path)) return null;
        try
        {
            var file = JsonSerializer.Deserialize<RecoveryFile>(File.ReadAllText(path), Json);
            if (file?.Session is not { } session) throw new JsonException("The file holds no test session.");
            // The reader gives plain dictionaries: the readings are looked up by key without regard to case.
            foreach (var result in session.Results.Concat(session.CarriedResults))
                result.Inputs = new Dictionary<string, string?>(result.Inputs, StringComparer.OrdinalIgnoreCase);
            return new RecoveredSession(DateTime.SpecifyKind(file.SavedAtUtc, DateTimeKind.Utc), session);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
        {
            LogService.Warn($"Could not read the autosaved test {Path.GetFileName(path)}; it is deleted.", e);
            Delete(path);
            return null;
        }
    }

    /// <summary>Deletes the file at <paramref name="path"/> when it is there (a failure is logged).</summary>
    public static void Delete(string path)
    {
        if (File.Exists(path)) Cleanup.TryDeleteFile(path, "an autosaved test");
    }

    /// <summary>What a file holds.</summary>
    private sealed record RecoveryFile(DateTime SavedAtUtc, TestSession Session);
}
