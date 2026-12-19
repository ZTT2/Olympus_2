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
/// A signed test session as it is in the database, with the one account that signed it and saved its version. Only <see cref="Read"/>
/// makes one, so a certificate never signs readings that are only on the screen (Q88).
/// </summary>
internal sealed class StoredReport
{
    private readonly string? _account;

    private StoredReport(TestSession session, string? account) => (Session, _account) = (session, account);

    public TestSession Session { get; }

    /// <summary>The stored test with this ID when it is signed, else null.</summary>
    public static StoredReport? Read(int? id)
    {
        if (id is not { } key || TestManager.GetSession(key) is not { IsSigned: true, IsImported: false } session) return null;
        // The account comes from the audit trail: two people may have the same name.
        var entries = AuditTrail.For("TestSession", key.ToString(CultureInfo.InvariantCulture));
        var number = session.Version.ToString(CultureInfo.InvariantCulture);
        var signed = entries.Where(e => e.Action == AuditTrail.Signed).ToList();
        var amended = entries.Where(e => e is { Action: AuditTrail.Amended, Field: "Version" } && e.NewValue == number).ToList();
        // An entry that has not come with the sync yet: nobody is known to have signed, or to have made this version.
        if (signed.Count == 0 || (session.Version > 1 && amended.Count == 0)) return new StoredReport(session, null);
        // Two computers may have signed or amended before they synced. The entries are in the order they arrived here, not of time,
        // so more than one account means that nobody is known.
        var accounts = signed.Concat(amended).Select(e => e.UserName?.Trim() ?? string.Empty).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        return new StoredReport(session, accounts.Count == 1 ? accounts[0] : null);
    }

    /// <summary>The stored session in place of <paramref name="given"/> when that is signed; a draft stays as it is given.</summary>
    public static (TestSession Session, StoredReport? Stored) InPlaceOf(TestSession given) =>
        Read(given.Id) is { } stored ? (stored.Session, stored) : (given, null);

    /// <summary>True when <paramref name="user"/> signed the test, also made its last amendment, and is the person the report names as its signer.</summary>
    public bool IsBy(User user) => Session.IsComplete
                                   && !string.IsNullOrWhiteSpace(user.Username) && string.Equals(_account, user.Username.Trim(), StringComparison.OrdinalIgnoreCase)
                                   && !string.IsNullOrWhiteSpace(user.DisplayName) && string.Equals(Session.SignedBy?.Trim(), user.DisplayName.Trim(), StringComparison.Ordinal);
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

    /// <summary>Tests: the time-stamp authority in place of the one Administration names (B4.14); null means no timestamp.</summary>
    internal static Func<ITimestampAuthority?> Authority { get; set; } = TimestampSettings.Current;

    /// <summary>The timestamp outcome of the last report signed on this computer (B4.14); shown in Administration › Security.</summary>
    public static TimestampOutcome LastTimestamp { get; private set; } = TimestampOutcome.Off;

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
            else
            {
                var (signed, stamp) = await PdfCertificateSignature.SignAsync(render(true, null), certificate, "Signed test report", Authority());
                LastTimestamp = stamp;
                if (stamp.State == TimestampState.Stamped) _ = TimestampQueue.StampPendingAsync();   // the authority answered: the files waiting for it may be stamped now
                return signed;
            }
        }
        catch (Exception e) when (e is not OutOfMemoryException and not OperationCanceledException)   // PDFsharp throws a plain Exception
        {
            LogService.Warn("A report was made without its certificate signature", e);
            note = "the certificate could not sign";
        }

        return render(false, $"No certificate signature: {note}.");
    }
}
