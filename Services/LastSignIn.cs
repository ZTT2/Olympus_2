using System;
using System.IO;
using Olympus_2.Data;

namespace Olympus_2.Services;

/// <summary>
/// The username last signed in on this computer (SHL-07), so the sign-in screen fills it in and starts in Password. Kept in
/// <c>last-sign-in.txt</c> in the data folder: local, never synced, never a password. A file that can't be read or written is
/// logged and ignored.
/// </summary>
public static class LastSignIn
{
    public const string FileName = "last-sign-in.txt";

    /// <summary>The file; tests point it elsewhere. Null while the data folder is not known yet.</summary>
    public static Func<string?> FilePath { get; set; } =
        () => string.IsNullOrEmpty(GlobalConfig.appFolder) ? null : Path.Combine(GlobalConfig.appFolder, FileName);

    /// <summary>The remembered username, or null.</summary>
    public static string? Read()
    {
        try
        {
            if (FilePath() is not { } path || !File.Exists(path)) return null;
            var name = File.ReadAllText(path).Trim();
            return name.Length == 0 ? null : name;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            LogService.Warn("Could not read the last username", e);
            return null;
        }
    }

    /// <summary>Remembers <paramref name="username"/>; null or blank forgets it ("Not you?").</summary>
    public static void Save(string? username)
    {
        try
        {
            if (FilePath() is not { } path) return;
            if (string.IsNullOrWhiteSpace(username))
            {
                if (File.Exists(path)) File.WriteAllText(path, string.Empty);
                return;
            }
            if (Path.GetDirectoryName(path) is { Length: > 0 } folder) Directory.CreateDirectory(folder);
            File.WriteAllText(path, username.Trim());
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            LogService.Warn("Could not remember the last username", e);
        }
    }
}
