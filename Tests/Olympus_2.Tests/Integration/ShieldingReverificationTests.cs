using Olympus_2.Models;
using Olympus_2.Models.Shielding;
using Olympus_2.Tests.Infrastructure;

namespace Olympus_2.Tests.Integration;

/// <summary>SHD.10: re-verify failed barriers only.</summary>
public class ShieldingReverificationTests
{
    private static ShieldingVerification Earlier(int designId, int unitId) => new()
    {
        DesignId = designId, UnitId = unitId, Date = new DateTime(2026, 10, 1), Status = VerificationStatuses.Signed,
        Result = VerificationResults.Fail, SignedBy = "Pat", Notes = "First survey",
        Barriers =
        [
            new ShieldingVerificationBarrier { BarrierKey = "n", BarrierName = "North", Result = VerificationResults.Pass },
            new ShieldingVerificationBarrier { BarrierKey = "s", BarrierName = "South", Result = VerificationResults.Fail, ThicknessResult = VerificationResults.Fail }
        ],
        Points =
        [
            new ShieldingVerificationPoint { BarrierKey = "n", Label = "N1", OpenReading = 100, ShieldedReading = 1, Result = VerificationResults.Pass },
            new ShieldingVerificationPoint { BarrierKey = "s", Label = "S1", OpenReading = 100, ShieldedReading = 40, Result = VerificationResults.Fail }
        ]
    };

    [Fact]
    public void Passing_barriers_are_copied_and_failed_ones_reopened()
    {
        var copy = ShieldingReverification.From(Earlier(1, 1), new DateTime(2026, 12, 1));

        Assert.Null(copy.Id);
        Assert.Equal(VerificationStatuses.Draft, copy.Status);
        Assert.Null(copy.SignedBy);
        Assert.StartsWith("Re-verification of the survey of", copy.Notes);
        Assert.Equal(VerificationResults.Pass, copy.Barriers.Single(b => b.BarrierKey == "n").Result);
        Assert.Null(copy.Barriers.Single(b => b.BarrierKey == "s").Result);
        Assert.Equal(1, copy.Points.Single(p => p.BarrierKey == "n").ShieldedReading);
        var reopened = copy.Points.Single(p => p.BarrierKey == "s");
        Assert.Null(reopened.ShieldedReading);
        Assert.Equal("S1", reopened.Label);
    }

    [Fact]
    public void The_copy_saves_as_a_new_verification_and_the_earlier_one_stays()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var designId = ShieldingManager.AddDesign(new ShieldingDesign { UnitID = unit.id, Name = "Room", Revision = 1, Status = "Approved" });
        var earlier = Earlier(designId, unit.id!.Value);
        earlier.Status = VerificationStatuses.Draft;
        earlier.SignedBy = null;
        ShieldingVerificationManager.Save(earlier);
        var earlierId = earlier.Id!.Value;

        var copy = ShieldingReverification.From(ShieldingVerificationManager.Get(earlierId)!, DateTime.Today);
        ShieldingVerificationManager.Save(copy);
        var newId = copy.Id!.Value;

        Assert.NotEqual(earlierId, newId);
        Assert.Equal(2, ShieldingVerificationManager.Get(earlierId)!.Points.Count);
        Assert.Null(ShieldingVerificationManager.Get(newId)!.Points.Single(p => p.BarrierKey == "s").ShieldedReading);
    }
}
