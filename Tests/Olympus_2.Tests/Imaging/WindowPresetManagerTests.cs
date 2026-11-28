using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Imaging;
using Olympus_2.Tests.Infrastructure;

namespace Olympus_2.Tests.Imaging;

/// <summary>Custom window/level presets: one list per account (client accounts included), per modality, in WindowLevelPresets.</summary>
public sealed class WindowPresetManagerTests : IDisposable
{
    private readonly TestDatabase _db;
    private readonly User _admin;

    public WindowPresetManagerTests()
    {
        _db = TestDatabase.Create();
        _db.SkipAdminPasswordChange();
        _admin = UserManager.GetUsers().Single(u => u.Username == "Admin");
        SignInAs(_admin);
    }

    public void Dispose()
    {
        GlobalConfig.currentUser = null;
        WindowPresetManager.Reload();
        _db.Dispose();
    }

    private static void SignInAs(User user)
    {
        GlobalConfig.currentUser = user;
        WindowPresetManager.Reload();
    }

    /// <summary>A new account added by the signed-in administrator, who stays signed in.</summary>
    private static User AddAccount(string username, int accessLevel)
    {
        var id = UserManager.AddUser(new User { Username = username, FirstName = "Pat", AccessLevel = accessLevel }, username + "-pass");
        return UserManager.GetUser(id)!;
    }

    [Fact]
    public void Saved_preset_comes_after_the_built_in_ones_and_only_for_its_modality()
    {
        Assert.Null(WindowPresetManager.Save("ct", " Liver ", new WindowLevel(60, 150)));
        var all = WindowPresetManager.All("CT");
        Assert.Equal("Soft tissue", all[0].Name);
        Assert.Equal(new WindowPreset("Liver", new WindowLevel(60, 150), IsCustom: true), all[6]);
        Assert.Empty(WindowPresetManager.Custom("MR"));
    }

    [Fact]
    public void A_saved_preset_is_read_back_from_the_database()
    {
        WindowPresetManager.Save("MR", "T1 phantom", new WindowLevel(500, 1000));
        WindowPresetManager.Reload();
        Assert.Equal(new WindowLevel(500, 1000), WindowPresetManager.Custom("MR").Single().Value);
        using var c = Db.Open();
        Assert.Equal(1L, Db.ScalarLong(c, "SELECT COUNT(*) FROM WindowLevelPresets WHERE Modality = 'MR' AND UserID = $u", ("$u", _admin.UserId)));
    }

    [Fact]
    public void Each_account_has_its_own_presets()
    {
        var physicist = AddAccount("physicist", AccessLevels.Physicist);
        WindowPresetManager.Save("CT", "Liver", new WindowLevel(60, 150));                    // Admin
        SignInAs(physicist);
        Assert.Empty(WindowPresetManager.Custom("CT"));
        Assert.Null(WindowPresetManager.Save("CT", "Liver", new WindowLevel(70, 200)));       // same name, other account
        WindowPresetManager.Delete("CT", "Liver");
        Assert.Empty(WindowPresetManager.Custom("CT"));
        SignInAs(_admin);
        Assert.Equal(new WindowLevel(60, 150), WindowPresetManager.Custom("CT").Single().Value);   // untouched
    }

    [Fact]
    public void A_client_account_can_save_and_delete_its_own_presets()
    {
        var client = AddAccount("client", AccessLevels.Client);
        SignInAs(client);
        Assert.False(ClientAccess.CanEdit(client));
        Assert.Null(WindowPresetManager.Save("CT", "My window", new WindowLevel(50, 350)));
        Assert.Single(WindowPresetManager.Custom("CT"));
        WindowPresetManager.Delete("CT", "My window");
        Assert.Empty(WindowPresetManager.Custom("CT"));
    }

    [Fact]
    public void A_read_for_another_account_does_not_use_the_cache_of_the_first()
    {
        var client = AddAccount("client", AccessLevels.Client);
        WindowPresetManager.Save("CT", "Liver", new WindowLevel(60, 150));                    // Admin, cached
        GlobalConfig.currentUser = client;                                                    // no Reload
        Assert.Empty(WindowPresetManager.Custom("CT"));
    }

    [Fact]
    public void Nobody_signed_in_sees_only_built_in_presets_and_cannot_save()
    {
        WindowPresetManager.Save("CT", "Liver", new WindowLevel(60, 150));
        GlobalConfig.currentUser = null;
        WindowPresetManager.Reload();
        Assert.Equal(6, WindowPresetManager.All("CT").Count);
        Assert.Equal(WindowPresetManager.SignInMessage, WindowPresetManager.Save("CT", "Kidney", new WindowLevel(60, 150)));
        Assert.Equal("Sign in to save a preset.", WindowPresetManager.SignInMessage);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("lung")]
    [InlineData("12345678901234567890123456789012345678901")]
    public void Refuses_an_empty_duplicate_or_overlong_name(string name)
    {
        Assert.NotNull(WindowPresetManager.Save("CT", name, new WindowLevel(0, 100)));
        Assert.Empty(WindowPresetManager.Custom("CT"));
    }

    [Fact]
    public void The_messages_say_why_a_name_was_refused()
    {
        Assert.Equal("Enter a name.", WindowPresetManager.Save("CT", " ", new WindowLevel(0, 100)));
        Assert.Equal("The name can be at most 40 characters.", WindowPresetManager.Save("CT", new string('x', 41), new WindowLevel(0, 100)));
        Assert.Null(WindowPresetManager.Save("CT", new string('x', 40), new WindowLevel(0, 100)));
        Assert.Equal("A preset with this name already exists.", WindowPresetManager.Save("CT", "Bone", new WindowLevel(0, 100)));
    }

