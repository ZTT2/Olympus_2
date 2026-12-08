using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Audit;
using Olympus_2.Models.Testing;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using ShadUI;

namespace Olympus_2.Tests.Integration;

/// <summary>Compare Versions of an amended signed test: the amendment diff read back from what TestManager writes to the audit trail.</summary>
public class AmendmentDiffAuditTests
{
    /// <summary>A signed test amended once: the first result's status and first reading, and the test notes, changed.</summary>
    private static (TestSession Session, string TestId, string Key) SignedAndAmended()
    {
        var site = TestingTestData.AddSite("Amend Site");
        var unit = TestingTestData.AddUnit(site, Modalities.XRayRoom, "Siemens", "Ysio", "AMD-1", null);
        var session = TestingTestData.CompleteSession(unit, new DateTime(2026, 3, 5));
        TestManager.Sign(session.Id!.Value, "Dr Test", "DABR", new DateTime(2026, 3, 5, 12, 0, 0, DateTimeKind.Utc));

        var amend = TestManager.GetSession(session.Id!.Value)!;
        var result = amend.Results.First(r => r.Inputs.Count > 0);
        var key = result.Inputs.Keys.First();
        result.Inputs[key] = "999";
        result.Status = TestStatus.Fail;
        amend.Notes = "Reading re-entered";
        amend.AmendmentReason = "Transcription error";
        TestManager.SaveSession(amend);
        return (TestManager.GetSession(session.Id!.Value)!, result.TestId, key);
    }

    [Fact]
    public void An_amendment_saved_by_TestManager_is_rebuilt_from_the_audit_trail()
    {
        using var db = TestDatabase.Create();
        var (session, testId, key) = SignedAndAmended();
        var id = session.Id!.Value;

        var entries = AuditTrail.ForTestSession(id);
        Assert.All(entries, e => Assert.True(e.EntityId == id.ToString() || e.EntityId.StartsWith(id + "/", StringComparison.Ordinal)));
        var amendment = Assert.Single(AmendmentDiff.Amendments(entries));
        Assert.Equal((1, 2, "Transcription error"), (amendment.FromVersion, amendment.ToVersion, amendment.Reason));

        var changes = AmendmentDiff.Between(entries, 1, session.Version, session.Results.Select(r => (r.TestId, r.TestName)).ToList());
        Assert.Contains(changes, c => c.IsSessionField && c.Item == "Test notes" && c.After == "Reading re-entered");
        Assert.Contains(changes, c => c.TestId == testId && c.Item == AmendmentDiff.StatusItem && c.Before == TestStatus.Pass && c.After == TestStatus.Fail);
        Assert.Contains(changes, c => c.TestId == testId && c.Item == AmendmentDiff.ReadingLabel(key) && c.After == "999");
        Assert.Equal(0, AuditTrail.UnlinkedResultChanges(id));
    }

    [AvaloniaFact]
    public void Compare_Versions_opens_on_the_signed_version_against_the_current_one()
    {
        using var db = TestDatabase.Create();
        var (session, _, _) = SignedAndAmended();

        var vm = new AmendmentDiffViewModel(new DialogManager(), session);

        Assert.Equal(new[] { 1, 2 }, vm.Versions.Select(v => v.Version));
        Assert.StartsWith("Version 1 · signed 2026-03-05 by Dr Test", vm.Versions[0].Label);
        Assert.Equal((1, 2), (vm.FromVersion!.Version, vm.ToVersion!.Version));
        Assert.True(vm.HasChanges);
        Assert.Equal("Test session", vm.Changes[0].Test);
        Assert.Contains(vm.Changes, r => r.IsStatus && r.After == TestStatus.Fail);
        Assert.Equal("Reason: Transcription error", Assert.Single(vm.Amendments).Reason);
        Assert.False(vm.HasNote);

        vm.ToVersion = vm.Versions[0];
        Assert.False(vm.HasChanges);
        Assert.True(vm.ShowNoChanges);
    }

    [AvaloniaFact]
    public void Compare_Versions_says_so_when_the_audit_trail_has_no_amendment_or_lost_result_links()
    {
        var session = new TestSession { Id = 4, Version = 2, TestType = "Annual survey", SignedBy = "Dr Test", SignedDate = new DateTime(2026, 3, 1) };

        var none = new AmendmentDiffViewModel(new DialogManager(), session, () => new AmendmentRecord(Array.Empty<AuditEntry>(), Array.Empty<(string, string)>(), 0));
        Assert.True(none.HasNote);
        Assert.Contains("No amendment", none.Note);
        Assert.Equal("Version 2", none.Versions[1].Label);

        var at = new DateTime(2026, 3, 2, 8, 0, 0, DateTimeKind.Utc);
        var entries = new[]
        {
            new AuditEntry(1, at, "remote", "TestSession", "4", AuditTrail.Amended, "Version", "1", "2"),
            new AuditEntry(2, at, "remote", "TestSession", "4", AuditTrail.Amended, "Reason", null, "Typo"),
        };
        var synced = new AmendmentDiffViewModel(new DialogManager(), session, () => new AmendmentRecord(entries, Array.Empty<(string, string)>(), 3));
        Assert.Contains("another computer", synced.Note);
        Assert.StartsWith("Version 2 · amended", synced.Versions[1].Label);
    }
}
