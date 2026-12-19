using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.RegularExpressions;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Audit;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.Services.Reporting;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.TestSupport;
using Olympus_2.ViewModels;
using Xunit;

namespace Olympus_2.Tests.Reporting;

/// <summary>The certificate signature of a report's PDF (Q88), with throwaway certificates made in memory.</summary>
public partial class CertificateSignatureTests
{
    private const string Password = "pfx-pass-1";

    internal static byte[] Pfx(string name = "Dana Reyes", DateTimeOffset? from = null, DateTimeOffset? to = null, X509KeyUsageFlags usage = X509KeyUsageFlags.DigitalSignature, bool ec = false, int bits = 2048)
    {
        var start = from ?? DateTimeOffset.Now.AddDays(-1);
        var end = to ?? DateTimeOffset.Now.AddYears(1);
        using var rsa = ec ? null : RSA.Create(bits);
        using var ecdsa = ec ? ECDsa.Create(ECCurve.NamedCurves.nistP256) : null;
        var request = ecdsa is not null ? new CertificateRequest($"CN={name}", ecdsa, HashAlgorithmName.SHA256)
            : new CertificateRequest($"CN={name}", rsa!, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        request.CertificateExtensions.Add(new X509KeyUsageExtension(usage, critical: true));
        using var certificate = request.CreateSelfSigned(start, end);
        return certificate.Export(X509ContentType.Pfx, Password);
    }

    internal static string PasswordForTests => Password;
    internal static SigningCertificates NewStore() => Store();
    internal static byte[] PdfForTests() => Pdf();

    private static SigningCertificates Store(string user = "Admin", InMemorySecrets? secrets = null) => new("test", secrets ?? new InMemorySecrets(), user);

    private static byte[] Pdf()
    {
        TestReportService.Configure();
        return QuestPDF.Fluent.GenerateExtensions.GeneratePdf(QuestPDF.Fluent.Document.Create(c => QuestPDF.Fluent.PageExtensions.Page(c, p => QuestPDF.Fluent.TextExtensions.Text(p.Content(), "Report"))));
    }

    [GeneratedRegex(@"/ByteRange\s*\[\s*(\d+)\s+(\d+)\s+(\d+)\s+(\d+)\s*\]")]
    private static partial Regex ByteRange();

    /// <summary>The signed bytes and the CMS of the PDF, read as a PDF reader does.</summary>
    private static (byte[] Content, SignedCms Cms) Read(byte[] pdf)
    {
        var range = ByteRange().Match(Encoding.Latin1.GetString(pdf));
        Assert.True(range.Success);
        var n = range.Groups.Values.Skip(1).Select(g => int.Parse(g.Value)).ToArray();
        Assert.Equal((0, pdf.Length), (n[0], n[2] + n[3]));   // the whole file but the signature itself
        byte[] content = [.. pdf[..n[1]], .. pdf[n[2]..]];
        var hex = Encoding.ASCII.GetString(pdf, n[1], n[2] - n[1]).Trim('<', '>', ' ');
        var padded = Convert.FromHexString(hex);
        var reader = new System.Formats.Asn1.AsnReader(padded, System.Formats.Asn1.AsnEncodingRules.BER);
        var cms = new SignedCms(new ContentInfo(content), detached: true);
        cms.Decode(reader.PeekEncodedValue().ToArray());
        return (content, cms);
    }

    [Fact]
    public async Task A_signed_report_is_stamped_by_the_authority_that_is_set_and_stays_signed_when_it_is_offline()
    {
        using var seed = new ClientSiteSeed();
        var id = seed.Session(seed.Ct, DateTime.Today.AddDays(-5), physicist: seed.Admin.DisplayName!);
        Entry(id, AuditTrail.Signed, "Admin");
        var session = TestManager.GetSession(id)!;
        var site = EquipmentManager.GetSite(seed.Site)!;
        var secrets = new InMemorySecrets();
        var (store0, authority0) = (ReportSigning.Store, ReportSigning.Authority);
        var tsa = new FakeTimestampAuthority();
        Task<byte[]> Make() => TestReportService.GeneratePdfAsync(site, seed.Ct, session, new RenderOptions(ClientCopy: true), CancellationToken.None);
        try
        {
            ReportSigning.Store = user => new SigningCertificates("test", secrets, user!);
            ReportSigning.Store(seed.Admin.Username)!.Save(Pfx(), Password, DateTime.Now);
            ReportSigning.Authority = () => null;   // no address set: off
            Assert.Equal(TimestampState.Pending, PdfTimestamp.StateOf(await Make()).State);   // signed, no token
            Assert.Equal(TimestampState.Off, ReportSigning.LastTimestamp.State);

            ReportSigning.Authority = () => tsa;
            var stamped = await Make();
            Assert.Equal(TimestampState.Stamped, PdfTimestamp.StateOf(stamped).State);
            Assert.Equal(TimestampState.Stamped, ReportSigning.LastTimestamp.State);
            Read(stamped).Cms.CheckSignature(verifySignatureOnly: true);

            tsa.Offline = true;
            var offline = await Make();
            Assert.True(PdfCertificateSignature.IsIn(offline));
            Assert.Equal(TimestampState.Pending, ReportSigning.LastTimestamp.State);
            Read(offline).Cms.CheckSignature(verifySignatureOnly: true);
        }
        finally
        {
            (ReportSigning.Store, ReportSigning.Authority) = (store0, authority0);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task The_signature_covers_the_whole_file_and_one_changed_byte_breaks_it(bool ec)
    {
        var store = Store();
        store.Save(Pfx(ec: ec), Password, DateTime.Now);
        using var open = store.Open()!;
        var signed = await PdfCertificateSignature.SignAsync(Pdf(), open, "Signed test report");
        Assert.True(PdfCertificateSignature.IsIn(signed));
        var (content, cms) = Read(signed);
        cms.CheckSignature(verifySignatureOnly: true);
        var signer = Assert.Single(cms.SignerInfos.Cast<SignerInfo>());
        Assert.Equal("2.16.840.1.101.3.4.2.1", signer.DigestAlgorithm.Value);
        Assert.Equal("CN=Dana Reyes", signer.Certificate!.Subject);
        Assert.Contains(signer.SignedAttributes.Cast<CryptographicAttributeObject>(), a => a.Oid.Value == PdfCertificateSignature.SigningCertificateV2);

        content[content.Length / 2] ^= 1;
        var changed = new SignedCms(new ContentInfo(content), detached: true);
        changed.Decode(cms.Encode());
        Assert.Throws<CryptographicException>(() => changed.CheckSignature(verifySignatureOnly: true));
    }

    [Fact]
    public void A_wrong_file_is_refused_with_a_plain_reason_and_nothing_is_kept()
    {
        var store = Store();
        string Refused(byte[] file, string? password = Password)
        {
            var message = Assert.Throws<InvalidOperationException>(() => store.Save(file, password, DateTime.Now)).Message;
            Assert.DoesNotContain(Password, message);
            Assert.False(store.Exists);
            return message;
        }

        Assert.Contains("Check the password", Refused(Pfx(), "wrong"));
        Assert.Contains("Check the password", Refused([1, 2, 3]));
        Assert.Contains("ended on", Refused(Pfx(from: DateTimeOffset.Now.AddYears(-2), to: DateTimeOffset.Now.AddDays(-1))));
        Assert.Contains("key usage", Refused(Pfx(usage: X509KeyUsageFlags.KeyEncipherment)));
        Assert.Contains("2048", Refused(Pfx(bits: 1024)));
        using var withKey = X509CertificateLoader.LoadPkcs12(Pfx(), Password);
        using var bare = X509CertificateLoader.LoadCertificate(withKey.RawData);
        Assert.Contains("no private key", Refused(bare.Export(X509ContentType.Pfx, Password)!));
    }

    [Fact]
    public void The_certificate_is_kept_for_one_account_without_the_password_of_the_file()
    {
        var secrets = new InMemorySecrets();
        var mine = Store("Admin", secrets);
        var info = mine.Save(Pfx(from: DateTimeOffset.Now.AddDays(-60), to: DateTimeOffset.Now.AddDays(20)), Password, DateTime.Now);
        Assert.Equal(("Dana Reyes", "Dana Reyes"), (info.Subject, info.Issuer));
        Assert.Contains("in 20 days", info.Warning(info.Ends.Date.AddDays(-20)));
        Assert.Null(info.Warning(info.Ends.Date.AddDays(-31)));
        Assert.Contains("ended on", info.Warning(info.Ends.AddDays(1)));
        Assert.False(Store("Pat", secrets).Exists);
        Assert.Equal(info, mine.Info());
        var name = $"signing-certificate-test-{Convert.ToHexStringLower(SHA256.HashData("ADMIN"u8))[..24]}";
        Assert.DoesNotContain(Password, Encoding.UTF8.GetString(secrets.Read(name)!));
        mine.Remove();
        Assert.Null(mine.Info());
    }

    private static string Text(byte[] pdf) => string.Join("\n", PdfText.PageTexts(pdf));

    [Fact]
    public async Task The_signers_report_is_signed_last_and_every_failure_still_gives_a_report()
    {
        using var seed = new ClientSiteSeed();
        var id = seed.Session(seed.Ct, DateTime.Today.AddDays(-5), physicist: seed.Admin.DisplayName!);
        Entry(id, AuditTrail.Signed, "Admin");
        var session = TestManager.GetSession(id)!;
        var site = EquipmentManager.GetSite(seed.Site)!;
        var secrets = new InMemorySecrets();
        var before = ReportSigning.Store;
        Task<byte[]> Make() => TestReportService.GeneratePdfAsync(site, seed.Ct, session, new RenderOptions(ClientCopy: true), CancellationToken.None);
        try
        {
            ReportSigning.Store = user => new SigningCertificates("test", secrets, user!);
            var plain = await Make();   // no certificate: as before
            Assert.False(PdfCertificateSignature.IsIn(plain));
            Assert.DoesNotContain("certificate", Text(plain));

            var store = ReportSigning.Store(seed.Admin.Username)!;
            store.Save(Pfx(), Password, DateTime.Now);
            var signed = await Make();
            Read(signed).Cms.CheckSignature(verifySignatureOnly: true);
            Assert.Equal(Text(plain), Text(signed));   // the signature changes nothing that is printed

            // A lock changes the file, so the locked copy carries no signature instead of a broken one.
            Assert.False(PdfCertificateSignature.IsIn(PdfCertificateSignature.Without(signed)));
            Assert.Equal(Text(plain), Text(PdfCertificateSignature.Without(signed)));
            Assert.False(PdfCertificateSignature.IsIn(PdfPassword.Protect(signed, "lock-1234")));

            // Values that are only on the screen are never in a signed report: it is made from the stored test.
            session.Notes = "Changed on the screen only";
            var again = await Make();
            Assert.True(PdfCertificateSignature.IsIn(again));
            Assert.Equal(Text(plain), Text(again));

            store.Remove();
            store.Save(Pfx(to: DateTimeOffset.Now.AddDays(2)), Password, DateTime.Now);
            var late = await ReportSigning.RenderAsync([StoredReport.Read(id)], seed.Admin, DateTime.Now.AddDays(3), (plainPdf, note) => Encoding.UTF8.GetBytes($"{plainPdf}|{note}"));
            Assert.StartsWith("False|No certificate signature: the certificate ended on", Encoding.UTF8.GetString(late));

            secrets.Write($"signing-certificate-test-{Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(seed.Admin.Username!.ToUpperInvariant())))[..24]}", "damaged"u8.ToArray());
            var without = await Make();
            Assert.False(PdfCertificateSignature.IsIn(without));
            Assert.Contains("No certificate signature", Text(without));

            ReportSigning.Store = user => new SigningCertificates("test", new UnreadableSecrets(refuses: false), user!);
            Assert.Contains("No certificate signature: the certificate could not be read", Text(await Make()));
            ReportSigning.Store = user => new SigningCertificates("test", new UnreadableSecrets(refuses: true), user!);
            Assert.Contains("No certificate signature: the certificate could not sign", Text(await Make()));
        }
        finally
        {
            ReportSigning.Store = before;
        }
    }

    /// <summary>A secret that is there and can't be read (another Windows account's), or a store that refuses even to look (a locked keychain).</summary>
    private sealed class UnreadableSecrets(bool refuses) : IDeviceSecrets
    {
        public string Kind => "Unreadable";
        public bool Has(string name) => refuses ? throw new InvalidOperationException("The store refused.") : true;
        public byte[]? Read(string name) => null;
        public void Write(string name, byte[] value) { }
        public void Delete(string name) { }
    }

    [Fact]
    public void A_windows_secret_that_can_not_be_read_is_still_there()
    {
        if (!OperatingSystem.IsWindows()) return;
        var folder = Path.Combine(TestEnvironment.Root, Guid.NewGuid().ToString("N"));
        IDeviceSecrets secrets = new DpapiSecrets(folder);
        Assert.False(secrets.Has("one"));
        secrets.Write("one", [1, 2, 3]);
        Assert.True(secrets.Has("one"));
        File.WriteAllBytes(Directory.GetFiles(Path.Combine(folder, "Secrets")).Single(), [9, 9, 9]);   // as from another account
        Assert.Null(secrets.Read("one"));
        Assert.True(secrets.Has("one"));
    }

    private static void Entry(int session, string action, string user, string? field = null, string? value = null)
    {
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        AuditTrail.Record(transaction, "TestSession", session.ToString(), action, field, null, value, user: user);
        transaction.Commit();
    }

    [Fact]
    public void The_accounts_of_the_audit_trail_decide_whose_report_it_is_and_not_the_printed_name()
    {
        using var seed = new ClientSiteSeed();
        bool Mine(int id) => StoredReport.Read(id)!.IsBy(seed.Admin);
        int Signed() => seed.Session(seed.Ct, DateTime.Today.AddDays(-5), physicist: seed.Admin.DisplayName!);
        void Version(int id, int version) => Db.Execute("UPDATE TestSessions SET Version = $v WHERE ID = $i", ("$v", version), ("$i", id));

        var unknown = Signed();
        Assert.False(Mine(unknown));   // the right name, but no entry says who signed
        var namesake = Signed();
        Entry(namesake, AuditTrail.Signed, "dana2");   // another account with the same name
        Assert.False(Mine(namesake));

        var own = Signed();
        Entry(own, AuditTrail.Signed, "Admin");
        Assert.True(Mine(own));
        Version(own, 2);
        Assert.False(Mine(own));   // the amendment's entry has not arrived: its account is not known
        Entry(own, AuditTrail.Amended, "Admin", "Version", "2");
        Entry(own, AuditTrail.Amended, "Admin", "Reason", "Typo");
        Assert.True(Mine(own));
        Version(own, 3);
        Entry(own, AuditTrail.Amended, "pat", "Version", "3");
        Assert.False(Mine(own));   // another person's readings

        Assert.Null(StoredReport.Read(seed.Session(seed.Ct, DateTime.Today, signed: false)));
        Assert.Null(StoredReport.Read(null));
        Assert.Null(StoredReport.Read(987654));
    }

    [Fact]
    public void A_test_I_signed_in_another_name_gets_no_certificate()
    {
        using var seed = new ClientSiteSeed();
        var other = seed.Session(seed.Ct, DateTime.Today.AddDays(-5), physicist: "Dr Somebody Else");
        Entry(other, AuditTrail.Signed, "Admin");
        Assert.False(StoredReport.Read(other)!.IsBy(seed.Admin));   // my account, but the report names another person
        Db.Execute("UPDATE TestSessions SET SignedBy = $n WHERE ID = $i", ("$n", seed.Admin.DisplayName), ("$i", other));
        Assert.True(StoredReport.Read(other)!.IsBy(seed.Admin));
    }

    /// <summary>Entries from two computers are in the order they arrived, not of time, so the newest one proves nothing.</summary>
    [Theory]
    [InlineData("Admin", "pat")]
    [InlineData("pat", "Admin")]
    public void Two_accounts_that_signed_or_amended_the_same_version_mean_no_certificate(string first, string second)
    {
        using var seed = new ClientSiteSeed();
        bool Mine(int id) => StoredReport.Read(id)!.IsBy(seed.Admin);
        int Signed() => seed.Session(seed.Ct, DateTime.Today.AddDays(-5), physicist: seed.Admin.DisplayName!);

        var signed = Signed();
        Entry(signed, AuditTrail.Signed, first);
        Entry(signed, AuditTrail.Signed, second);
        Assert.False(Mine(signed));

        var amended = Signed();
        Entry(amended, AuditTrail.Signed, "Admin");
        Db.Execute("UPDATE TestSessions SET Version = 2 WHERE ID = $i", ("$i", amended));
        Entry(amended, AuditTrail.Amended, first, "Version", "2");
        Entry(amended, AuditTrail.Amended, second, "Version", "2");
        Assert.False(Mine(amended));

        Db.Execute("UPDATE TestSessions SET Version = 3 WHERE ID = $i", ("$i", amended));
        Entry(amended, AuditTrail.Amended, "Admin", "Version", "3");
        Assert.True(Mine(amended));   // only the accounts of the stored version count
    }

    [Fact]
    public void The_settings_use_the_password_once_and_show_the_end()
    {
        var store = Store();
        var settings = new SigningCertificateViewModel(store);
        Assert.Equal((false, "Choose Certificate…"), (settings.HasCertificate, settings.ChooseText));
        settings.Use("me.pfx", Pfx(to: DateTimeOffset.Now.AddDays(10)));
        settings.Password = "wrong";
        settings.SaveCommand.Execute(null);
        Assert.Contains("Check the password", settings.Message);
        Assert.Null(settings.Password);
        Assert.True(settings.HasFile);
        settings.Password = Password;
        settings.SaveCommand.Execute(null);
        Assert.Null(settings.Message);
        Assert.Equal(("For: Dana Reyes", false), (settings.SubjectText, settings.HasFile));
        Assert.Contains("ends on", settings.WarningText);
        settings.RemoveCommand.Execute(null);
        Assert.False(settings.HasCertificate);
    }
}
