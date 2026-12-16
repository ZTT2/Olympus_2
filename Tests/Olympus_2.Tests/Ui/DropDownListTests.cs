using System.Runtime.CompilerServices;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Data;
using Olympus_2.Factories;
using Olympus_2.Models;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.TestSupport;
using Olympus_2.ViewModels;
using Olympus_2.Views;

namespace Olympus_2.Tests.Ui;

/// <summary>
///     Drop-down lists that open empty (2.89.2: New suite's Modality list was blank and opened as a thin bar when every modality had
///     its suite). The New suite form's list in detail, then every page, each tab of its main tab bar and each New / Add form its
///     header opens: every visible drop-down list has items, and its open list shows them.
/// </summary>
public sealed class DropDownListTests
{
    private static void Settle()
    {
        for (var i = 0; i < 8; i++)
        {
            Dispatcher.UIThread.RunJobs();
            Thread.Sleep(20);
        }
    }

    /// <summary>Opens <paramref name="combo"/> and returns the items its open list shows with a height; closes it again.</summary>
    private static List<ComboBoxItem> OpenItems(ComboBox combo)
    {
        combo.IsDropDownOpen = true;
        Settle();
        var popup = combo.GetVisualDescendants().OfType<Popup>().FirstOrDefault();
        var items = popup?.Child?.GetVisualDescendants().OfType<ComboBoxItem>().Where(i => i.IsVisible && i.Bounds.Height > 0).ToList() ?? [];
        combo.IsDropDownOpen = false;
        Settle();
        return items;
    }

    private static string Describe(ComboBox combo) =>
        combo.Name ?? (combo.GetValue(AutomationPropertiesName) as string) ?? combo.PlaceholderText ?? combo.GetType().Name;

    private static readonly Avalonia.AttachedProperty<string?> AutomationPropertiesName = Avalonia.Automation.AutomationProperties.NameProperty;

    /// <summary>The problems of the drop-down lists visible in <paramref name="root"/>: empty, or opening without visible items.</summary>
    private static IEnumerable<string> Check(Avalonia.Visual root, string where)
    {
        foreach (var combo in root.GetVisualDescendants().OfType<ComboBox>().Where(c => c.IsEffectivelyVisible && c.IsEffectivelyEnabled).ToList())
        {
            if (combo.ItemCount == 0)
            {
                yield return $"{where}: {Describe(combo)} has no items";
                continue;
            }
            if (OpenItems(combo).Count == 0) yield return $"{where}: {Describe(combo)} opens without visible items";
        }
    }

    [AvaloniaFact]
    public void New_suite_lists_every_modality_and_a_free_one_can_be_picked()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        db.SkipAdminPasswordChange();
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        try
        {
            // Every modality has its sample suite: the list still shows them all, none can be picked, and Create suite is off.
            var page = new TestSuitesViewModel();
            var window = new Window { Width = 2133, Height = 1200, Content = page };
            window.DataTemplates.Add(new ViewLocator());
            window.Show();
            Settle();
            page.List.IsNewSuiteOpen = true;
            Settle();
            var combo = window.GetVisualDescendants().OfType<ComboBox>().Single(c => c.Name == "NewSuiteModalityBox");
            Assert.Equal(Modalities.All.Length, combo.ItemCount);
            var shown = OpenItems(combo);
            Assert.NotEmpty(shown); // the open list realizes the rows that fit its height
            Assert.All(shown, i => Assert.False(i.IsEnabled));
            Assert.False(page.List.CanCreateSuite);
            Assert.Equal("Every modality has a suite", combo.PlaceholderText);
            Assert.True(combo.Bounds.Width >= 140, $"the Modality list is {combo.Bounds.Width} px wide");
            window.Close();

            // With CT free, CT is chosen, its row in the open list can be picked and the others cannot.
            var ct = SuiteManager.GetSuiteByModality("CT")!;
            using (var c = Db.Open())
            {
                Db.Execute(c, $"DELETE FROM TestSuiteVersions WHERE SuiteID = {ct.Id}");
                Db.Execute(c, $"DELETE FROM TestSuites WHERE ID = {ct.Id}");
            }
            page = new TestSuitesViewModel();
            window = new Window { Width = 2133, Height = 1200, Content = page };
            window.DataTemplates.Add(new ViewLocator());
            window.Show();
            Settle();
            page.List.IsNewSuiteOpen = true;
            Settle();
            combo = window.GetVisualDescendants().OfType<ComboBox>().Single(c => c.Name == "NewSuiteModalityBox");
            Assert.Equal("CT", page.List.NewSuiteModality);
            Assert.Equal("CT", (combo.SelectedItem as NewSuiteModalityChoice)?.Modality);
            Assert.True(page.List.CanCreateSuite);
            var items = OpenItems(combo);
            Assert.Single(items, i => i.IsEnabled);
            Assert.Equal("CT", ((NewSuiteModalityChoice)items.Single(i => i.IsEnabled).DataContext!).Modality);

            // Picking a modality that has a suite is ignored; picking the free one keeps it.
            combo.SelectedItem = page.List.NewSuiteChoices.First(m => m.HasSuite);
            Settle();
            Assert.Equal("CT", page.List.NewSuiteModality);
            combo.SelectedItem = page.List.NewSuiteChoices.Single(m => m.Modality == "CT");
            Settle();
            Assert.Equal("CT", page.List.NewSuiteModality);
            window.Close();
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact] public void Every_drop_down_list_on_the_pages_and_their_new_item_forms_shows_its_items_part_1_of_12() => CheckDropDownLists();
    [AvaloniaFact] public void Every_drop_down_list_on_the_pages_and_their_new_item_forms_shows_its_items_part_2_of_12() => CheckDropDownLists();
    [AvaloniaFact] public void Every_drop_down_list_on_the_pages_and_their_new_item_forms_shows_its_items_part_3_of_12() => CheckDropDownLists();
    [AvaloniaFact] public void Every_drop_down_list_on_the_pages_and_their_new_item_forms_shows_its_items_part_4_of_12() => CheckDropDownLists();
    [AvaloniaFact] public void Every_drop_down_list_on_the_pages_and_their_new_item_forms_shows_its_items_part_5_of_12() => CheckDropDownLists();
    [AvaloniaFact] public void Every_drop_down_list_on_the_pages_and_their_new_item_forms_shows_its_items_part_6_of_12() => CheckDropDownLists();
    [AvaloniaFact] public void Every_drop_down_list_on_the_pages_and_their_new_item_forms_shows_its_items_part_7_of_12() => CheckDropDownLists();
    [AvaloniaFact] public void Every_drop_down_list_on_the_pages_and_their_new_item_forms_shows_its_items_part_8_of_12() => CheckDropDownLists();
    [AvaloniaFact] public void Every_drop_down_list_on_the_pages_and_their_new_item_forms_shows_its_items_part_9_of_12() => CheckDropDownLists();
    [AvaloniaFact] public void Every_drop_down_list_on_the_pages_and_their_new_item_forms_shows_its_items_part_10_of_12() => CheckDropDownLists();
    [AvaloniaFact] public void Every_drop_down_list_on_the_pages_and_their_new_item_forms_shows_its_items_part_11_of_12() => CheckDropDownLists();
    [AvaloniaFact] public void Every_drop_down_list_on_the_pages_and_their_new_item_forms_shows_its_items_part_12_of_12() => CheckDropDownLists();

