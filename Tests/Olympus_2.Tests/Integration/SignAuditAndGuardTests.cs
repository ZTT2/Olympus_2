using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Audit;
using Olympus_2.Models.Testing;
using Olympus_2.Tests.Infrastructure;

namespace Olympus_2.Tests.Integration;

/// <summary>
/// <see cref="TestManager.Sign"/>: the "Signed" audit row, the Client refusal and the blank-input checks
/// (OLY-78 audit H2).
/// </summary>
public class SignAuditAndGuardTests
{
    private static TestSession CompleteSession(TestDatabase db)
    {
        var (_, unit) = db.AddSiteAndUnit();
        return TestingTestData.CompleteSession(unit, new DateTime(2026, 3, 1));
    }

    private static List<AuditEntry> SignedRows(int sessionId) =>
        AuditTrail.For("TestSession", sessionId.ToString()).Where(e => e.Action == AuditTrail.Signed).ToList();

    [Fact]
    public void Signing_records_one_Signed_audit_row_with_the_trimmed_name_and_credentials()
    {
        using var db = TestDatabase.Create();
        var session = CompleteSession(db);
        GlobalConfig.currentUser = new User { UserId = 7, Username = "dr.test", FirstName = "Dana", AccessLevel = AccessLevels.Physicist };
        try
        {
            TestManager.Sign(session.Id!.Value, "  Dr Test ", " DABR  ", new DateTime(2026, 3, 4, 12, 0, 0, DateTimeKind.Utc));
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }

        var row = Assert.Single(SignedRows(session.Id.Value));
        Assert.Equal("dr.test", row.UserName);
        Assert.Equal("TestSession", row.Entity);
        Assert.Equal("Dr Test, DABR", row.NewValue);
        Assert.Null(row.Field);
        Assert.Null(row.OldValue);

        var signed = TestManager.GetSession(session.Id.Value)!;
        Assert.True(signed.IsSigned);
        Assert.Equal("Dr Test", signed.SignedBy);
        Assert.Equal("DABR", signed.SignedCredentials);
        Assert.Equal(new DateTime(2026, 3, 4), signed.SignedDate!.Value.Date);
    }

    [Fact]
    public void A_second_signature_is_refused_and_adds_no_audit_row()
    {
        using var db = TestDatabase.Create();
        var session = CompleteSession(db);
        TestManager.Sign(session.Id!.Value, "Dr Test", "DABR");

        Assert.Throws<InvalidOperationException>(() => TestManager.Sign(session.Id.Value, "Dr Other", "ABR"));

        Assert.Single(SignedRows(session.Id.Value));
        Assert.Equal("Dr Test", TestManager.GetSession(session.Id.Value)!.SignedBy);
    }

    [Fact]
    public void A_client_cannot_sign_and_nothing_is_recorded()
    {
        using var db = TestDatabase.Create();
        var session = CompleteSession(db);

        GlobalConfig.currentUser = new User { UserId = 99, Username = "client.sign", FirstName = "Clara", AccessLevel = AccessLevels.Client };
        try
        {
            Assert.Throws<UnauthorizedAccessException>(() => TestManager.Sign(session.Id!.Value, "Dr Test", "DABR"));
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }

        Assert.False(TestManager.GetSession(session.Id!.Value)!.IsSigned);
        Assert.Empty(SignedRows(session.Id.Value));
    }

    [Theory]
    [InlineData("", "DABR", "signedBy")]
    [InlineData("   ", "DABR", "signedBy")]
    [InlineData("Dr Test", "", "credentials")]
    [InlineData("Dr Test", "   ", "credentials")]
    public void A_blank_name_or_blank_credentials_is_refused_and_the_test_stays_unsigned(string name, string credentials, string parameter)
    {
        using var db = TestDatabase.Create();
        var session = CompleteSession(db);

        var error = Assert.Throws<ArgumentException>(() => TestManager.Sign(session.Id!.Value, name, credentials));

        Assert.Equal(parameter, error.ParamName);
        Assert.False(TestManager.GetSession(session.Id.Value)!.IsSigned);
        Assert.Empty(SignedRows(session.Id.Value));
    }

    [Fact]
    public void Signing_a_test_that_does_not_exist_is_refused()
    {
        using var db = TestDatabase.Create();

        Assert.Throws<InvalidOperationException>(() => TestManager.Sign(12345, "Dr Test", "DABR"));
        Assert.Empty(SignedRows(12345));
    }
}
