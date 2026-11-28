using Olympus_2.Models.Shielding;
using Olympus_2.Tests.Infrastructure;

namespace Olympus_2.Tests.Integration;

/// <summary>
/// WP-60 (S03-1): the message and the order of the "Unknown ..." refusals of a verification save, pinned before the ten
/// checks went through one helper. The save refuses before it touches the database.
/// </summary>
public class VerificationValidationMessageTests
{
    private static ShieldingVerification Valid() => new() { DesignId = 1, UnitId = 1, Date = new DateTime(2026, 11, 7) };

    private static string Refusal(ShieldingVerification v)
    {
        using var db = TestDatabase.Create();
        return Assert.Throws<ArgumentException>(() => ShieldingVerificationManager.Save(v)).Message;
    }

    public static TheoryData<string, string> Cases()
    {
        var data = new TheoryData<string, string>();
        data.Add("method", "Unknown verification method 'Guess'.");
        data.Add("status", "Unknown status 'Maybe'.");
        data.Add("unit", "Unknown reading unit 'furlongs'.");
        data.Add("mode", "Unknown detection mode 'Vibes'.");
        data.Add("answer", "Unknown inspection answer 'Perhaps'.");
        data.Add("stage", "Unknown inspection stage 'Later'.");
        data.Add("voidresult", "Unknown void test result 'Hole'.");
        data.Add("voidmethod", "Unknown void test method 'Poke'.");
        data.Add("voidcoverage", "Unknown void test coverage 'Half'.");
        data.Add("photo", "Unknown photo owner 'Ghost'.");
        return data;
    }

    private static ShieldingVerification Build(string name)
    {
        var v = Valid();
        var barrier = new ShieldingVerificationBarrier { BarrierKey = "b1" };
        switch (name)
        {
            case "method": v.Method = "Guess"; break;
            case "status": v.Status = "Maybe"; break;
            case "unit": v.ReadingUnit = "furlongs"; break;
            case "mode": v.DetectionMode = "Vibes"; break;
            case "answer":
                v.InspectionItems.Add(new ShieldingInspectionItem { BarrierKey = "b1", ItemCode = InspectionItems.Labelling, Result = "Perhaps" });
                break;
            case "stage": barrier.InspectionStage = "Later"; v.Barriers.Add(barrier); break;
            case "voidresult": barrier.VoidTestResult = "Hole"; v.Barriers.Add(barrier); break;
            case "voidmethod": barrier.VoidTestMethod = "Poke"; v.Barriers.Add(barrier); break;
            case "voidcoverage": barrier.VoidTestCoverage = "Half"; v.Barriers.Add(barrier); break;
            case "photo": v.Photos.Add(new ShieldingVerificationPhoto { OwnerKind = "Ghost", FilePath = "x.jpg" }); break;
        }

        return v;
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void An_unknown_value_is_refused_with_its_own_message(string name, string expected) =>
        Assert.Equal(expected, Refusal(Build(name)));

    [Fact]
    public void The_first_unknown_value_in_the_old_order_is_the_one_reported()
    {
        var v = Build("photo");
        v.DetectionMode = "Vibes";
        v.Status = "Maybe";
        Assert.Equal("Unknown status 'Maybe'.", Refusal(v));   // method, status, reading unit, detection mode, then the sections

        v = Build("photo");
        v.Barriers.Add(new ShieldingVerificationBarrier { BarrierKey = "b1", VoidTestMethod = "Poke", InspectionStage = "Later" });
        Assert.Equal("Unknown inspection stage 'Later'.", Refusal(v));
    }
}
