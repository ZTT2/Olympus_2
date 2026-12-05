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
    public void Status_icon_follows_the_status()
    {
        var vm = new SuiteListViewModel();

        foreach (var row in vm.FilteredSuites)
            Assert.Equal(row.IsDraft ? LucideIconKind.Pencil : LucideIconKind.CircleCheck, row.StatusIcon);
    }
}
