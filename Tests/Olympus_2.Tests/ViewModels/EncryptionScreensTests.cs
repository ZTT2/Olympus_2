using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Factories;
using Olympus_2.Models;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.TestSupport;
using Olympus_2.ViewModels;
using ShadUI;

namespace Olympus_2.Tests.ViewModels;

/// <summary>The recovery key dialog and the Unlock Database page (D148).</summary>
public class EncryptionScreensTests
{
    [AvaloniaFact]
    public void A_new_key_shows_at_once_and_Done_waits_for_the_saved_tick()
    {
        using var db = TestDatabase.Create();
        var vm = RecoveryKeyViewModel.ForNewKey(new DialogManager());

        Assert.True(vm.IsKeyVisible);
        Assert.Equal(TestEnvironment.TestKey.ToRecoveryKey(), vm.RecoveryKey);
        Assert.Equal("Done", vm.PrimaryText);
        Assert.Equal("Later", vm.CancelText);
        Assert.False(vm.IsPrimaryEnabled);

        vm.HasSaved = true;
        Assert.True(vm.IsPrimaryEnabled);
    }

    [AvaloniaFact]
    public async Task From_Administration_the_key_shows_only_after_the_administrators_password()
    {
        using var db = TestDatabase.Create();
        TestUsers.SignInAsAdmin(db);
        try
        {
            var vm = RecoveryKeyViewModel.ForAdministrator(new DialogManager());
            Assert.False(vm.IsKeyVisible);
            Assert.Equal(string.Empty, vm.RecoveryKey);
            Assert.Equal("Show Key", vm.PrimaryText);
            Assert.Equal("Close", vm.CancelText);

            vm.Password = "not it";
            await vm.PrimaryCommand.ExecuteAsync(null);
            Assert.False(vm.IsKeyVisible);
            Assert.Equal("That password is not right.", vm.ValidationMessage);

            vm.Password = "Admin";
            await vm.PrimaryCommand.ExecuteAsync(null);
            Assert.True(vm.IsKeyVisible);
            Assert.Null(vm.Password);
            Assert.Equal(TestEnvironment.TestKey.ToRecoveryKey(), vm.RecoveryKey);
            // Nothing new to save: Done is enabled without the tick.
            Assert.True(vm.IsPrimaryEnabled);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public async Task Only_an_administrator_can_ask_to_see_the_key()
    {
        using var db = TestDatabase.Create();
        GlobalConfig.currentUser = new User { Username = "physicist", AccessLevel = 2 };
        try
        {
            var vm = RecoveryKeyViewModel.ForAdministrator(new DialogManager());
            vm.Password = "anything";
            await vm.PrimaryCommand.ExecuteAsync(null);

            Assert.False(vm.IsKeyVisible);
            Assert.Contains("administrator", vm.ValidationMessage);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [Fact]
    public void The_saved_file_holds_the_key_and_says_how_to_use_it()
    {
        var key = DatabaseKey.Create().ToRecoveryKey();
        var text = RecoveryKeyViewModel.FileText(key, "PC-1", new DateTime(2026, 12, 1, 9, 5, 0));

        Assert.Contains(key, text);
        Assert.Contains("Computer: PC-1", text);
        Assert.Contains("Saved: 2026-12-01 09:05", text);
        Assert.Contains("keep it as safe as the data", text);
    }

    /// <summary>The shell as the app builds it: the Login, Unlock Database and Home pages.</summary>
    internal static MainViewModel Shell()
    {
        PageFactory? factory = null;
        HomeViewModel? home = null;
        factory = new PageFactory(name => name switch
        {
            ApplicationPageNames.Login => new LoginViewModel(),
            ApplicationPageNames.UnlockDatabase => new UnlockDatabaseViewModel(),
            ApplicationPageNames.Home => home ??= new HomeViewModel(factory!),
            _ => new DashboardViewModel()
        });
        return new MainViewModel(factory);
    }
}
