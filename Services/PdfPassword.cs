using System;
using System.IO;
using QuestPDF.Fluent;

namespace Olympus_2.Services;

/// <summary>
/// Q89: locks a PDF with a password (AES-256, QuestPDF's own document encryption through its bundled qpdf library, no extra package).
/// The password opens the file; a random owner password stops the file from being edited without it. The password is held in memory only
/// while the PDF is locked: it is never stored, logged or put in an error message.
/// </summary>
public static class PdfPassword
{
    public const int MinimumLength = 4;

    /// <summary>The PDF locked with <paramref name="password"/>; the input is returned unchanged for a blank password.</summary>
    /// <exception cref="InvalidOperationException">The file could not be locked (the message never contains the password).</exception>
    public static byte[] Protect(byte[] pdf, string? password)
    {
        if (string.IsNullOrEmpty(password)) return pdf;
        var folder = Path.Combine(Path.GetTempPath(), "Olympus", "PdfLock", Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(folder);
            var input = Path.Combine(folder, "in.pdf");
            var output = Path.Combine(folder, "out.pdf");
            File.WriteAllBytes(input, Reporting.PdfCertificateSignature.Without(pdf));   // the lock changes the file, which would break a signature (Q88)
            DocumentOperation.LoadFile(input)
                .Encrypt(new DocumentOperation.Encryption256Bit
                {
                    UserPassword = password,
                    OwnerPassword = Guid.NewGuid().ToString("N"),
                    AllowPrinting = true
                })
                .Save(output);
            return File.ReadAllBytes(output);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException or DllNotFoundException or ArgumentException)
        {
            LogService.Warn("Could not lock a PDF with a password (" + e.GetType().Name + ")");
            throw new InvalidOperationException("Could not lock the PDF with a password.");
        }
        finally
        {
            Cleanup.TryDeleteFolder(folder, log: false);
        }
    }

    /// <summary>True when the bytes are a PDF with an /Encrypt entry (a locked file).</summary>
    public static bool IsLocked(byte[] pdf) => System.Text.Encoding.Latin1.GetString(pdf).Contains("/Encrypt", StringComparison.Ordinal);

    /// <summary>Why <paramref name="password"/> can't be used, or null.</summary>
    public static string? Problem(string? password) =>
        string.IsNullOrEmpty(password) || password.Length < MinimumLength ? $"Type a password of at least {MinimumLength} characters." : null;
}
