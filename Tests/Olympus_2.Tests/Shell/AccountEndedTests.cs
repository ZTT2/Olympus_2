using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Tests.Infrastructure;

namespace Olympus_2.Tests.Shell;

/// <summary>A sync run that failed or pulled changes signs out an account that is gone, but never in the middle of a join.</summary>
public sealed class AccountEndedTests
{
    [AvaloniaFact]
    public void An_account_that_is_gone_is_signed_out_but_not_while_the_first_sync_of_a_join_is_open()
    {
        using var db = TestDatabase.Create();
        try
        {
            var main = SwitchPracticeTests.Shell();
            main.CurrentUser = GlobalConfig.currentUser = new User { UserId = 987654, Username = "gone", AccessLevel = AccessLevels.Administrator };
            SetJoinPending("1");
            main.SignOutIfAccountEnded();
            Assert.NotNull(main.CurrentUser);

            SetJoinPending(null);
            main.SignOutIfAccountEnded();
            Assert.Null(main.CurrentUser);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    private static void SetJoinPending(string? value)
    {
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        SyncStore.SetState(transaction, "JoinPending", value);
        transaction.Commit();
    }
}
