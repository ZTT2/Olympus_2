using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Lucide.Avalonia;
using Olympus_2.Controls;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Audit;
using Olympus_2.Services;
using Olympus_2.Services.Imaging;
using Olympus_2.Tests.TestSupport;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using ShadUI;
using SkiaSharp;
using Xunit;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.ViewModels;

/// <summary>The picture of a site group (D378): kept, changed, taken back, and shown in each place that shows the group.</summary>
public sealed class SiteGroupImageTests : IDisposable
{
    private readonly GroupSeed _s = new();
    private static readonly byte[] Red = SiteGroupPicture.Make(TestPictures.Disc(SKColors.DarkRed), "red.png");
    private static readonly byte[] Wide = SiteGroupPicture.Make(TestPictures.Disc(SKColors.Navy, 200, 50), "wide.png");

    public void Dispose()
    {
        SiteGroupPicturePicker.Choose = null;
        _s.Dispose();
    }

    private static long Rows() => Db.Query("SELECT COUNT(*) FROM SiteGroupImages", r => r.GetInt64(0)).Single();

    private static string[] Actions() => AuditTrail.Recent().Where(e => e.Action is SiteGroupImages.PictureSet or SiteGroupImages.PictureRemoved).Select(e => $"{e.Action}: {e.NewValue}").ToArray();

    [Fact]
    public void A_picture_is_kept_for_its_group_with_an_audit_entry_and_goes_with_the_group()
    {
        Assert.Null(SiteGroupImages.Of(_s.Health));
        SiteGroupImages.Set(_s.Health, Red);
        SiteGroupImages.Set(_s.Health, Red);      // the same one: nothing changes
        Assert.Equal(Red, SiteGroupImages.Of(_s.Health));
        Assert.Equal([GroupSeed.KeyOf(_s.Health)], SiteGroupImages.Stamps().Keys);
        var first = SiteGroupImages.Stamps().Values.Single();
        SiteGroupImages.Set(_s.Health, Wide);
        Assert.NotEqual(first, SiteGroupImages.Stamps().Values.Single());
        Assert.Equal(1, Rows());

        HealthSystems.Save(_s.Health, "Lakeside", null, null, null, "Health system");
        Assert.Equal(Wide, SiteGroupImages.Of(_s.Health));

        SiteGroupImages.Set(_s.Health, null);
        Assert.Equal(0, Rows());
        Assert.Equal(["Picture removed: Lakeside", "Picture set: Lakeside Health", "Picture set: Lakeside Health"], Actions());

        SiteGroupImages.Set(_s.EastRegion, Red);
        HealthSystems.Delete(_s.EastRegion);
        Assert.Equal(0, Rows());
    }

    [Fact]
    public void Only_a_small_png_is_kept_and_only_for_a_group_that_exists()
    {
        var large = TestPictures.Draw(300, 300, c => c.Clear(SKColors.Red));
        Assert.Throws<ArgumentException>(() => SiteGroupImages.Set(_s.Health, large));
        Assert.Throws<ArgumentException>(() => SiteGroupImages.Set(_s.Health, [1, 2, 3]));
        Assert.Throws<InvalidOperationException>(() => SiteGroupImages.Set(99_999, Red));
        Assert.Equal(0, Rows());
    }

    [AvaloniaFact]
    public void An_account_that_is_not_staff_reads_no_picture_and_sets_none()
    {
        SiteGroupImages.Set(_s.Health, Red);
        var key = GroupSeed.KeyOf(_s.Health);
        Assert.True(SiteGroupImageCache.Has(key));
        var admin = GlobalConfig.currentUser!;
        foreach (var level in new[] { AccessLevels.Client, AccessLevels.Trainee })
        {
            GlobalConfig.currentUser = new User { UserId = admin.UserId, Username = "x", AccessLevel = level };
            Assert.Empty(SiteGroupImages.Stamps());
            Assert.Null(SiteGroupImages.Of(_s.Health));
            Assert.False(SiteGroupImageCache.HasAny);
            Assert.Null(SiteGroupImageCache.Of(key));
            Assert.ThrowsAny<Exception>(() => SiteGroupImages.Set(_s.Health, null));
        }

        GlobalConfig.currentUser = admin;
        Assert.Equal(Red, SiteGroupImages.Of(_s.Health));
    }

