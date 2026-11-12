using Olympus_2.Models.Testing.Suites;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.Designer;

/// <summary>The Make and Model dropdowns of the Scope screen: models follow the make; Add To Resources reloads them.</summary>
public sealed class ScopeChoicesTests
{
    private static MakeModelChoices Choices() => new(new[] { ("GE", "Revolution EVO"), ("GE", "Optima"), ("Siemens", "go.Up") });

    private static ScopeViewModel New(SuiteDefinition d, Func<MakeModelChoices>? choices = null, Action<Action>? open = null)
        => new(d, () => { }, true, choices ?? Choices, open, "CT");

    [Fact]
    public void Models_are_filtered_by_the_selected_make()
    {
        var vm = New(new SuiteDefinition());
        Assert.Equal(new[] { "GE", "Siemens" }, vm.Makes);
        Assert.Equal(new[] { MakeModelChoices.AllModels }, vm.Models);

        vm.NewMake = "GE";
        Assert.Equal(new[] { MakeModelChoices.AllModels, "Optima", "Revolution EVO" }, vm.Models);
        vm.NewMake = "Siemens";
        Assert.Equal(new[] { MakeModelChoices.AllModels, "go.Up" }, vm.Models);
        Assert.Equal(MakeModelChoices.AllModels, vm.NewModel);
    }

    [Fact]
    public void All_models_makes_a_make_layer_and_a_model_makes_a_model_layer()
    {
        var d = new SuiteDefinition();
        var vm = New(d);
        vm.NewMake = "GE";
        vm.AddLayerCommand.Execute(null);
        vm.NewMake = "GE";
        vm.AppliesTo = ScopeViewModel.AppliesToModel;
        vm.NewModel = "Optima";
        vm.AddLayerCommand.Execute(null);
        Assert.Equal(2, d.Overrides.Count);
        Assert.Null(d.Overrides[0].Model);
        Assert.Equal("Optima", d.Overrides[1].Model);
        Assert.Equal("2 layers", vm.LayerCountText);
    }

    [Fact]
    public void Add_To_Resources_opens_the_editor_and_reloads_the_choices_after_it_saves()
    {
        var models = new List<(string, string)> { ("GE", "Optima") };
        Action? saved = null;
        var vm = New(new SuiteDefinition(), () => new MakeModelChoices(models), s => saved = s);
        Assert.True(vm.AddToResourcesCommand.CanExecute(null));
        vm.AddToResourcesCommand.Execute(null);
        Assert.NotNull(saved);
        models.Add(("Canon", "Aquilion"));
        saved!();
        Assert.Equal(new[] { "Canon", "GE" }, vm.Makes);
    }

    [Fact]
    public void Add_To_Resources_is_disabled_without_a_dialog_delegate()
        => Assert.False(New(new SuiteDefinition()).AddToResourcesCommand.CanExecute(null));

    [Fact]
    public void The_form_shows_until_a_layer_exists_and_Add_layer_reopens_it()
    {
        var d = new SuiteDefinition();
        var vm = New(d);
        Assert.True(vm.ShowForm);
        vm.NewMake = "GE";
        vm.AddLayerCommand.Execute(null);
        Assert.True(vm.ShowDetail);
        vm.ShowAddFormCommand.Execute(null);
        Assert.True(vm.ShowForm);
        vm.CancelAddLayerCommand.Execute(null);
        Assert.True(vm.ShowDetail);
    }
}
