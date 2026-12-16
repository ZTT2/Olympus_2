using System.Collections;
using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Factories;
using Olympus_2.Models;
using Olympus_2.Models.Audit;
using Olympus_2.Services;
using Olympus_2.Services.Simulation;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Olympus_2.ViewModels.Simulation;
using Olympus_2.Views;

namespace Olympus_2.Tests.Shell;

/// <summary>
/// A shell that has left its window is not kept by the app's static events or collections: each sign-in makes a new one, so the old
/// ones would add up and make every theme switch, save and layout change slower for as long as the app runs.
/// </summary>
public sealed class ShellLetsGoTests
{
    private static int Handlers(Type type, string name, object target) =>
        ((Delegate?)type.GetField(name, BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null))?.GetInvocationList().Count(d => ReferenceEquals(d.Target, target)) ?? 0;

    private static void AssertListens(HomeView view, int times)
    {
        Assert.Equal(times, Handlers(typeof(AuditTrail), nameof(AuditTrail.EntryWritten), view));
        Assert.Equal(times, Handlers(typeof(SidebarLayoutStore), nameof(SidebarLayoutStore.Changed), view));
    }

    private static HomeViewModel NewHome() => new(new PageFactory(name => new PageViewModel { PageName = name }));

    [AvaloniaFact]
    public void The_shell_listens_only_while_it_is_in_a_window()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        try
        {
            var home = NewHome();
            var view = new HomeView { DataContext = home };
            AssertListens(view, 0);

            var window = new Window { Width = 1600, Height = 1000, Content = view };
            window.Show();
            AssertListens(view, 1);

            // Off screen and back, as often as one likes: once each time.
            window.Content = null;
            AssertListens(view, 0);
            window.Content = view;
            AssertListens(view, 1);

            // Signing out takes the shell off screen first; its view model goes after that.
            window.Content = null;
            view.DataContext = null;
            AssertListens(view, 0);

            view.DataContext = home;
            window.Content = view;
            AssertListens(view, 1);
            window.Close();
            AssertListens(view, 0);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void The_command_bar_keeps_nothing_of_a_shell_that_left_its_window()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        try
        {
            var home = NewHome();   // one for the whole run of the app, so it outlives each view
            var view = new HomeView { DataContext = home };
            var window = new Window { Width = 1600, Height = 1000, Content = view };
            window.Show();
            Assert.Equal(1, BarListeners(home));
            Assert.NotNull(home.ShellView);
            home.CommandBar.Open();
            Assert.Contains(home.CommandBar.Rows, r => r.Command.Id == "exit");   // made from the view's own actions

            window.Content = null;
            Assert.Equal(0, BarListeners(home));
            Assert.Null(home.ShellView);
            Assert.False(home.CommandBar.IsOpen);
            Assert.Empty(home.CommandBar.Rows);

            window.Content = view;
            Assert.Equal(1, BarListeners(home));
            Assert.NotNull(home.ShellView);
            window.Close();
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    private static int BarListeners(HomeViewModel home) =>
        ((Delegate?)typeof(CommunityToolkit.Mvvm.ComponentModel.ObservableObject)
            .GetField("PropertyChanged", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(home.CommandBar))
        ?.GetInvocationList().Count(d => d.Target is CommandBarView) ?? 0;

    [AvaloniaFact]
    public void The_jobs_indicator_is_not_held_by_the_jobs_event()
    {
        var indicator = new JobsIndicatorViewModel(() => null);
        try
        {
            var handlers = ((Delegate)typeof(SimulationJobs).GetField(nameof(SimulationJobs.Changed), BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!).GetInvocationList();
            Assert.NotEmpty(handlers);
            foreach (var target in handlers.Select(h => h.Target).OfType<object>())
            {
                Assert.NotSame(indicator, target);
                Assert.DoesNotContain(target.GetType().GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic), f => ReferenceEquals(f.GetValue(target), indicator));
            }
        }
        finally
        {
            indicator.Dispose();
        }
    }

    /// <summary>The lists of open windows: each window takes itself out when it closes.</summary>
    private static readonly string[] EmptiedOnClose = ["DicomViewerWindow.OpenWindows", "PageWindow.OpenWindows"];

    [Fact]
    public void No_static_collection_holds_controls_for_good()
    {
        var found = typeof(HomeView).Assembly.GetTypes()
            .Where(t => !t.ContainsGenericParameters)
            .SelectMany(t => t.GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
            .Where(f => f.FieldType.IsGenericType && typeof(IEnumerable).IsAssignableFrom(f.FieldType)
                        && f.FieldType.GetGenericTypeDefinition() != typeof(System.Runtime.CompilerServices.ConditionalWeakTable<,>)
                        && f.FieldType.GetGenericArguments().Any(a => typeof(Visual).IsAssignableFrom(a)))
            .Select(f => $"{f.DeclaringType!.Name}.{f.Name}")
            .Except(EmptiedOnClose)
            .ToList();
        Assert.True(found.Count == 0, "Use a ConditionalWeakTable: " + string.Join(", ", found));
    }
}
