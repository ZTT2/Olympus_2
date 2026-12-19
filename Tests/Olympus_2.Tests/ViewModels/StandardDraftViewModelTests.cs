using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.ViewModels;

/// <summary>Draft From Standard (B4.15): adding with nothing accepted makes no suite.</summary>
public sealed class StandardDraftViewModelTests : IDisposable
{
    private readonly TestDatabase _db;

    public StandardDraftViewModelTests()
    {
        _db = TestDatabase.Create();
        _db.SkipAdminPasswordChange();
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
    }

    public void Dispose()
    {
        GlobalConfig.currentUser = null;
        _db.Dispose();
    }

    [Fact]
    public void Nothing_accepted_adds_nothing_and_makes_no_suite()
    {
        var vm = new StandardDraftViewModel(() => null) { Modality = Modalities.CT };
        vm.Rows.Add(new StandardDraftRow(new StandardDraftTest { Name = "Noise", Kind = SuiteTest.Numeric, Max = "10", Page = 1 }) { Accept = false });
        Assert.Null(SuiteManager.GetSuiteByModality(Modalities.CT));
        Assert.Equal(0, vm.AddAccepted(out var name));
        Assert.Equal(Modalities.CT, name);
        Assert.Null(SuiteManager.GetSuiteByModality(Modalities.CT));
    }
}
