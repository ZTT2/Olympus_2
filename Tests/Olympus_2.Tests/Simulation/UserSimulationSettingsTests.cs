using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Simulation;
using Olympus_2.Tests.Infrastructure;

namespace Olympus_2.Tests.Simulation;

/// <summary>Per-account simulation settings (UserSimulationSettings): defaults, saving, the computed Uid, forgotten with the account.</summary>
public sealed class UserSimulationSettingsTests : IDisposable
{
    private readonly TestDatabase _db;
    private readonly User _admin;

    public UserSimulationSettingsTests()
    {
        _db = TestDatabase.Create();
        _db.SkipAdminPasswordChange();
        _admin = UserManager.GetUsers().Single(u => u.Username == "Admin");
        GlobalConfig.currentUser = _admin;
    }

    public void Dispose()
    {
        GlobalConfig.currentUser = null;
        _db.Dispose();
    }

    private static User AddPhysicist(string username)
    {
        var id = UserManager.AddUser(new User { Username = username, FirstName = "Pat", AccessLevel = AccessLevels.Physicist }, username + "-pass");
        return UserManager.GetUser(id)!;
    }

    [Fact]
    public void An_account_that_never_saved_gets_the_ribbon_console_with_preview_on()
    {
        Assert.Equal(UserSimulationSettings.Default, UserSimulationSettingsManager.Get());
        Assert.Equal(SimulationLayout.Ribbon, UserSimulationSettings.Default.Layout);
        GlobalConfig.currentUser = null;
        Assert.Equal(UserSimulationSettings.Default, UserSimulationSettingsManager.Get());
        Assert.False(UserSimulationSettingsManager.Save(UserSimulationSettings.Default with { LayoutHintSeen = true }));
    }

    [Fact]
    public void Settings_are_saved_per_account_with_the_layout_stored_by_name()
    {
        var mine = new UserSimulationSettings(SimulationLayout.Notebook, AutoPreview: false, LastTab: "Studies", LayoutHintSeen: true);
        Assert.True(UserSimulationSettingsManager.Save(mine));
        Assert.Equal(mine, UserSimulationSettingsManager.Get());
        Assert.True(UserSimulationSettingsManager.SetLayout(SimulationLayout.Pipeline));
        Assert.Equal(mine with { Layout = SimulationLayout.Pipeline }, UserSimulationSettingsManager.Get());

        using var c = _db.Open();
        Assert.Equal("Pipeline", Db.Query(c, "SELECT Layout FROM UserSimulationSettings", r => r.GetString(0)).Single());
        var adminUid = Db.Query(c, "SELECT Uid FROM Users WHERE ID = $id", r => r.GetString(0), ("$id", _admin.UserId)).Single();
        Assert.Equal(UserSimulationSettingsManager.SettingsUid(adminUid),
            Db.Query(c, "SELECT Uid FROM UserSimulationSettings", r => r.GetString(0)).Single());

        GlobalConfig.currentUser = AddPhysicist("pat");
        Assert.Equal(UserSimulationSettings.Default, UserSimulationSettingsManager.Get());   // another account: its own row
    }

    [Fact]
    public void An_unknown_stored_layout_reads_as_the_ribbon_console()
    {
        Assert.Equal(SimulationLayout.Ribbon, UserSimulationSettingsManager.ParseLayout("Hologram"));
        Assert.Equal(SimulationLayout.Ribbon, UserSimulationSettingsManager.ParseLayout(null));
        Assert.Equal(SimulationLayout.Instrument, UserSimulationSettingsManager.ParseLayout("Instrument"));
    }

    [Fact]
    public void Deleting_an_account_deletes_its_simulation_settings()
    {
        var physicist = AddPhysicist("pat");
        GlobalConfig.currentUser = physicist;
        UserSimulationSettingsManager.SetLayout(SimulationLayout.Instrument);
        GlobalConfig.currentUser = _admin;
        UserSimulationSettingsManager.SetLayout(SimulationLayout.Notebook);

        UserManager.DeleteUser(physicist.UserId, _admin.UserId);

        using var c = _db.Open();
        Assert.Equal(0L, Db.ScalarLong(c, "SELECT COUNT(*) FROM UserSimulationSettings WHERE UserID = $u", ("$u", physicist.UserId)));
        Assert.Equal(1L, Db.ScalarLong(c, "SELECT COUNT(*) FROM UserSimulationSettings"));   // the administrator's stays
    }
}
