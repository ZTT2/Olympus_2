using System.Linq;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.Designer;

/// <summary>A layer scope as an <see cref="IPageScope"/>: page ops derived against the page below the layer and written into the layer.</summary>
public sealed class ScopePageTests
{
    private static SuiteDefinition Definition() => new()
    {
        Tests = { new() { Id = "a", Name = "A", Formula = "mean({data.p.t.x})" } },
        Pages =
        {
            new()
            {
                Id = "p", Name = "Shared",
                Tables = { new() { Id = "t", Rows = new() { Labels = new() { "A" } }, Columns = { new() { Id = "x", Label = "Reading" }, new() { Id = "y", Label = "Other" } } } }
            }
        }
    };

    private static (SuiteDefinition Definition, ScopeViewModel Scope) New()
    {
        var d = Definition();
        var vm = new ScopeViewModel(d, () => { });
        vm.NewMake = "Siemens";
        vm.AddLayerCommand.Execute(null);
        return (d, vm);
    }

    [Fact]
    public void Editing_A_Column_Writes_One_PatchPage()
    {
        var (d, vm) = New();
        Assert.True(vm.IsLayer);
        Assert.Equal(PageOrigin.Base, Assert.Single(vm.Pages).Origin);
        var edited = TestPageCopier.Clone(vm.BasePage("p")!);
        edited.Tables[0].Columns[0].Label = "Changed";
        vm.Write("p", edited);
        var op = Assert.Single(d.Overrides[0].Ops);
        Assert.Equal(OverrideOp.PatchPage, op.Op);
        Assert.Equal("p", op.Id);
        Assert.Equal(PageOrigin.MakeLayer, Assert.Single(vm.Pages).Origin);
        Assert.Equal("Reading", d.Pages[0].Tables[0].Columns[0].Label);
    }

    [Fact]
    public void Add_And_Remove_Write_AddPage_And_RemovePage()
    {
        var (d, vm) = New();
        vm.Write("q", new SuitePage { Id = "q", Name = "Added" });
        Assert.Equal(OverrideOp.AddPage, Assert.Single(d.Overrides[0].Ops).Op);
        Assert.Equal(new[] { "p", "q" }, vm.Pages.Select(p => p.Page.Id));
        Assert.Equal(PageOrigin.AddedInLayer, vm.Pages[1].Origin);

        vm.Write("q", null);
        Assert.Empty(d.Overrides[0].Ops);

        vm.Write("p", null);
        var op = Assert.Single(d.Overrides[0].Ops);
        Assert.Equal(OverrideOp.RemovePage, op.Op);
        Assert.Equal(PageOrigin.RemovedInLayer, Assert.Single(vm.Pages).Origin);
    }

    [Fact]
    public void Revert_Restores_A_Removed_Page_And_A_Page_Still_Read_Gives_F218()
    {
        var (d, vm) = New();
        vm.Write("p", null);
        var f218 = Assert.Single(SuiteValidator.Validate(d), p => p.Code == "F218");
        Assert.Equal("Siemens", f218.Scope);
        Assert.Equal("a", f218.TestId);

        vm.Write("p", TestPageCopier.Clone(vm.BasePage("p")!));
        Assert.Empty(d.Overrides[0].Ops);
        Assert.Equal(PageOrigin.Base, Assert.Single(vm.Pages).Origin);
        Assert.DoesNotContain(SuiteValidator.Validate(d), p => p.Code == "F218");
    }
}
