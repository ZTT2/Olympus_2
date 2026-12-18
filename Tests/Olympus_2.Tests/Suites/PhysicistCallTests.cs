using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites.Formulas;
using Olympus_2.Tests.Infrastructure;
using TestResult = Olympus_2.Models.Testing.TestResult;
using static Olympus_2.Tests.TestSupport.TestUsers;

namespace Olympus_2.Tests.Suites;

/// <summary>The physicist's call: when the authority verdicts ask for it, how it is stored, and how it holds up signing.</summary>
public sealed class PhysicistCallTests
{
    private static AuthorityVerdict Verdict(string verdict, bool regulatory = true) =>
        new("Texas", "US-TX", "25 TAC 289.227", null, null, 90, false, false, regulatory, verdict);

    private static TestResult Result(string name, params AuthorityVerdict[] verdicts) =>
        new() { TestId = name, TestName = name, Status = TestStatus.Pass, ResultValue = 80, Verdicts = verdicts.ToList() };

    [Fact]
    public void A_call_is_needed_for_an_unmet_or_marginal_verdict_or_only_advisory_limits()
    {
        var results = new[]
        {
            Result("Met", Verdict(AuthorityVerdict.Meets)),
            Result("Close", Verdict(AuthorityVerdict.Marginal)),
            Result("Advisory only", Verdict(AuthorityVerdict.Meets, regulatory: false)),
            Result("Unmet advice", Verdict(AuthorityVerdict.Meets), Verdict(AuthorityVerdict.DoesNotMeet, regulatory: false)),
            Result("No limits")
        };
        Assert.Equal(new[] { "Close", "Advisory only", "Unmet advice" }, PhysicistCall.TestsNeedingCall(results));
    }

    [Fact]
    public void A_call_round_trips_and_a_restriction_needs_a_note()
    {
        var call = new PhysicistCall(PhysicistCall.UseWithRestrictions, "No paediatric work");
        Assert.Equal(call, PhysicistCall.FromJson(call.ToJson()));
        Assert.Equal("Use with restrictions: No paediatric work", call.Text);
        Assert.True(new PhysicistCall(PhysicistCall.RemoveFromService, " ").NeedsNote);
        Assert.False(new PhysicistCall(PhysicistCall.SafeToUse, null).NeedsNote);
        Assert.Null(PhysicistCall.FromJson("{\"call\":\"Probably fine\"}"));
        Assert.Null(PhysicistCall.FromJson("nope"));
    }

    [Fact]
    public void The_call_is_stored_with_the_session_and_holds_up_signing_until_made()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        db.SkipAdminPasswordChange();
        SignInAsAdmin();
        var session = new TestSession { UnitId = 1, UnitType = "CT", ProtocolName = "Call", Status = TestSession.Draft, TestDate = new DateTime(2026, 12, 1) };
        session.Results.Add(Result("kVp accuracy", Verdict(AuthorityVerdict.Marginal)));
        TestManager.SaveSession(session);

        var loaded = TestManager.GetSession(session.Id!.Value)!;
        Assert.Equal(AuthorityVerdict.Marginal, Assert.Single(Assert.Single(loaded.Results).Verdicts).Verdict);
        Assert.Contains("kVp accuracy needs your call", TestManager.CallBlocker(loaded));

        loaded.PhysicistCall = new PhysicistCall(PhysicistCall.UseWithRestrictions, null);
        Assert.Contains("Add a note", TestManager.CallBlocker(loaded));

        loaded.PhysicistCall = new PhysicistCall(PhysicistCall.SafeToUse, "Within the state limit; ACR advice noted");
        TestManager.SaveSession(loaded);
        var again = TestManager.GetSession(session.Id!.Value)!;
        Assert.Equal(PhysicistCall.SafeToUse, again.PhysicistCall!.Call);
        Assert.Null(TestManager.CallBlocker(again));
    }
}
