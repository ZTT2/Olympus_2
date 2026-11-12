using Lucide.Avalonia;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.Designer;

/// <summary>The redesigned suite list (modality filter, summary), the suite home header and card icons, and the release rows.</summary>
public sealed class SuiteListScreensTests : IDisposable
{
    private readonly TestDatabase _db;
    private readonly SuiteManager _manager = new();

    public SuiteListScreensTests()
    {
        _db = TestDatabase.Create(includeSuites: true);
        _db.SkipAdminPasswordChange();
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
    }

    public void Dispose()
    {
        GlobalConfig.currentUser = null;
        _db.Dispose();
    }

    [Fact]
    public void Modality_filter_buttons_count_the_suites_of_each_group_and_All()
    {
        var vm = new SuiteListViewModel(_manager);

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
        var vm = new SuiteListViewModel(_manager);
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
        var vm = new SuiteListViewModel(_manager);
        var drafts = vm.FilteredSuites.Count(r => r.IsDraft);

        Assert.Equal($"{vm.Suites.Count} {(vm.Suites.Count == 1 ? "suite" : "suites")} · {drafts} {(drafts == 1 ? "draft" : "drafts")}", vm.SummaryText);
    }

    [Fact]
    public void Status_icon_follows_the_status()
    {
        var vm = new SuiteListViewModel(_manager);

        foreach (var row in vm.FilteredSuites)
            Assert.Equal(row.IsDraft ? LucideIconKind.Pencil : LucideIconKind.CircleCheck, row.StatusIcon);
    }

    [Fact]
    public void Home_card_icon_names_map_to_Lucide_kinds()
    {
        var home = new SuiteHomeViewModel();

        Assert.Equal(LucideIconKind.List, home.Cards.Single(c => c.Title == "Tests and Outline").IconKind);
        Assert.Equal(LucideIconKind.FileInput, home.Cards.Single(c => c.Title == "Input Pages").IconKind);
        Assert.Equal(LucideIconKind.Layers, home.Cards.Single(c => c.Title == "Scope").IconKind);
        Assert.Equal(LucideIconKind.Play, home.Cards.Single(c => c.Title == "Preview and Try").IconKind);
        Assert.Equal(LucideIconKind.TriangleAlert, home.Cards.Single(c => c.Title == "Problems").IconKind);
        Assert.Equal(LucideIconKind.Send, home.Cards.Single(c => c.Title == "Publish").IconKind);
    }

    [Fact]
    public void Home_header_text_shows_the_base_version_and_the_save_time()
    {
        var home = new SuiteHomeViewModel();

        home.SetDraftInfo(1, new DateTime(2026, 3, 4, 14, 5, 0));
        Assert.Equal("Draft of version 1 · saved 14:05", home.DraftText);

        home.SetDraftInfo(2, null);
        Assert.Equal("Draft of version 2", home.DraftText);

        home.SetDraftInfo(null, null);
        Assert.Equal("Draft", home.DraftText);
    }

    [Fact]
    public void Home_cards_show_counts_and_only_Problems_with_errors_has_a_primary_Open()
    {
        var home = new SuiteHomeViewModel();

        home.Update(9, 3, 0, 2, 1, 1);

        Assert.Equal("9", home.Cards.Single(c => c.Title == "Tests and Outline").Count);
        Assert.Equal("3", home.Cards.Single(c => c.Title == "Problems").Count);
        Assert.True(home.Cards.Single(c => c.Title == "Problems").IsPrimaryAction);
        Assert.False(home.Cards.Single(c => c.Title == "Publish").IsPrimaryAction);
        Assert.False(home.Cards.Single(c => c.Title == "Preview and Try").HasCount);

        home.Update(9, 3, 0, 0, 0, 1);

        Assert.False(home.Cards.Single(c => c.Title == "Problems").IsPrimaryAction);
    }
}
