using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Data;
using Olympus_2.Factories;
using Olympus_2.Models;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Olympus_2.Views;

namespace Olympus_2.Tests.Shell;

/// <summary>Switch Practice in the window (Q86): hidden with one practice, a full close and a new start with two.</summary>
public sealed class SwitchPracticeTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "olympus-practices-" + Guid.NewGuid().ToString("N"));
    private readonly PracticeStore _store;
    private readonly IDisposable _scope;

    public SwitchPracticeTests()
    {
        Directory.CreateDirectory(_root);
        _store = new PracticeStore(_root, Path.Combine(_root, "Olympus2"));
        _scope = Practices.UseForTests(_store);
    }

    public void Dispose()
    {
        GlobalConfig.currentUser = null;
        _scope.Dispose();
        Directory.Delete(_root, recursive: true);
    }

    internal static MainViewModel Shell()
    {
        HomeViewModel? home = null;
        PageFactory? factory = null;
        factory = new PageFactory(name => name switch
        {
            ApplicationPageNames.Login => new LoginViewModel(),
            ApplicationPageNames.Home => home ??= new HomeViewModel(factory!),
            _ => new PageViewModel { PageName = name }
        });
        return new MainViewModel(factory);
    }

    [AvaloniaFact]
    public void With_one_practice_the_window_is_as_before()
    {
        using var db = TestDatabase.Create();
        var main = Shell();
        Assert.Equal("Olympus", main.WindowTitle);
        Assert.False(main.HasSeveralPractices);
        Assert.Empty(main.OtherPractices);
    }

    [AvaloniaFact]
    public void With_two_the_title_and_the_sign_in_page_name_the_open_one()
    {
        using var db = TestDatabase.Create();
        GlobalConfig.currentUser = new User { UserId = 1, Username = "Admin", AccessLevel = 0 };
        var main = Shell();
        Practices.Add("North Physics", "hash");
        Assert.Equal("Practice 1 · Olympus", main.WindowTitle);
        Assert.Equal("North Physics", Assert.Single(main.OtherPractices).Name);

        GlobalConfig.currentUser = null;
        var window = new Window { Width = 900, Height = 900, DataContext = main, Content = new LoginView { DataContext = new LoginViewModel() } };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        try
        {
            var switcher = window.GetVisualDescendants().OfType<PracticeSwitcher>().Single();
            Assert.True(switcher.FindControl<Button>("SwitchButton")!.IsEffectivelyVisible);
            Assert.Equal("Practice 1", switcher.FindControl<TextBlock>("PracticeName")!.Text);
            Assert.Equal("North Physics", ((TextBlock)Assert.Single(PracticeSwitcher.Items(main)).Header!).Text);
        }
        finally
        {
            window.Content = null;
            window.Close();
        }
    }

    [AvaloniaFact]
    public void A_switch_stores_the_choice_and_then_closes_Olympus_for_a_new_start()
    {
        using var db = TestDatabase.Create();
        var north = _store.Add("North Physics");
        using var two = Practices.UseForTests(_store);
        var main = Shell();
        var steps = new List<string>();
        main.RestartForPractice = () => steps.Add("restart, open is " + _store.Read().Open.Name);
        main.CloseApplication = () => steps.Add("close");

        main.CloseAndOpen(north);

        Assert.Equal(["restart, open is North Physics", "close"], steps);
        Assert.Equal(PracticeStore.FirstId, Practices.Open.Id);   // this process stays with its own practice to its end
    }

    [AvaloniaFact]
    public void A_practice_whose_folder_is_gone_is_not_switched_to()
    {
        using var db = TestDatabase.Create();
        var north = _store.Add("North Physics");
        using var two = Practices.UseForTests(_store);
        Directory.Delete(_store.FolderOf(north.Id), recursive: true);
        var main = Shell();
        main.RestartForPractice = () => Assert.Fail("Olympus must stay open.");
        main.CloseApplication = () => Assert.Fail("Olympus must stay open.");
        main.CloseAndOpen(north);
        Assert.Equal(PracticeStore.FirstId, _store.Read().OpenId);
    }

    [AvaloniaFact]
    public void Administration_adds_names_and_removes_practices()
    {
        using var db = TestDatabase.Create();
        GlobalConfig.currentUser = new User { UserId = 1, Username = "Admin", AccessLevel = 0 };
        var toasts = new List<string>();
        var card = new PracticesOnComputerViewModel((title, _, _) => toasts.Add(title), (_, _, _, yes) => yes(), () => "South Physics");
        card.Load();
        Assert.False(card.AddCommand.CanExecute(null));

        card.NewName = "North Physics";
        Assert.False(card.AddCommand.CanExecute(null));   // without a password for its administrator
        card.NewPassword = "north horse";
        card.RepeatedPassword = "north house";
        card.AddCommand.Execute(null);
        Assert.True(card.HasAddMessage);
        Assert.Single(card.Rows);
        card.RepeatedPassword = card.NewPassword = "north horse";
        card.AddCommand.Execute(null);
        Assert.Null(card.NewPassword);
        Assert.Equal(["South Physics", "North Physics"], card.Rows.Select(r => r.Name));   // the first takes the practice's own name
        Assert.True(card.Rows[0].IsOpen);
        Assert.False(card.Rows[0].CanRemove);

        Assert.False(card.Rows[1].CanRemove);   // another practice: its own administrators do that
        card.Rows[0].Name = "North Physics";
        card.RenameCommand.Execute(card.Rows[0]);
        Assert.Equal("Name not saved", toasts[^1]);

        _store.Remove(card.Rows[1].Practice.Id);
        using var again = Practices.UseForTests(_store);
        card.Load();
        Assert.Single(card.Rows);
        card.PutBackCommand.Execute(Assert.Single(card.Found));
        Assert.Equal(2, card.Rows.Count);
        Assert.False(card.HasFound);
    }

    [AvaloniaFact]
    public void Removing_the_open_practice_closes_Olympus_and_opens_the_first_one_next()
    {
        using var db = TestDatabase.Create();
        var north = _store.Add("North Physics");
        _store.SetOpen(north.Id);
        using var two = Practices.UseForTests(_store);
        GlobalConfig.currentUser = new User { UserId = 1, Username = "Admin", AccessLevel = 0 };
        var main = Shell();
        var steps = new List<string>();
        main.RestartForPractice = () => steps.Add("restart, open is " + _store.Read().Open.Name);
        main.CloseApplication = () => steps.Add("close");
        var card = new PracticesOnComputerViewModel((_, _, _) => { }, (_, _, _, yes) => yes(), () => null);
        card.Load();
        Assert.False(card.CanAddPractices);
        Assert.False(card.Rows[0].CanRemove);
        card.RemoveCommand.Execute(card.Rows[1]);
        Assert.Equal(["restart, open is Practice 1", "close"], steps);
        Assert.True(File.Exists(Path.Combine(_store.FolderOf(north.Id), PracticeStore.MarkerName)));
    }
}