    [AvaloniaFact]
    public void A_picture_is_decoded_once_and_again_only_after_it_changed()
    {
        SiteGroupImages.Set(_s.Health, Red);
        var key = GroupSeed.KeyOf(_s.Health);
        var start = SiteGroupImageCache.Decodes;
        var first = SiteGroupImageCache.Of(key);
        Assert.NotNull(first);
        for (var i = 0; i < 20; i++) Assert.Same(first, SiteGroupImageCache.Of(key));
        SiteGroupImages.Set(_s.EastRegion, Red);   // another group's picture
        Assert.Same(first, SiteGroupImageCache.Of(key));
        Assert.Equal(1, SiteGroupImageCache.Decodes - start);
        SiteGroupImages.Set(_s.Health, Wide);
        Assert.Equal(200, SiteGroupImageCache.Of(key)!.PixelSize.Width);
        Assert.Equal(2, SiteGroupImageCache.Decodes - start);
    }

    [AvaloniaFact]
    public void Set_Picture_in_the_workspace_can_be_taken_back_and_a_bad_file_changes_nothing()
    {
        using var offers = new PendingDeletesScope();
        var page = new SiteWorkspaceViewModel();
        var key = GroupSeed.KeyOf(_s.Health);
        SiteGroupPicturePicker.Choose = () => Task.FromResult<(byte[], string)?>((TestPictures.Disc(SKColors.DarkRed), "red.png"));
        Finish(page.SetGroupPictureCommand.ExecuteAsync(key));
        Assert.Equal(Red, SiteGroupImages.Of(_s.Health));

        var done = new List<IUndoableAction>();
        var toast = UndoOffers.Toast;
        UndoOffers.Toast = done.Add;
        try
        {
            page.RemoveGroupPictureCommand.Execute(key);
            Assert.Null(SiteGroupImages.Of(_s.Health));
            Assert.Single(done).Undo();
            Assert.Equal(Red, SiteGroupImages.Of(_s.Health));
        }
        finally
        {
            UndoOffers.Toast = toast;
        }

        SiteGroupPicturePicker.Choose = () => Task.FromResult<(byte[], string)?>(([1, 2, 3], "notes.png"));
        Finish(page.SetGroupPictureCommand.ExecuteAsync(key));
        SiteGroupPicturePicker.Choose = () => Task.FromResult<(byte[], string)?>(null);   // cancelled
        Finish(page.SetGroupPictureCommand.ExecuteAsync(key));
        Assert.Equal(Red, SiteGroupImages.Of(_s.Health));
    }

    private static void Finish(Task task)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        while (!task.IsCompleted && watch.Elapsed < TimeSpan.FromSeconds(20))
        {
            Dispatcher.UIThread.RunJobs();
            System.Threading.Thread.Sleep(5);
        }

