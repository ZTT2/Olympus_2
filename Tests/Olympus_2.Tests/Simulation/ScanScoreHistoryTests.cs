using Olympus.Simulation.Geometry.Scanner;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Simulation;
using Olympus_2.Tests.Infrastructure;

namespace Olympus_2.Tests.Simulation;

/// <summary>The scanner console's score history (D270): rows read back as saved; staff see everyone's, a trainee their own.</summary>
public class ScanScoreHistoryTests
{
    private static User Add(string username, int level)
    {
        var user = new User { Username = username, FirstName = username, LastName = "Test", AccessLevel = level };
        user.UserId = UserManager.AddUser(user, "secret123");
        return user;
    }

    private static T As<T>(User user, Func<T> act)
    {
        var previous = GlobalConfig.currentUser;
        GlobalConfig.currentUser = user;
        try
        {
            return act();
        }
        finally
        {
            GlobalConfig.currentUser = previous;
        }
    }

    private static readonly ScanScore Score = new([
        new ScanScorePart("Positioning", 25, 25, "Centred."), new ScanScorePart("Range", 17, 25, "Too long."),
        new ScanScorePart("Contrast", 25, 25, "Arterial."), new ScanScorePart("Dose", 25, 25, "Below the level."),
    ]);

    [Fact]
    public void A_score_reads_back_as_it_was_saved_and_a_trainee_sees_only_their_own()
    {
        using var db = TestDatabase.Create();
        var staff = Add("physicist", AccessLevels.Physicist);
        var trainee = Add("trainee", AccessLevels.Trainee);
        As(staff, () => ScanScoreHistory.Add(Score, "DOE^JANE", "CT chest", "Practice", 310));
        var mine = As(trainee, () => ScanScoreHistory.Add(Score, "DOE^JOHN", "CT head", "Sim Med", 900));

        var all = As(staff, ScanScoreHistory.Visible);
        Assert.Equal(2, all.Count);
        var own = As(trainee, ScanScoreHistory.Visible);
        var row = Assert.Single(own);
        Assert.Equal(mine.Id, row.Id);
        Assert.Equal(trainee.UserId, row.UserId);
        Assert.Equal("DOE^JOHN", row.PatientName);
        Assert.Equal("Sim Med", row.Source);
        Assert.Equal("92/100", row.ScoreText);
        Assert.Equal(900, row.DlpMGyCm);
        Assert.Equal(Score.Parts, row.Parts);
        Assert.Contains("Range 17/25", row.PartsText);
    }
}
