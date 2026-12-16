using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Audit;
using Olympus_2.Models.Testing;

namespace Olympus_2.Services.Reporting;

/// <summary>
/// A signed test session as it is in the database, with the account that signed it and the one that saved its version. Only <see cref="Read"/>
/// makes one, so a certificate never signs readings that are only on the screen (Q88).
/// </summary>
internal sealed class StoredReport
{
    private readonly string? _signedBy;
    private readonly string? _versionBy;

    private StoredReport(TestSession session, string? signedBy, string? versionBy) => (Session, _signedBy, _versionBy) = (session, signedBy, versionBy);

    public TestSession Session { get; }

    /// <summary>The stored test with this ID when it is signed, else null.</summary>
    public static StoredReport? Read(int? id)
    {
        if (id is not { } key || TestManager.GetSession(key) is not { IsSigned: true, IsImported: false } session) return null;
        // Newest first. The accounts come from the audit trail: two people may have the same name.
        var entries = AuditTrail.For("TestSession", key.ToString(CultureInfo.InvariantCulture));
        var signed = entries.FirstOrDefault(e => e.Action == AuditTrail.Signed);
        var version = entries.FirstOrDefault(e => e.Action == AuditTrail.Signed || e is { Action: AuditTrail.Amended, Field: "Version" });
        // An amendment whose entry has not come with the sync yet: nobody is known to have made this version.
        var known = version?.Action == AuditTrail.Signed ? session.Version <= 1 : version?.NewValue == session.Version.ToString(CultureInfo.InvariantCulture);
        return new StoredReport(session, signed?.UserName, known ? version?.UserName : null);
    }

    /// <summary>The stored session in place of <paramref name="given"/> when that is signed; a draft stays as it is given.</summary>
    public static (TestSession Session, StoredReport? Stored) InPlaceOf(TestSession given) =>
        Read(given.Id) is { } stored ? (stored.Session, stored) : (given, null);

    /// <summary>True when <paramref name="user"/> signed the test and also made its last amendment.</summary>
    public bool IsBy(User user) => Session.IsComplete && Same(_signedBy, user) && Same(_versionBy, user);

    private static bool Same(string? name, User user) => !string.IsNullOrWhiteSpace(user.Username) && string.Equals(name, user.Username, StringComparison.OrdinalIgnoreCase);
}

/// <summary>
/// The certificate signature of test reports (Q88). A report gets it when the signed-in account signed all of its tests and has a
/// certificate on this computer, so nobody's certificate goes on another person's report. A certificate that can't sign never stops a
/// report: the PDF is made as before and says that it has no certificate signature.
/// </summary>
public static class ReportSigning
{
    /// <summary>Tests: the store in place of this computer's.</summary>
    internal static Func<string?, SigningCertificates?> Store { get; set; } = SigningCertificates.For;

    /// <summary>
    /// Renders the report and signs it last. <paramref name="render"/> gets true for a plain PDF (no PDF/A claim) and the line for the signature
    /// block. <paramref name="reports"/> are the stored tests it is rendered from; one that is null (a draft) means no certificate.
    /// </summary>
    internal static async Task<byte[]> RenderAsync(IReadOnlyList<StoredReport?> reports, User? user, DateTime now, Func<bool, string?, byte[]> render)
    {
        if (user is null || reports.Count == 0 || !reports.All(r => r?.IsBy(user) == true)) return render(false, null);
        string note;
        try
        {
            if (Store(user.Username) is not { Exists: true } store) return render(false, null);
            using var certificate = store.Open();
            if (certificate is null) note = "the certificate could not be read on this computer";
            else if (now < certificate.Certificate.NotBefore) note = $"the certificate starts on {certificate.Certificate.NotBefore.ToIsoDay()}";
            else if (now > certificate.Certificate.NotAfter) note = $"the certificate ended on {certificate.Certificate.NotAfter.ToIsoDay()}";
            else return await PdfCertificateSignature.SignAsync(render(true, null), certificate, "Signed test report");
        }
        catch (Exception e) when (e is not OutOfMemoryException and not OperationCanceledException)   // PDFsharp throws a plain Exception
        {
            LogService.Warn("A report was made without its certificate signature", e);
            note = "the certificate could not sign";
        }

        return render(false, $"No certificate signature: {note}.");
    }
}
