using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models.Testing;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.Integration;
using Olympus_2.ViewModels;
using ShadUI;

namespace Olympus_2.Tests.ViewModels;

/// <summary>WP-03d review: the testing dialog checks a retest link before it saves, so a refused link saves nothing.</summary>
public class RetestLinkEditorTests
{
    [AvaloniaFact]
    public void A_retest_of_another_units_test_is_refused_before_anything_is_saved()
    {
        using var db = TestDatabase.Create();
        TestEnvironment.UseInvariantNumbers();
        var (site, unit) = db.AddSiteAndUnit();
        var (_, other) = db.AddSiteAndUnit("Other Site", "SN-OTHER");
        var original = TestManager.GetSession(TestingTestData.CompleteSession(other, DateTime.Today.AddDays(-3), scale: 3.0).Id!.Value)!;
        var editor = new TestSessionEditorViewModel(new DialogManager(), site, unit, TestProtocolService.For(unit.Modality)!, retestOf: original);
        foreach (var input in editor.Tests.SelectMany(t => t.Inputs))
            input.Value = input.IsChecklist ? TestStatus.ItemPass : (input.Input.Nominal ?? 1).ToString(System.Globalization.CultureInfo.InvariantCulture);

        editor.CompleteCommand.Execute(null);

        Assert.True(editor.HasValidationMessage);
        Assert.Empty(TestManager.GetSessions(unit.id!.Value));
        Assert.All(TestIssues.Get(other.id!.Value), i => Assert.Null(i.RetestSessionId));
    }
}
