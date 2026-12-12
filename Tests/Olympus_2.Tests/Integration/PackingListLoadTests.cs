using System;
using System.IO;
using System.Linq;
using Olympus_2.Models.Dashboard;
using Olympus_2.Models.Planning;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.ViewModels;
using ShadUI;
using Xunit;

namespace Olympus_2.Tests.Integration;

/// <summary>The Packing List on Test Equipment (TEQ.07): lines from the visit packing list plus extras, ticks kept per visit.</summary>
public sealed class PackingListLoadTests
{
    private static readonly DateTime Day = new(2026, 6, 10);

    private static PackingListData Data() => new(
        [new UpcomingVisit(7, "Visit North Clinic", 3, "North Clinic", Day.AddHours(9), Day.AddHours(12), [new VisitUnit(1, "CT 1", "CT", null)])],
        [new InstrumentKit { Name = "CT kit", Modality = "CT", InstrumentIds = { 1, 2 } }],
        [
            new TestInstrument { Id = 1, Name = "Ion chamber", CalibrationDue = Day.AddMonths(6) },
            new TestInstrument { Id = 2, Name = "Meter", CalibrationDue = Day.AddDays(-1) }
        ],
        []);

    [Fact]
    public void Items_list_the_kit_instruments_then_the_extras()
    {
        var lines = VisitPackingList.Build(Data().Kits, Data().Instruments, [], ["CT"], Day, 1);
        var items = PackingLoad.Items(lines);

        Assert.Equal(2 + PackingLoad.StandardExtras.Count, items.Count);
        Assert.Equal("Meter", items[0].Name);   // the problem first
        Assert.True(items[0].IsProblem);
        Assert.All(items.Skip(2), i => Assert.True(i.IsExtra));
        Assert.Equal(PackingLoad.ExtrasGroup, items[^1].Group);
        Assert.Empty(PackingLoad.Items([]));
        Assert.Equal("1 of 5 loaded, 1 needs attention", PackingLoad.Progress(items, i => i.Name == "Spare batteries"));
        Assert.StartsWith("Everything is loaded", PackingLoad.Progress(items, _ => true));
    }

    [Fact]
    public void Ticks_are_kept_per_visit_and_the_oldest_visits_dropped()
    {
        var ticks = new PackingLoadTicks();
        var key = PackingLoad.VisitKey(7, Day);
        ticks.Set(key, "x:Spare batteries", true);
        Assert.True(ticks.IsTicked(key, "x:Spare batteries"));
        Assert.False(ticks.IsTicked(PackingLoad.VisitKey(7, Day.AddDays(1)), "x:Spare batteries"));
        ticks.Set(key, "x:Spare batteries", false);
        Assert.Empty(ticks.Visits);

        for (var i = 0; i < PackingLoadTicks.MaxVisits + 5; i++) ticks.Set(PackingLoad.VisitKey(i, Day.AddDays(i)), "x:a", true);
        Assert.Equal(PackingLoadTicks.MaxVisits, ticks.Visits.Count);
        Assert.False(ticks.IsTicked(PackingLoad.VisitKey(0, Day), "x:a"));
        Assert.True(ticks.IsTicked(PackingLoad.VisitKey(PackingLoadTicks.MaxVisits + 4, Day.AddDays(PackingLoadTicks.MaxVisits + 4)), "x:a"));
    }

    [Fact]
    public void The_dialog_saves_a_tick_at_once_and_reads_it_back()
    {
        var path = Path.Combine(Path.GetTempPath(), $"olympus-packing-{Guid.NewGuid():N}.json");
        try
        {
            var store = new PackingLoadStore(() => path);
            var vm = new PackingListViewModel(new DialogManager(), Data(), 1, Day, store);
            Assert.Equal(5, vm.Rows.Count);
            Assert.True(vm.Rows[0].IsFirstOfGroup);
            Assert.Equal("CT kit", vm.Rows[0].Group);
            vm.Rows[1].IsLoaded = true;
            Assert.Equal("1 of 5 loaded, 1 needs attention", vm.Progress);

            var again = new PackingListViewModel(new DialogManager(), Data(), 1, Day, store);
            Assert.True(again.Rows[1].IsLoaded);
            again.ClearTicksCommand.Execute(null);
            Assert.False(new PackingListViewModel(new DialogManager(), Data(), 1, Day, store).Rows[1].IsLoaded);
        }
        finally
        {
            File.Delete(path);
        }
    }
}
