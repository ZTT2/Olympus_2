using Avalonia.Headless.XUnit;
using Lucide.Avalonia;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Olympus_2.Tests.TestSupport;

namespace Olympus_2.Tests.Designer;

/// <summary>The redesigned suite list (modality filter, summary), the suite home header and card icons, and the release rows.</summary>
public sealed class SuiteListScreensTests : AdminDatabaseTests
{
    [Fact]
    public void Modality_filter_buttons_count_the_suites_of_each_group_and_All()
    {
        var vm = new SuiteListViewModel();

        Assert.Null(vm.ModalityFilters[0].Group);
        Assert.Equal(vm.Suites.Count, vm.ModalityFilters[0].Count);
        foreach (var option in vm.ModalityFilters.Skip(1))
            Assert.Equal(vm.Suites.Count(s => ModalityGroup.ForModality(s.Modality)?.Name == option.Group), option.Count);
        Assert.Equal(vm.Suites.Count, vm.ModalityFilters.Skip(1).Sum(o => o.Count));
        Assert.True(vm.ModalityFilters[0].IsActive);
    }

    [Fact]
    public void Choosing_a_modality_group_filters_the_rows_and_back_to_All_shows_every_suite()
    {
        var vm = new SuiteListViewModel();
        var all = vm.FilteredSuites.Count;

        vm.SelectGroupCommand.Execute(ModalityGroup.CT);

        Assert.All(vm.FilteredSuites, r => Assert.Equal(ModalityGroup.CT, r.GroupName));
        Assert.Equal(vm.ModalityFilters.Single(o => o.Group == ModalityGroup.CT).Count, vm.FilteredSuites.Count);
        Assert.True(vm.ModalityFilters.Single(o => o.Group == ModalityGroup.CT).IsActive);
        Assert.False(vm.ModalityFilters[0].IsActive);

        vm.SelectGroupCommand.Execute(null);

        Assert.Equal(all, vm.FilteredSuites.Count);
    }

    [Fact]
    public void The_summary_text_counts_suites_and_drafts()
    {
        var vm = new SuiteListViewModel();
        var drafts = vm.FilteredSuites.Count(r => r.IsDraft);

        Assert.Equal($"{vm.Suites.Count} {(vm.Suites.Count == 1 ? "suite" : "suites")} · {drafts} {(drafts == 1 ? "draft" : "drafts")}", vm.SummaryText);
    }

    [Fact]
    public void The_filter_bar_searches_and_its_chips_filter_by_modality_and_draft()
    {
        var vm = new SuiteListViewModel();
        var all = vm.FilteredSuites.Count;

        vm.Filters.SearchText = "CT";   // no debounce timer in tests: applies at once
        Assert.NotEmpty(vm.FilteredSuites);
        Assert.All(vm.FilteredSuites, r => Assert.Contains("CT", r.SearchText, StringComparison.OrdinalIgnoreCase));

        vm.Filters.ClearAll();
        Assert.Equal(all, vm.FilteredSuites.Count);

        vm.Filters.Chip("Modality")!.Choose(ModalityGroup.CT);
        Assert.Equal(ModalityGroup.CT, vm.SelectedGroup);
        Assert.All(vm.FilteredSuites, r => Assert.Equal(ModalityGroup.CT, r.GroupName));

        vm.Filters.ClearAll();
        var drafts = vm.Filters.Chip("Drafts")!;
        Assert.Equal(vm.FilteredSuites.Count(r => r.IsDraft), drafts.Count);
        drafts.IsActive = true;
        Assert.True(vm.DraftsOnly);
        Assert.All(vm.FilteredSuites, r => Assert.True(r.IsDraft));

        vm.ClearFilterCommand.Execute(null);
        Assert.False(drafts.IsActive);
        Assert.Equal(all, vm.FilteredSuites.Count);
    }

    [Fact]
    public void A_row_shows_its_state_as_a_pill_with_a_word()
    {
        var vm = new SuiteListViewModel();

        foreach (var row in vm.FilteredSuites)
        {
            Assert.Equal(row.IsDraft ? "Info" : "Ok", row.StatePillTone);
            Assert.StartsWith(row.IsDraft ? "Draft" : "Published", row.StatePillText);
        }
    }

    [AvaloniaFact]
    public async Task The_page_header_opens_the_New_suite_form_and_a_row_opens_its_suite()
    {
        using var page = new TestSuitesViewModel();
        Assert.True(page.ShowsPageHeader);
        Assert.False(page.List.IsNewSuiteOpen);

        await page.NewSuiteCommand.ExecuteAsync(null);
        Assert.True(page.List.IsNewSuiteOpen);
        page.List.CancelNewSuiteCommand.Execute(null);
        Assert.False(page.List.IsNewSuiteOpen);

        var row = page.List.FilteredSuites.First(r => r.Modality == "CT");
        page.List.OpenRowCommand.Execute(row);
        await Task.Delay(1);
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();

        Assert.Equal(row.Suite.Id, page.List.SelectedSuite!.Id);
        Assert.Equal(SuiteScreen.Outline, page.Screen);
        Assert.False(page.ShowsPageHeader);
    }

    [Fact]
    public void Status_icon_follows_the_status()
    {
        var vm = new SuiteListViewModel();

        foreach (var row in vm.FilteredSuites)
            Assert.Equal(row.IsDraft ? LucideIconKind.Pencil : LucideIconKind.CircleCheck, row.StatusIcon);
    }
}