    [Fact]
    public void The_same_name_in_another_case_is_refused_for_the_same_account_and_modality()
    {
        WindowPresetManager.Save("CT", "Liver", new WindowLevel(60, 150));
        Assert.Equal("A preset with this name already exists.", WindowPresetManager.Save("CT", "LIVER", new WindowLevel(1, 2)));
        Assert.Null(WindowPresetManager.Save("MR", "Liver", new WindowLevel(1, 2)));
    }

    [Fact]
    public void The_database_refuses_the_same_name_in_another_case_too()
    {
        WindowPresetManager.Save("CT", "Liver", new WindowLevel(60, 150));
        using var c = Db.Open();
        var e = Assert.Throws<SqliteException>(() => Db.Execute(c,
            "INSERT INTO WindowLevelPresets (UserID, Modality, Name, Centre, Width, CreatedAt) VALUES ($u, 'CT', 'liver', 1, 2, '2026-11-08')",
            ("$u", _admin.UserId)));
        Assert.Equal(19, e.SqliteErrorCode);
    }

    [Fact]
    public void Delete_removes_only_a_custom_preset()
    {
        WindowPresetManager.Save("CT", "Liver", new WindowLevel(60, 150));
        WindowPresetManager.Delete("CT", "Liver");
        WindowPresetManager.Delete("CT", "Lung");
        Assert.Equal(6, WindowPresetManager.All("CT").Count);
    }

    [Fact]
    public void Deleting_an_account_deletes_its_presets()
    {
        var physicist = AddAccount("physicist", AccessLevels.Physicist);
        SignInAs(physicist);
        WindowPresetManager.Save("CT", "Liver", new WindowLevel(60, 150));
        SignInAs(_admin);
        WindowPresetManager.Save("CT", "Kidney", new WindowLevel(30, 300));
        UserManager.DeleteUser(physicist.UserId, _admin.UserId);
        using var c = Db.Open();
        Assert.Equal(0L, Db.ScalarLong(c, "SELECT COUNT(*) FROM WindowLevelPresets WHERE UserID = $u", ("$u", physicist.UserId)));
        Assert.Equal(1L, Db.ScalarLong(c, "SELECT COUNT(*) FROM WindowLevelPresets"));       // the administrator's stays
    }

    [Fact]
    public void Changed_is_raised_on_save_and_delete()
    {
        var n = 0;
        EventHandler h = (_, _) => n++;
        WindowPresetManager.Changed += h;
        try
        {
            WindowPresetManager.Save("CT", "Liver", new WindowLevel(60, 150));
            WindowPresetManager.Delete("CT", "Liver");
            WindowPresetManager.Delete("CT", "Liver");                                         // nothing left: no event
        }
        finally
        {
            WindowPresetManager.Changed -= h;
        }
        Assert.Equal(2, n);
    }

    [Fact]
    public void A_row_changed_outside_the_manager_is_read_after_reload()
    {
        Assert.Empty(WindowPresetManager.Custom("CT"));                                          // cached: none
        using (var c = Db.Open())
            Db.Execute(c, "INSERT INTO WindowLevelPresets (UserID, Modality, Name, Centre, Width, CreatedAt) VALUES ($u, 'CT', 'Synced', 5, 50, '2026-11-08')",
                ("$u", _admin.UserId));                                                         // what a restore or a sync does
        WindowPresetManager.Reload();                                                           // what opening a viewer does
        Assert.Equal("Synced", WindowPresetManager.Custom("CT").Single().Name);
    }

    [Fact]
    public void The_table_has_a_uid_like_every_record_table()
    {
        using var c = Db.Open();
        Assert.True(Db.HasColumn(c, "WindowLevelPresets", "Uid"));
        WindowPresetManager.Save("CT", "Liver", new WindowLevel(60, 150));
        Assert.Equal(0L, Db.ScalarLong(c, "SELECT COUNT(*) FROM WindowLevelPresets WHERE Uid IS NULL"));
    }

    [Fact]
    public void A_database_without_the_table_has_no_custom_presets()
    {
        using (var c = Db.Open()) Db.Execute(c, "DROP TABLE WindowLevelPresets");
        WindowPresetManager.Reload();
        Assert.Equal(6, WindowPresetManager.All("CT").Count);
        WindowPresetManager.CreateTables();                                                      // what start-up does for an older database
        using var c2 = Db.Open();
        Assert.True(Db.TableExists(c2, "WindowLevelPresets"));
    }

    [Fact]
    public void Value_text_shows_width_then_level_with_decimals_only_when_needed()
    {
        Assert.Equal("W 400 · L 40", new WindowPreset("Soft tissue", new WindowLevel(40, 400)).ValueText);
        Assert.Equal("W 150.5 · L -60.25", new WindowPreset("x", new WindowLevel(-60.25, 150.5)).ValueText);
    }

    [Fact]
    public void A_window_that_is_not_a_number_is_refused_as_that_and_not_as_a_duplicate()
    {
        var message = WindowPresetManager.Save("CT", "Odd", new WindowLevel(double.NaN, 100));

        Assert.Equal(WindowPresetManager.InvalidWindowMessage, message);
        Assert.Empty(WindowPresetManager.Custom("CT"));
    }
}
