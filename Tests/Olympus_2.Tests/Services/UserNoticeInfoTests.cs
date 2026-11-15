using Olympus_2.Services;

namespace Olympus_2.Tests.Services;

/// <summary>UserNotices.Info: an information notice with an optional Open action, on its own event.</summary>
public class UserNoticeInfoTests
{
    [Fact]
    public void Info_raises_InfoRaised_with_its_action_and_not_Raised()
    {
        var infos = new List<(string Title, string Message, Action? Open)>();
        var warnings = 0;
        Action<string, string, Action?> onInfo = (t, m, a) => infos.Add((t, m, a));
        Action<string, string> onWarn = (_, _) => warnings++;
        UserNotices.InfoRaised += onInfo;
        UserNotices.Raised += onWarn;
        try
        {
            var opened = 0;
            UserNotices.Info("Simulation finished", "ACR CT 120 kV is ready.", () => opened++);
            UserNotices.Info("Cache", "Raw data cleared.");

            Assert.Equal(2, infos.Count);
            Assert.Equal(("Simulation finished", "ACR CT 120 kV is ready."), (infos[0].Title, infos[0].Message));
            infos[0].Open!();
            Assert.Equal(1, opened);
            Assert.Null(infos[1].Open);
            Assert.Equal(0, warnings);

            UserNotices.Warn("Could not save", "Saved a copy.");
            Assert.Equal(1, warnings);
            Assert.Equal(2, infos.Count);
        }
        finally
        {
            UserNotices.InfoRaised -= onInfo;
            UserNotices.Raised -= onWarn;
        }
    }

    [Fact]
    public void Info_with_nobody_listening_does_nothing()
    {
        UserNotices.Info("Nobody", "listens");
    }
}
