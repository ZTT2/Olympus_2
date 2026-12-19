using System.Linq;
using System.Text.Json.Nodes;
using Avalonia.Headless.XUnit;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Tests.TestSupport;
using Olympus_2.ViewModels;
using Xunit;

namespace Olympus_2.Tests.Designer;

/// <summary>Inline manufacturer override switcher and Base vs. Override diff on the Tests and Outline screen (CHG-013).</summary>
public sealed class InlineOverrideDiffTests : AdminDatabaseTests
{
    [AvaloniaFact]
    public void Viewing_as_defaults_to_base_switches_to_override_layer_and_reverts_override()
    {
        using var page = new TestSuitesViewModel();
        var definition = new SuiteDefinition
        {
            Tests =
            [
                new SuiteTest
                {
                    Id = "kvp",
                    Name = "kVp Accuracy",
                    Limits = new SuiteLimits { Max = "5" }
                }
            ],
            Overrides =
            [
                new OverrideLayer
                {
                    Make = "GE",
                    Model = "Revolution Apex",
                    Ops =
                    [
                        new OverrideOp
                        {
                            Op = OverrideOp.Patch,
                            Id = "kvp",
                            Set = new JsonObject { ["limits"] = new JsonObject { ["max"] = "4" } }
                        }
                    ]
                }
            ]
        };
        var scope = new ScopeViewModel(definition, () => { }, canEdit: true);
        page.Scope = scope;

        Assert.False(page.IsViewingOverrideLayer);
        Assert.Equal("Base", page.SelectedViewingScope?.Label);
        Assert.True(page.HasOverrideLayers);
        Assert.Equal(new[] { "Base", "GE · Revolution Apex" }, page.ViewingScopes.Select(v => v.Label));

        var layerOption = page.ViewingScopes[1];
        page.SelectedViewingScope = layerOption;
        Assert.True(page.IsViewingOverrideLayer);
        Assert.Same(layerOption.Layer, scope.SelectedLayer);

        scope.SelectedTest = scope.Tests.Single(t => t.Test.Id == "kvp");
        Assert.True(scope.HasComparison);
        Assert.Contains(scope.Comparison.Rows, r => r.IsChanged);

        scope.RevertToBaseCommand.Execute(null);
        Assert.DoesNotContain(scope.Comparison.Rows, r => r.IsChanged);

        page.SelectedViewingScope = page.ViewingScopes[0];
        Assert.False(page.IsViewingOverrideLayer);
    }
}