        Assert.True(task.IsCompletedSuccessfully);
    }

    [AvaloniaFact]
    public void The_dialog_keeps_the_picture_with_Save_and_drops_it_with_Cancel()
    {
        var edit = new HealthSystemEditorViewModel(new DialogManager(), HealthSystems.Get(_s.Health));
        Assert.False(edit.HasPicture);
        Finish(edit.UsePictureAsync([1, 2, 3], "notes.png"));
        Assert.Contains("notes.png", edit.ValidationMessage);
        Finish(edit.UsePictureAsync(TestPictures.Disc(SKColors.DarkRed), "red.png"));
        Assert.Null(edit.ValidationMessage);
        Assert.True(edit.HasPicture);
        Assert.Null(SiteGroupImages.Of(_s.Health));   // not before Save
        edit.SaveCommand.Execute(null);
        Assert.Equal(Red, SiteGroupImages.Of(_s.Health));

        var again = new HealthSystemEditorViewModel(new DialogManager(), HealthSystems.Get(_s.Health)) { Name = "Lakeside" };
        Assert.True(again.HasPicture);
        again.SaveCommand.Execute(null);              // only the name
        Assert.Equal(Red, SiteGroupImages.Of(_s.Health));
        var remove = new HealthSystemEditorViewModel(new DialogManager(), HealthSystems.Get(_s.Health));
        remove.RemovePictureCommand.Execute(null);
        Assert.False(remove.HasPicture);
        remove.SaveCommand.Execute(null);
        Assert.Null(SiteGroupImages.Of(_s.Health));

        var add = new HealthSystemEditorViewModel(new DialogManager(), null) { Name = "New Network" };
        Finish(add.UsePictureAsync(TestPictures.Disc(SKColors.DarkRed), "red.png"));
        add.SaveCommand.Execute(null);
        Assert.Equal(Red, SiteGroupImages.Of(HealthSystems.All().Single(g => g.Name == "New Network").Id));
    }

    // ---- in a window

    private static void Settle(Window window)
    {
        for (var i = 0; i < 4; i++)
        {
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
        }
    }

    private static void InWindow(Control content, Action<Window> check)
    {
        var window = new Window { Width = 1500, Height = 900, Content = content };
        window.Show();
        try
        {
            Settle(window);
            check(window);
        }
        finally
        {
            window.Close();
        }
    }

    private static SiteGroupImageView[] Views(Visual root, string key) =>
        root.GetVisualDescendants().OfType<SiteGroupImageView>().Where(v => v.GroupKey == key && v.IsEffectivelyVisible).ToArray();

    private SiteWorkspaceViewModel Workspace()
    {
        SiteWorkspaceViewStore.SaveSiteGroupsFirst(true);
        return new SiteWorkspaceViewModel { IsSitePickerOpen = false };
    }

    [AvaloniaFact]
    public void The_tree_shows_the_picture_in_place_of_the_symbol_and_takes_a_new_one_at_once()
    {
        var page = Workspace();
        page.Nodes.Single(n => n.Title == "Lakeside Health").OpenCommand!.Execute(null);
        var (east, west) = (GroupSeed.KeyOf(_s.EastRegion), GroupSeed.KeyOf(_s.WestRegion));
        InWindow(new SiteWorkspaceView { DataContext = page }, window =>
        {
            static bool Symbol(SiteGroupImageView view) => view.GetVisualDescendants().OfType<LucideIcon>().Any(i => i.IsEffectivelyVisible);
            var list = window.GetVisualDescendants().OfType<ListBox>().First(b => AutomationProperties.GetName(b) == "Sites and units");
            var before = Views(list, west).Single().Bounds;
            Assert.True(Symbol(Views(list, east).Single()));
            SiteGroupImages.Set(_s.EastRegion, Red);
            Settle(window);
            var view = Views(list, east).Single();
            Assert.True(view.HasPicture);
            Assert.False(Symbol(view));
            Assert.Equal((28, 28), (view.Bounds.Width, view.Bounds.Height));
            Assert.True(Symbol(Views(list, west).Single()));                     // the other group is as it was
            Assert.Equal(before.Size, Views(list, west).Single().Bounds.Size);
            Assert.Equal(before.X, view.Bounds.X);                              // the names stay in one column

            SiteGroupImages.Set(_s.EastRegion, null);
            Settle(window);
            Assert.True(Symbol(Views(list, east).Single()));
        });
    }

    [AvaloniaFact]
    public void The_cards_the_path_the_filter_box_and_the_rail_show_it_and_a_screen_reader_reads_only_the_name()
    {
        SiteGroupImages.Set(_s.Health, Wide);
        SiteGroupImages.Set(_s.EastRegion, Red);
        var (health, east, west) = (GroupSeed.KeyOf(_s.Health), GroupSeed.KeyOf(_s.EastRegion), GroupSeed.KeyOf(_s.WestRegion));
        var page = Workspace();
        page.IsSitePickerOpen = true;
        page.GroupCards.Single(c => c.Name == "Lakeside Health").Open.Execute(null);
        InWindow(new SiteWorkspaceView { DataContext = page }, window =>
        {
            var picker = window.GetVisualDescendants().OfType<SitePicker>().Single();
            var card = Views(picker, east).Single(v => v.Size > 50);
            Assert.True(card.HasPicture);
            Assert.Equal(96, card.Bounds.Width);
            Assert.DoesNotContain(Views(picker, west), v => v.HasPicture);
            Assert.Contains(Views(picker, health), v => v is { HasPicture: true, Size: < 20 });   // the path
            var peers = window.GetVisualDescendants().OfType<SiteGroupImageView>().Where(v => v.IsEffectivelyVisible).ToList();
            Assert.All(peers, v => Assert.False(ControlAutomationPeer.CreatePeerForElement(v).IsControlElement()));

            page.IsSitePickerOpen = false;
            page.IsTreeCollapsed = true;
            Settle(window);
            Assert.Contains(Views(window, east), v => v.HasPicture);
            Assert.Contains(Views(window, west), v => !v.HasPicture && v.GetVisualDescendants().OfType<TextBlock>().Any(t => t.IsEffectivelyVisible && t.Text == "WR"));
        });
    }

    [AvaloniaFact]
    public void The_Site_Groups_page_keeps_the_names_in_one_column_and_without_any_picture_is_as_before()
    {
        double[] NameColumns(Window window) => window.GetVisualDescendants().OfType<ListBoxItem>().Where(i => i.DataContext is HealthSystemItem { Level: 2 })
            .Select(i => i.GetVisualDescendants().OfType<TextBlock>().First(t => t.Classes.Contains("ItemTitle")).TranslatePoint(default, window)!.Value.X).ToArray();

        double without = 0;
        InWindow(new HealthSystemsView { DataContext = new HealthSystemsViewModel() }, window =>
        {
            Assert.DoesNotContain(window.GetVisualDescendants().OfType<SiteGroupImageView>(), v => v.IsEffectivelyVisible);
            without = NameColumns(window).Distinct().Single();
        });
        SiteGroupImages.Set(_s.EastRegion, Red);
        InWindow(new HealthSystemsView { DataContext = new HealthSystemsViewModel() }, window =>
        {
            Assert.True(NameColumns(window).Distinct().Single() > without);
            Assert.Contains(Views(window, GroupSeed.KeyOf(_s.EastRegion)), v => v.HasPicture);
        });
    }

    [AvaloniaFact]
    public void A_broken_picture_from_elsewhere_shows_the_normal_look()
    {
        var key = GroupSeed.KeyOf(_s.Health);
        foreach (var broken in new byte[][] { [1, 2, 3], TestPictures.Draw(300, 300, c => c.Clear(SKColors.Red)), Red[..^20], [] })
        {
            Db.Execute("DELETE FROM SiteGroupImages");
            Db.Execute("INSERT INTO SiteGroupImages (HealthSystemID, Image, ModifiedDate) VALUES ($g, $p, $d)", ("$g", _s.Health), ("$p", broken), ("$d", DateTime.UtcNow.ToString("O")));
            SiteGroupImages.RaiseChanged();
            Assert.Null(SiteGroupImageCache.Of(key));
            InWindow(new SiteWorkspaceView { DataContext = Workspace() }, window => Assert.DoesNotContain(Views(window, key), v => v.HasPicture));
        }
    }

    [AvaloniaFact]
    public void The_menu_of_a_group_offers_Remove_only_when_there_is_a_picture_and_a_site_has_no_such_menu()
    {
        var page = Workspace();
        var key = GroupSeed.KeyOf(_s.Health);
        Assert.Equal(key, SiteWorkspaceView.GroupKeyOf(page.Nodes.Single(n => n.Title == "Lakeside Health")));
        Assert.Equal(key, SiteWorkspaceView.GroupKeyOf(page.RailSites[0]));
        Assert.Null(SiteWorkspaceView.GroupKeyOf(page.Nodes.Single(n => n.Title == "Ungrouped sites")));
        Assert.Null(SiteWorkspaceView.GroupKeyOf(new SiteWorkspaceViewModel { ShowSiteGroupsFirst = false }.Nodes.First(n => n.IsSite)));

        var view = new SiteWorkspaceView { DataContext = page };
        string[] Items() => view.BuildSiteGroupMenu(key)!.Items.OfType<MenuItem>().Select(i => (string)i.Header!).ToArray();
        InWindow(view, _ =>
        {
            Assert.Equal(["Open", "Set Picture…"], Items());
            SiteGroupImages.Set(_s.Health, Red);
            Assert.Equal(["Open", "Set Picture…", "Remove Picture"], Items());
            var remove = view.BuildSiteGroupMenu(key)!.Items.OfType<MenuItem>().Last();
            remove.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Assert.Null(SiteGroupImages.Of(_s.Health));
        });
    }
}
