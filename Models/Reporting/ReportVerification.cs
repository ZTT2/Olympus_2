using System;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Olympus_2.Models.Testing;

namespace Olympus_2.Models.Reporting;

/// <summary>
/// The verification code of a signed test report (RPT.04, glossary: verification code): a short hash of what was signed (who signed
/// and their credentials, when, the test date, the report version, the overall result, the notes and every result's test, status and value). A printed report shows it under its QR code;
/// scanning the QR code into the search box (Ctrl+K) works the code out again from the stored session and says whether they match.
/// An unsigned test session has no code. Pure.
/// </summary>
public static class ReportVerification
{
    /// <summary>"7F3A-91C2-0B5D" for a signed test session; null when it is not signed.</summary>
    public static string? Code(TestSession session)
    {
        if (!session.IsSigned) return null;
        var text = new StringBuilder();
        text.Append(session.SignedBy?.Trim()).Append('|')
            .Append((session.SignedDate is { } signed ? DateTime.SpecifyKind(signed, DateTimeKind.Utc) : (DateTime?)null)?.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture)).Append('|')
            .Append(session.TestDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)).Append('|')
            .Append(session.Version.ToString(CultureInfo.InvariantCulture)).Append('|')
            .Append(session.SignedCredentials?.Trim()).Append('|')
            .Append(session.OverallResult?.Trim()).Append('|')
            .Append(session.Notes?.Trim());
        foreach (var r in session.Results.OrderBy(r => r.TestId, StringComparer.Ordinal))
            text.Append('|').Append(r.TestId).Append(':').Append(r.Status).Append(':')
                .Append(r.ResultValue?.ToString("R", CultureInfo.InvariantCulture));
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString()));
        var hex = Convert.ToHexString(hash, 0, 6);
        return $"{hex[..4]}-{hex[4..8]}-{hex[8..12]}";
    }

    /// <summary>True when the code (any letter case, spaces ignored) is the session's code.</summary>
    public static bool Matches(TestSession session, string? code) =>
        Code(session) is { } expected && string.Equals(expected, code?.Trim().Replace(" ", ""), StringComparison.OrdinalIgnoreCase);
}
