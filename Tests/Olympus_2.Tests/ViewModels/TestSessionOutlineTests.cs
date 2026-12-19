using Avalonia.Headless.XUnit;
using Olympus_2.Models.Testing;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.Integration;
using Olympus_2.ViewModels;
using ShadUI;
using Xunit;

namespace Olympus_2.Tests.ViewModels;

/// <summary>Collapsible left outline rail on the Tests tab of <see cref="TestSessionEditorViewModel"/>.</summary>
public class TestSessionOutlineTests
{
    [AvaloniaFact]
    public void Outline_rail_starts_open_toggles_and_switches_sections()
    {
        using var db = TestDatabase.Create();
        TestEnvironment.UseInvariantNumbers();
        var (site, unit) = db.AddSiteAndUnit();
        var editor = new TestSessionEditorViewModel(new DialogManager(), site, unit, TestProtocolService.For(unit.Modality)!);

        Assert.True(editor.IsOutlineOpen);
        editor.ToggleOutlineCommand.Execute(null);
        Assert.False(editor.IsOutlineOpen);
        editor.ToggleOutlineCommand.Execute(null);
        Assert.True(editor.IsOutlineOpen);

        editor.IsSideBySide = true;
        Assert.False(editor.IsOutlineOpen);
        editor.ToggleOutlineCommand.Execute(null);
        Assert.True(editor.IsOutlineOpen);
        editor.IsSideBySide = false;
        Assert.True(editor.IsOutlineOpen);

        if (editor.TestGroups.Count > 1)
        {
            var second = editor.TestGroups[1];
            second.SelectCommand.Execute(null);
            Assert.Same(second, editor.SelectedGroup);
            Assert.False(editor.IsDataEntrySelected);
        }
    }
}
