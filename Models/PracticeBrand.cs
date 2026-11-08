using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models.Audit;
using Olympus_2.Services;
using SkiaSharp;

namespace Olympus_2.Models;

/// <summary>
/// The practice brand (glossary): the practice's name, up to three contact lines and the stored logo path.
/// <see cref="LogoPath"/> is a portable path such as "Practice/logo-20261108101500.png".
/// </summary>
public sealed record PracticeBrand(string? Name, IReadOnlyList<string> ContactLines, string? LogoPath)
{
    public static PracticeBrand Empty { get; } = new(null, Array.Empty<string>(), null);

    /// <summary>No name and no logo: nothing to print.</summary>
    public bool IsEmpty => string.IsNullOrWhiteSpace(Name) && string.IsNullOrWhiteSpace(LogoPath);
}

/// <summary>
/// Stores the practice brand: one row in table <c>PracticeBrand</c> and the logo in <c>Assets/Practice/</c>
/// (architecture.md §5). Anyone may read it (reports print it); only an administrator changes it, and every change is
/// audited. A new logo gets a new timestamped file, and the old file is deleted after the transaction commits.
/// </summary>
public static class PracticeBrandManager
{
    public const string Entity = "PracticeBrand";
    public const string AssetSubfolder = "Practice";
    public const int MaxNameLength = 120;
    public const int MaxContactLines = 3;
    public const int MaxContactLineLength = 100;
    public const long MaxLogoFileBytes = 2L * 1024 * 1024;
    public const int MaxLogoSourcePixels = 8000;
    public const int MaxLogoStoredWidth = 1200;

    private const string AdminMessage = "Only administrators can change the practice brand.";

    public static string LogoFolder => Path.Combine(GlobalConfig.assetsRoot, AssetSubfolder);

