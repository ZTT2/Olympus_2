using Olympus_2.Models.Testing.Suites;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.Designer;

/// <summary>Override layers in the draft editor: ops derived from the edited resolved test and written into the layer.</summary>
public sealed class ScopeTests
{
    private static SuiteDefinition Definition()
    {
        var d = new SuiteDefinition();
        d.Tests.Add(new SuiteTest { Id = "a", Name = "Alpha", Formula = "1", Limits = new SuiteLimits { Min = "0", Max = "5" } });
        d.Tests.Add(new SuiteTest { Id = "b", Name = "Beta", Formula = "2" });
        return d;
    }

    private static ScopeViewModel New(SuiteDefinition d)
    {
        var vm = new ScopeViewModel(d, () => { });
        vm.NewMake = "Siemens";
        vm.AddLayerCommand.Execute(null);
        return vm;
    }

    [Fact]
    public void AddLayer_Selects_It_And_Lists_The_Base_Tests()
    {
        var d = Definition();
        var vm = New(d);
        Assert.Single(d.Overrides);
        Assert.Equal(2, vm.Tests.Count);
        Assert.Equal(ResolvedOrigin.Base, vm.Tests[0].Origin);
    }

    [Fact]
    public void Editing_A_Field_Writes_A_Patch_And_Shows_The_Base_Value()
    {
        var d = Definition();
        var vm = New(d);
        vm.SelectedTest = vm.Tests[0];
        vm.Editor!.LimitMax = "9";
        var op = Assert.Single(d.Overrides[0].Ops);
        Assert.Equal(OverrideOp.Patch, op.Op);
        Assert.Equal("a", op.Id);
        Assert.Equal("5", vm.Editor.BaseLimitMax);
        Assert.True(vm.Editor.IsChanged);
        Assert.Equal("5", d.Find("a")!.Limits!.Max);
    }

    [Fact]
    public void RevertToBase_Drops_The_Op()
    {
        var d = Definition();
        var vm = New(d);
        vm.SelectedTest = vm.Tests[0];
        vm.Editor!.Name = "Renamed";
        vm.RevertToBaseCommand.Execute(null);
        Assert.Empty(d.Overrides[0].Ops);
        Assert.Equal("Alpha", vm.Tests[0].Test.Name);
    }

    [Fact]
    public void RemoveInLayer_Writes_A_Remove_Op_And_Hides_The_Test()
    {
        var d = Definition();
        var vm = New(d);
        vm.SelectedTest = vm.Tests[1];
        vm.RemoveInLayerCommand.Execute(null);
        Assert.Equal(OverrideOp.Remove, Assert.Single(d.Overrides[0].Ops).Op);
        Assert.Single(vm.Tests);
        Assert.Equal(2, d.Tests.Count);
    }

    [Fact]
    public void Model_Layer_Is_Edited_Against_The_Make_Layer()
    {
        var d = Definition();
        var vm = New(d);
        vm.SelectedTest = vm.Tests[0];
        vm.Editor!.Name = "Make name";
        vm.NewMake = "Siemens";
        vm.NewModel = "Ysio";
        vm.AddLayerCommand.Execute(null);
        vm.SelectedTest = vm.Tests[0];
        Assert.Equal("Make name", vm.Editor!.BaseName);
        vm.Editor.Name = "Make name";
        Assert.Empty(d.Overrides[1].Ops);
    }

    [Fact]
    public void Editing_A_Test_Marks_Its_Row_As_Overridden_And_Keeps_The_Op_After_Reselecting()
    {
        var d = Definition();
        var vm = New(d);
        vm.SelectedTest = vm.Tests[0];
        Assert.Equal(ResolvedOrigin.Base, vm.Tests[0].Origin);
        vm.Editor!.LimitMax = "9";

        Assert.NotEqual(ResolvedOrigin.Base, vm.Tests[0].Origin);
        vm.SelectedTest = vm.Tests[1];
        vm.SelectedTest = vm.Tests[0];
        Assert.Equal("9", vm.Editor!.LimitMax);
        Assert.NotEqual(ResolvedOrigin.Base, vm.Tests[0].Origin);
        var op = Assert.Single(d.Overrides[0].Ops);
        Assert.Equal(OverrideOp.Patch, op.Op);
        Assert.Equal("5", d.Find("a")!.Limits!.Max);

        vm.Editor.LimitMax = "5";
        Assert.Empty(d.Overrides[0].Ops);
        Assert.Equal(ResolvedOrigin.Base, vm.Tests[0].Origin);
    }
}
