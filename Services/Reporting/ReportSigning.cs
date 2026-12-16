using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;

namespace Olympus_2.Services.Reporting;

/// <summary>
/// The certificate signature of test reports (Q88). A report gets it when the signed-in account signed all of its tests and has a
/// certificate on this computer, so nobody's certificate goes on another person's report. A certificate that can't sign never stops a
/// report: the PDF is made as before and says that it has no certificate signature.
/// </summary>
public static class ReportSigning
{
    /// <summary>Tests: the store in place of this computer's.</summary>
    internal static Func<string?, SigningCertificates?> Store { get; set; } = SigningCertificates.For;

    /// <summary>Renders the report and signs it last. <paramref name="render"/> gets true for a plain PDF (no PDF/A claim) and the line for the signature block.</summary>
    internal static async Task<byte[]> RenderAsync(IEnumerable<TestSession> sessions, User? user, DateTime now, Func<bool, string?, byte[]> render)
    {
        if (user is null || !sessions.All(s => IsSignedBy(s, user)) || Store(user.Username) is not { } store || !store.Exists) return render(false, null);
        string note;
        try
        {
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

    private static bool IsSignedBy(TestSession session, User user) =>
        session is { IsSigned: true, IsComplete: true } && user.DisplayName.NullIfBlank() is { } name && string.Equals(session.SignedBy?.Trim(), name.Trim(), StringComparison.Ordinal);
}