    private static void CheckDropDownLists([CallerMemberName] string test = "")
    {
        using var db = TestDatabase.Create(includeSuites: true);
        db.SkipAdminPasswordChange();
        DemoDataService.Add(new DateTime(2026, 12, 1), includeImages: false);
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        var problems = new List<string>();
        try
        {
            foreach (var (page, command) in TestParts.Of(PageScreenshotTests.Pages, test))
            {
                // The header's New / Add buttons: each is opened from a fresh page, so one form does not hide the next.
                var labels = new List<string?> { null };
                for (var b = 0; b < labels.Count; b++)
                {
                    var home = new HomeViewModel(new PageFactory(PageScreenshotTests.Create));
                    var window = new Window { Width = 2133, Height = 1200, Content = new HomeView { DataContext = home } };
                    window.Show();
                    try
                    {
                        Settle();
                        ((System.Windows.Input.ICommand)typeof(HomeViewModel).GetProperty(command)!.GetValue(home)!).Execute(null);
                        Settle();
                        var view = window.GetVisualDescendants().OfType<Control>().FirstOrDefault(c => ReferenceEquals(c.DataContext, home.CurrentView) && c is UserControl) ?? (Control)window;
                        if (labels[b] is null)
                        {
                            labels.AddRange(NewItemButtons(view).Select(Label).Distinct());
                            var tabs = view.GetVisualDescendants().OfType<TabControl>().Where(t => t.IsEffectivelyVisible && t.ItemCount > 1)
                                .OrderByDescending(t => t.Bounds.Width * t.Bounds.Height).FirstOrDefault();
                            for (var i = 0; i < (tabs?.ItemCount ?? 1); i++)
                            {
                                if (tabs is not null)
                                {
                                    tabs.SelectedIndex = i;
                                    Settle();
                                }
                                problems.AddRange(Check(window, $"{page} tab {i}"));
                            }
                        }
                        else
                        {
                            var button = NewItemButtons(view).FirstOrDefault(x => Label(x) == labels[b]);
                            if (button?.Command is not { } open || !open.CanExecute(button.CommandParameter)) continue;
                            open.Execute(button.CommandParameter);
                            Settle();
                            problems.AddRange(Check(window, $"{page} › {labels[b]}"));
                        }
                    }
                    catch (Exception e)
                    {
                        problems.Add($"{page} {labels[b]}: {e.GetType().Name}: {e.Message}");
                    }
                    finally
                    {
                        window.Close();
                        (home.CurrentView as IDisposable)?.Dispose();
                    }
                }
            }
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }

        Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems));
    }

    /// <summary>The visible buttons labelled New … or Add … (the header's primaries and the lists' add buttons).</summary>
    private static IEnumerable<Button> NewItemButtons(Control view) =>
        view.GetVisualDescendants().OfType<Button>()
            .Where(b => b.IsEffectivelyVisible && b.Command is not null && Label(b) is { } l && (l.StartsWith("New ", StringComparison.Ordinal) || l.StartsWith("Add ", StringComparison.Ordinal)));

    private static string? Label(Button button) =>
        button.Content as string ?? button.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text).FirstOrDefault(t => !string.IsNullOrWhiteSpace(t));
}
