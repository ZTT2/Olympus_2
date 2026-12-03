using Olympus_2.Models.SimMed;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.SimMed;

/// <summary>The drug cart in drawers by effect.</summary>
public class DrugCartTests
{
    [Theory]
    [InlineData("epinephrine", DrugDrawer.Circulation)]
    [InlineData("amiodarone", DrugDrawer.Rhythm)]
    [InlineData("atropine", DrugDrawer.Rhythm)]
    [InlineData("adenosine", DrugDrawer.Rhythm)]
    [InlineData("ketamine", DrugDrawer.Intubation)]
    [InlineData("midazolam", DrugDrawer.Intubation)]
    [InlineData("rocuronium", DrugDrawer.Intubation)]
    [InlineData("fentanyl", DrugDrawer.PainAndReversal)]
    [InlineData("naloxone", DrugDrawer.PainAndReversal)]
    [InlineData("dantrolene", DrugDrawer.PainAndReversal)]
    [InlineData("alteplase", DrugDrawer.Bleeding)]
    [InlineData("txa", DrugDrawer.Bleeding)]
    [InlineData("calcium", DrugDrawer.Metabolic)]
    [InlineData("dextrose", DrugDrawer.Metabolic)]
    [InlineData("hydrocortisone", DrugDrawer.Metabolic)]
    [InlineData("saline", DrugDrawer.Fluids)]
    public void Built_in_drugs_go_in_the_drawer_for_their_effect(string key, DrugDrawer drawer) =>
        Assert.Equal(drawer, DrugDrawers.Of(SimDrugs.Find(key)!));

    [Fact]
    public void Every_built_in_drug_has_a_drawer_other_than_Other() =>
        Assert.All(SimDrugs.All, d => Assert.NotEqual(DrugDrawer.Other, DrugDrawers.Of(d)));

    [Theory]
    [InlineData("vasopressor", DrugDrawer.Circulation)]
    [InlineData(" Opioid ", DrugDrawer.PainAndReversal)]
    [InlineData("Anticoagulant", DrugDrawer.Bleeding)]
    [InlineData("Antibiotic", DrugDrawer.Other)]
    [InlineData("", DrugDrawer.Other)]
    public void Saved_drugs_go_by_their_class(string drugClass, DrugDrawer drawer) =>
        Assert.Equal(drawer, DrugDrawers.Of(SimDrugs.Ketamine with { Key = "custom:x", DrugClass = drugClass }));

    [Fact]
    public void Drawers_are_numbered_in_cart_order_and_sorted_by_name()
    {
        Assert.Equal(Enumerable.Range(1, DrugDrawers.All.Count), DrugDrawers.All.Select(d => d.Number));
        var sorted = DrugDrawers.Sort(SimDrugs.All.Where(d => d.CanBolus));
        Assert.Equal(sorted.Select(s => s.Drawer.Number).OrderBy(n => n), sorted.Select(s => s.Drawer.Number));
        var intubation = sorted.Single(s => s.Drawer.Drawer == DrugDrawer.Intubation).Drugs.Select(d => d.Name).ToList();
        Assert.Equal(intubation.OrderBy(n => n, StringComparer.CurrentCultureIgnoreCase), intubation);
        Assert.DoesNotContain(sorted, s => s.Drawer.Drawer == DrugDrawer.Other);
    }

    [Fact]
    public void Choosing_a_drug_in_a_drawer_sets_the_dose_and_one_drawer_stays_open()
    {
        var time = new DateTime(2026, 12, 2, 12, 0, 0);
        using var vm = new SimMedViewModel(() => time += TimeSpan.FromSeconds(0.25));

        var open = Assert.Single(vm.CartDrawers, d => d.IsOpen);
        Assert.Equal(DrugDrawer.Intubation, open.Info.Drawer); // ketamine is chosen at start
        Assert.Single(vm.CartDrawers.SelectMany(d => d.Items), i => i.IsSelected);

        var rhythm = vm.CartDrawers.Single(d => d.Info.Drawer == DrugDrawer.Rhythm);
        rhythm.ToggleCommand.Execute(null);
        Assert.Same(rhythm, Assert.Single(vm.CartDrawers, d => d.IsOpen));

        rhythm.Items.Single(i => i.Drug.Key == "amiodarone").ChooseCommand.Execute(null);
        Assert.Equal("amiodarone", vm.SelectedDrug.Key);
        Assert.Equal(150m, vm.DoseAmount);
        Assert.Equal("Amiodarone, from drawer 2 (Heart rhythm)", vm.SelectedDrugText);
        Assert.True(rhythm.Items.Single(i => i.Drug.Key == "amiodarone").IsSelected);

        vm.SelectedDrug = SimDrugs.Find("txa")!;   // chosen elsewhere (the order bar): its drawer opens
        Assert.Equal(DrugDrawer.Bleeding, Assert.Single(vm.CartDrawers, d => d.IsOpen).Info.Drawer);

        rhythm.ToggleCommand.Execute(null);
        rhythm.ToggleCommand.Execute(null);
        Assert.DoesNotContain(vm.CartDrawers, d => d.IsOpen);

        vm.GiveDoseCommand.Execute(null);
        Assert.Contains(vm.Physiology.Boluses, b => b.Drug.Key == "txa");
    }
}
