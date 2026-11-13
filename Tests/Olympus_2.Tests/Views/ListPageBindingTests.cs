using System.Collections.Generic;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.Views;

/// <summary>
/// The four list pages (Follow-ups, Test Equipment, Dosimetry, Resources) share one page pattern: a screen header, a
/// toolbar panel, the table and its empty states. Whatever the page could do before is still bound to a button or key.
/// </summary>
public class ListPageBindingTests
{
    private static void SignInPhysicist() =>
        GlobalConfig.currentUser = new User { UserId = 97, Username = "phys.pages", FirstName = "Pat", AccessLevel = AccessLevels.Physicist };

    private static Window Host(Control view)
    {
        var window = new Window { Width = 1600, Height = 900, Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    /// <summary>Every command bound to a button (hidden ones too) or a key binding anywhere in the view.</summary>
    private static List<object?> BoundCommands(Control view)
    {
        var buttons = view.GetLogicalDescendants().OfType<Button>().Concat(view.GetVisualDescendants().OfType<Button>()).Distinct();
        return buttons.Select(b => (object?)b.Command).Concat(view.KeyBindings.Select(k => (object?)k.Command)).ToList();
    }

    private static void AssertBound(IReadOnlyCollection<object?> bound, params (string Name, object Command)[] expected)
    {
        foreach (var (name, command) in expected)
            Assert.True(bound.Any(b => ReferenceEquals(b, command)), $"{name} is no longer bound to a button or key");
    }

    private static void AssertHasHeader(Control view, string title) =>
        Assert.Contains(view.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == title && t.Classes.Contains("PageTitle"));

    [AvaloniaFact]
    public void Test_Equipment_has_the_page_header_and_every_action_is_still_bound()
    {
        using var db = TestDatabase.Create();
        SignInPhysicist();
        try
        {
            var page = new TestEquipmentViewModel();
            var view = new TestEquipmentView { DataContext = page };
            var window = Host(view);
            try
            {
                AssertHasHeader(view, "Test Equipment");
                AssertBound(BoundCommands(view),
                    ("Add", page.AddCommand), ("Edit", page.EditCommand), ("Retire / Return to Use", page.ToggleRetiredCommand),
                    ("Delete", page.DeleteCommand), ("Reload", page.RefreshCommand), ("Clear Filter", page.ClearFilterCommand));
            }
            finally { window.Close(); }
        }
        finally { GlobalConfig.currentUser = null; }
    }

    [AvaloniaFact]
    public void Follow_ups_has_the_page_header_and_every_action_is_still_bound()
    {
        using var db = TestDatabase.Create();
        SignInPhysicist();
        try
        {
            var page = new FollowUpsViewModel();
            var view = new FollowUpsView { DataContext = page };
            var window = Host(view);
            try
            {
                AssertHasHeader(view, "Follow-ups");
                AssertBound(BoundCommands(view),
                    ("Reload", page.RefreshCommand), ("Clear Filter", page.ClearFilterCommand),
                    ("Today", page.NotifiedTodayCommand), ("Save Details", page.SaveDetailsCommand),
                    ("Resolve", page.ResolveCommand), ("Link artifact record", page.LinkArtifactCommand));
            }
            finally { window.Close(); }
        }
        finally { GlobalConfig.currentUser = null; }
    }

    [AvaloniaFact]
    public void Dosimetry_has_the_page_header_and_every_action_is_still_bound()
    {
        using var db = TestDatabase.Create();
        SignInPhysicist();
        try
        {
            var page = new DosimetryViewModel();
            var view = new DosimetryView { DataContext = page };
            var window = Host(view);
            try
            {
                AssertHasHeader(view, "Dosimetry");
                AssertBound(BoundCommands(view),
                    ("Add", page.NewCommand), ("Edit", page.EditCommand), ("Delete", page.DeleteCommand),
                    ("Reload", page.RefreshCommand), ("Clear Filter", page.ClearFilterCommand), ("Export PDF", page.ExportPdfCommand));
                Assert.Contains(view.KeyBindings, k => ReferenceEquals(k.Command, page.NewCommand)); // Ctrl+N
            }
            finally { window.Close(); }
        }
        finally { GlobalConfig.currentUser = null; }
    }

    [AvaloniaFact]
    public void Resources_has_the_page_header_and_every_action_is_still_bound()
    {
        using var db = TestDatabase.Create();
        SignInPhysicist();
        try
        {
            var page = new ResourceViewModel();
            var view = new ResourceView { DataContext = page };
            var window = Host(view);
            try
            {
                AssertHasHeader(view, "Resources");
                var tab = page.SelectedTab!;
                AssertBound(BoundCommands(view),
                    ("Add", tab.CreateCommand), ("Edit", tab.EditCommand), ("Delete", tab.DeleteCommand),
                    ("Reload", page.ReloadCommand), ("Clear Filter", tab.ClearFilterCommand),
                    ("View", tab.ViewCommand), ("Open", tab.OpenFileCommand),
                    ("Show in folder", tab.OpenFolderCommand), ("Open web address", tab.OpenUrlCommand));
            }
            finally { window.Close(); }
        }
        finally { GlobalConfig.currentUser = null; }
    }
}