    public static void CreateTables()
    {
        using var connection = Db.Open();
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS PracticeBrand (
                                   Id  INTEGER PRIMARY KEY CHECK (Id = 1),
                                   Name  TEXT,
                                   ContactLines  TEXT,
                                   LogoPath  TEXT,
                                   UpdatedAt  TEXT,
                                   UpdatedBy  TEXT);
                               """);
    }

    /// <summary>The saved practice brand; <see cref="PracticeBrand.Empty"/> before the first save.</summary>
    public static PracticeBrand Get()
    {
        using var connection = Db.Open();
        return Read(connection);
    }

    private static PracticeBrand Read(Microsoft.Data.Sqlite.SqliteConnection connection)
    {
        var rows = Db.Query(connection, "SELECT Name, ContactLines, LogoPath FROM PracticeBrand WHERE Id = 1",
            r => new PracticeBrand(r.Str(0), SplitLines(r.Str(1)), r.Str(2)));
        return rows.Count > 0 ? rows[0] : PracticeBrand.Empty;
    }

    private static IReadOnlyList<string> SplitLines(string? joined) =>
        string.IsNullOrEmpty(joined)
            ? Array.Empty<string>()
            : joined.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).Take(MaxContactLines).ToList();

    /// <summary>
    /// Saves the name and contact lines (the logo is unchanged). Blank lines are dropped and the rest trimmed; more than
    /// three lines, or text over the length limits, is refused.
    /// </summary>
    public static void Save(string? name, IEnumerable<string?> contactLines)
    {
        ClientAccess.EnsureAdministrator(AdminMessage);
        var cleanName = string.IsNullOrWhiteSpace(name) ? null : name.Trim();
        var lines = contactLines.Where(l => !string.IsNullOrWhiteSpace(l)).Select(l => l!.Trim()).ToList();
        if (cleanName is { Length: > MaxNameLength })
            throw new ArgumentException($"The practice name can be at most {MaxNameLength} characters.", nameof(name));
        if (lines.Count > MaxContactLines)
            throw new ArgumentException($"Use at most {MaxContactLines} contact lines.", nameof(contactLines));
        if (lines.Any(l => l.Length > MaxContactLineLength))
            throw new ArgumentException($"A contact line can be at most {MaxContactLineLength} characters.", nameof(contactLines));
        var joined = lines.Count == 0 ? null : string.Join("\n", lines);

        using var connection = Db.Open();
        using var transaction = connection.BeginTransaction();
        var before = Read(connection);
        Upsert(transaction, "Name = excluded.Name, ContactLines = excluded.ContactLines", cleanName, joined, before.LogoPath);
        AuditTrail.RecordChanges(transaction, Entity, "1", new (string, string?, string?)[]
        {
            ("Name", before.Name, cleanName),
            ("ContactLines", before.ContactLines.Count == 0 ? null : string.Join(" | ", before.ContactLines),
                lines.Count == 0 ? null : string.Join(" | ", lines))
        });
        transaction.Commit();
    }

    /// <summary>
    /// Sets the logo from a PNG or JPEG file. The file must be at most 2 MB, decode as an image and be at most 8000 px a
    /// side; it is resized to at most 1200 px wide and stored as PNG under a new name. Throws <see cref="InvalidOperationException"/>
    /// with a message for the user when the file is refused.
    /// </summary>
    public static void SetLogo(string sourceFile)
    {
        ClientAccess.EnsureAdministrator(AdminMessage);
        var png = PrepareLogo(sourceFile);

        Directory.CreateDirectory(LogoFolder);
        var target = Path.Combine(LogoFolder, $"logo-{DateTime.Now.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture)}.png");
        for (var n = 2; File.Exists(target); n++)
            target = Path.Combine(LogoFolder, $"logo-{DateTime.Now.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture)}-{n}.png");
        File.WriteAllBytes(target, png);
        var stored = GlobalConfig.ToStoredAssetPath(target);

        string? previous;
        try
        {
            using var connection = Db.Open();
            using var transaction = connection.BeginTransaction();
            var before = Read(connection);
            previous = before.LogoPath;
            Upsert(transaction, "LogoPath = excluded.LogoPath", before.Name, JoinLines(before.ContactLines), stored);
            AuditTrail.RecordChanges(transaction, Entity, "1", new (string, string?, string?)[]
            {
                ("LogoPath", FileNameOf(before.LogoPath), Path.GetFileName(target))
            });
            transaction.Commit();
        }
        catch
        {
            DeleteQuietly(target);
            throw;
        }

        if (previous is not null && previous != stored) DeleteLogoFile(previous);
    }

    /// <summary>Removes the logo (name and contact lines stay).</summary>
    public static void RemoveLogo()
    {
        ClientAccess.EnsureAdministrator(AdminMessage);
        using var connection = Db.Open();
        using var transaction = connection.BeginTransaction();
        var before = Read(connection);
        if (before.LogoPath is null) return;
        Upsert(transaction, "LogoPath = excluded.LogoPath", before.Name, JoinLines(before.ContactLines), null);
        AuditTrail.RecordChanges(transaction, Entity, "1", new (string, string?, string?)[]
        {
            ("LogoPath", FileNameOf(before.LogoPath), null)
        });
        transaction.Commit();
        DeleteLogoFile(before.LogoPath);
    }

    /// <summary>
    /// The practice brand as the report services take it. Reads the row and the logo file once; call on a pool thread.
    /// A missing or unreadable logo file is logged and printed as no logo; a failure here never stops a report.
    /// </summary>
    public static ReportLetterhead LoadLetterhead()
    {
        try
        {
            var brand = Get();
            if (brand.IsEmpty) return ReportLetterhead.None;
            return new ReportLetterhead(brand.Name, brand.ContactLines, LoadLogo(brand));
        }
        catch (Exception e)
        {
            LogService.Warn("Could not read the practice brand; the report prints without a letterhead", e);
            return ReportLetterhead.None;
        }
    }

    /// <summary>The logo's PNG bytes, or null when there is no logo or its file is missing or unreadable.</summary>
    public static byte[]? LoadLogo(PracticeBrand brand)
    {
        if (string.IsNullOrWhiteSpace(brand.LogoPath)) return null;
        try
        {
            var file = GlobalConfig.ResolveAssetPath(brand.LogoPath);
            if (file is null)
            {
                LogService.Warn($"The practice logo file is missing: {brand.LogoPath}");
                return null;
            }

            return File.ReadAllBytes(file);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            LogService.Warn($"Could not read the practice logo {brand.LogoPath}", e);
            return null;
        }
    }

    // ------------------------------------------------------------------ logo checks

    /// <summary>The checks of spec §3.2, in order, then resize and re-encode as PNG.</summary>
    internal static byte[] PrepareLogo(string sourceFile)
    {
        if (!File.Exists(sourceFile)) throw new InvalidOperationException("The logo file no longer exists.");
        if (new FileInfo(sourceFile).Length > MaxLogoFileBytes)
            throw new InvalidOperationException("The logo file is larger than 2 MB. Choose a smaller file.");

        using var codec = SKCodec.Create(sourceFile);
        if (codec is null || codec.EncodedFormat is not (SKEncodedImageFormat.Png or SKEncodedImageFormat.Jpeg))
            throw new InvalidOperationException("The logo must be a PNG or JPEG image.");
        if (codec.Info.Width > MaxLogoSourcePixels || codec.Info.Height > MaxLogoSourcePixels)
            throw new InvalidOperationException($"The logo is larger than {MaxLogoSourcePixels} pixels on a side. Choose a smaller image.");

        using var decoded = SKBitmap.Decode(codec);
        if (decoded is null || decoded.Width <= 0 || decoded.Height <= 0)
            throw new InvalidOperationException("The logo must be a PNG or JPEG image.");

        SKBitmap? resized = null;
        try
        {
            var bitmap = decoded;
            if (decoded.Width > MaxLogoStoredWidth)
            {
                var height = Math.Max(1, (int)Math.Round(decoded.Height * (double)MaxLogoStoredWidth / decoded.Width));
                resized = decoded.Resize(new SKImageInfo(MaxLogoStoredWidth, height, decoded.ColorType, decoded.AlphaType),
                    new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
                if (resized is null) throw new InvalidOperationException("The logo could not be resized.");
                bitmap = resized;
            }

            using var image = SKImage.FromBitmap(bitmap);
            using var data = image.Encode(SKEncodedImageFormat.Png, 100);
            return data.ToArray();
        }
        finally
        {
            resized?.Dispose();
        }
    }

    // ------------------------------------------------------------------ helpers

    private static void Upsert(Microsoft.Data.Sqlite.SqliteTransaction transaction, string updateSet,
        string? name, string? contactLines, string? logoPath) =>
        Db.Execute(transaction, $"""
                                 INSERT INTO PracticeBrand (Id, Name, ContactLines, LogoPath, UpdatedAt, UpdatedBy, Uid)
                                 VALUES (1, $name, $lines, $logo, $at, $by, $uid)
                                 ON CONFLICT(Id) DO UPDATE SET {updateSet}, UpdatedAt = excluded.UpdatedAt, UpdatedBy = excluded.UpdatedBy
                                 """,
            ("$name", name), ("$lines", contactLines), ("$logo", logoPath),
            ("$at", DateTime.UtcNow.ToString("O")), ("$by", AuditTrail.CurrentUserName), ("$uid", SyncStore.PracticeBrandUid()));

    private static string? JoinLines(IReadOnlyList<string> lines) => lines.Count == 0 ? null : string.Join("\n", lines);

    private static string? FileNameOf(string? stored) => string.IsNullOrEmpty(stored) ? null : Path.GetFileName(stored);

    private static void DeleteLogoFile(string stored)
    {
        var file = GlobalConfig.ResolveAssetPath(stored);
        if (file is not null) DeleteQuietly(file);
    }

    private static void DeleteQuietly(string file)
    {
        try { File.Delete(file); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            LogService.Warn($"Could not delete the practice logo file {file}", e);
        }
    }
}
