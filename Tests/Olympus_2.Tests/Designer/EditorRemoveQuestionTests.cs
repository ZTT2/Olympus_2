using System.Text.RegularExpressions;
using Olympus_2.Models.Testing;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.Designer;

/// <summary>
/// Step 4.9c, review finding 12: a remove in the walkthrough editor asks first (the whole-draft Undo does not reach a library
/// test's walkthrough), and every command the page editor and walkthrough views ran before the redesign is still reachable.
/// </summary>
public class EditorRemoveQuestionTests
{
    private static WalkthroughEditorViewModel Editor(out TestWalkthrough walkthrough, out int[] changes)
    {
        walkthrough = new TestWalkthrough
        {
            Equipment = { "Phantom", "Meter" },
            Notes = { "Wear a lead apron" },
            ManufacturerNotes = { new ManufacturerNote { Make = "Siemens", Note = "Use the service mode" } },
            Steps = { new WalkthroughStep { Text = "Set up" }, new WalkthroughStep { Text = "Expose" } },
        };
        var counter = new int[1];
        changes = counter;
        return new WalkthroughEditorViewModel(walkthrough, () => counter[0]++);
    }

    [Fact]
    public void Remove_equipment_asks_and_Cancel_changes_nothing()
    {
        var editor = Editor(out var w, out var changes);
        editor.AskRemoveEquipmentCommand.Execute(editor.Equipment[0]);
        Assert.True(editor.IsConfirmingRemoveEquipment);
        Assert.Contains("Phantom", editor.RemoveConfirmText);
        Assert.Equal(2, w.Equipment.Count);
        editor.CancelRemoveCommand.Execute(null);
        Assert.False(editor.IsConfirmingRemoveEquipment);
        Assert.Equal(new[] { "Phantom", "Meter" }, w.Equipment);
        Assert.Equal(0, changes[0]);

        editor.AskRemoveEquipmentCommand.Execute(editor.Equipment[1]);
        editor.RemoveEquipmentCommand.Execute(editor.PendingEquipment);
        Assert.Equal(new[] { "Phantom" }, w.Equipment);
        Assert.False(editor.IsConfirmingRemoveEquipment);
        Assert.Equal(string.Empty, editor.RemoveConfirmText);
    }

    [Fact]
    public void Remove_note_manufacturer_note_and_step_ask_then_remove_with_the_same_commands()
    {
        var editor = Editor(out var w, out _);

        editor.AskRemoveNoteCommand.Execute(editor.Notes[0]);
        Assert.True(editor.IsConfirmingRemoveNote);
        editor.RemoveNoteCommand.Execute(editor.PendingNote);
        Assert.Empty(w.Notes);
        Assert.False(editor.IsConfirmingRemoveNote);

        editor.AskRemoveManufacturerNoteCommand.Execute(editor.ManufacturerNotes[0]);
        Assert.True(editor.IsConfirmingRemoveManufacturerNote);
        Assert.Contains("Siemens", editor.RemoveConfirmText);
        editor.RemoveManufacturerNoteCommand.Execute(editor.PendingManufacturerNote);
        Assert.Empty(w.ManufacturerNotes);

        editor.AskRemoveStepCommand.Execute(editor.Steps[1]);
        Assert.True(editor.IsConfirmingRemoveStep);
        Assert.Contains("step 2", editor.RemoveConfirmText);
        editor.RemoveStepCommand.Execute(editor.PendingStep);
        Assert.Single(w.Steps);
        Assert.Equal("Set up", w.Steps[0].Text);
        Assert.False(editor.IsConfirmingRemoveStep);
    }

    [Fact]
    public void Only_one_remove_question_is_open_at_a_time()
    {
        var editor = Editor(out _, out _);
        editor.AskRemoveEquipmentCommand.Execute(editor.Equipment[0]);
        editor.AskRemoveStepCommand.Execute(editor.Steps[0]);
        Assert.False(editor.IsConfirmingRemoveEquipment);
        Assert.Null(editor.PendingEquipment);
        Assert.True(editor.IsConfirmingRemoveStep);
    }

    [Fact]
    public void Remove_picture_asks_only_for_a_step_with_a_picture()
    {
        var editor = Editor(out var w, out _);
        editor.AskRemovePictureCommand.Execute(editor.Steps[0]);       // no picture: nothing to ask
        Assert.False(editor.IsConfirmingRemovePicture);
        w.Steps[0].Caption = "Caption";
        editor.RemovePictureCommand.Execute(editor.Steps[0]);
        Assert.Null(w.Steps[0].Caption);                               // the answer runs the step's RemoveImage
    }

    // ----- every command bound before the redesign is still bound (grep of Command="{Binding and Click=" taken before editing) -----

    private static readonly Dictionary<string, string[]> Before = new()
    {
        ["PageEditorView.axaml"] =
        [
            "OnAddCell", "OnAddColumn", "OnAddImportMapping", "OnAddItem", "OnAddOpenTable", "OnAddRowLabel", "OnAddTable", "OnRemoveCell",
            "OnRemoveColumn", "OnRemoveImportMapping", "OnRemoveItem", "OnRemoveRowLabel", "OnRemoveTable", "OnRevertCell", "OnRevertColumn",
            "OnRevertPage", "OnRevertRemoved", "OnRevertTable",
        ],
        ["InputPagePanel.axaml"] = ["AddInputPageCommand", "EditSharedPageCommand", "RemoveOwnedPageCommand"],
        ["InputPagesScreen.axaml"] =
        [
            "AddInputPageCommand", "BackToSuiteCommand", "CancelRemoveCommand", "ConfirmRemoveCommand", "DuplicateCommand", "MakeOwnedByCommand",
            "MakeSharedCommand", "OpenCommand", "OpenProblemsCommand", "RemoveCommand", "RevertToBaseCommand",
        ],
        ["WalkthroughOverviewPanel.axaml"] =
        [
            "AddEquipmentCommand", "AddManufacturerNoteCommand", "AddNoteCommand", "MoveEquipmentDownCommand", "MoveEquipmentUpCommand",
            "MoveNoteDownCommand", "MoveNoteUpCommand", "RemoveEquipmentCommand", "RemoveManufacturerNoteCommand", "RemoveNoteCommand",
        ],
        ["WalkthroughStepsPanel.axaml"] =
        [
            "AddStepCommand", "OnPickPictureClick", "OnRemovePictureClick", "DuplicateStepCommand", "MoveStepDownCommand", "MoveStepUpCommand",
            "RemoveStepCommand",
        ],
    };

    /// <summary>Click handlers that moved into a card menu (built in PageEditorView.axaml.cs) or behind a remove question: the command that replaces each.</summary>
    private static readonly Dictionary<string, (string File, string Command)> Moved = new()
    {
        ["OnAddColumn"] = ("PageEditorView.axaml.cs", "AddColumnOfKindCommand"),
        ["OnAddImportMapping"] = ("PageEditorView.axaml.cs", "AddMeterFileMappingCommand"),
        ["OnRemoveImportMapping"] = ("PageEditorView.axaml.cs", "RemoveMeterFileMappingCommand"),
        ["OnRemoveTable"] = ("PageEditorView.axaml.cs", "RemoveTableCommand"),
        ["OnRevertTable"] = ("PageEditorView.axaml.cs", "RevertTableToBaseCommand"),
        ["OnRevertColumn"] = ("PageEditorView.axaml.cs", "RevertColumnToBaseCommand"),
        ["OnRevertCell"] = ("PageEditorView.axaml.cs", "RevertCellToBaseCommand"),
        ["OnRemoveCell"] = ("PageEditorView.axaml.cs", "RemoveCellCommand"),
        ["OnRemovePictureClick"] = ("WalkthroughStepsPanel.axaml", "RemovePictureCommand"),
    };

    private static string RepoRoot()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "Olympus_2.sln"))) folder = folder.Parent;
        Assert.True(folder is not null, "Olympus_2.sln was not found above the test output folder");
        return folder!.FullName;
    }

    [Fact]
    public void Every_command_bound_before_the_redesign_is_still_bound()
    {
        var designer = Path.Combine(RepoRoot(), "Views", "Designer");
        string Text(string file) => File.ReadAllText(Path.Combine(designer, file));
        var missing = new List<string>();
        foreach (var (file, names) in Before)
        {
            var text = Text(file);
            foreach (var name in names)
            {
                var bound = name.StartsWith("On", StringComparison.Ordinal)
                    ? Regex.IsMatch(text, "Click=\"" + name + "\"")
                    : Regex.IsMatch(text, "Command=\"\\{Binding [^\"]*\\b" + name + "\\}\"");
                if (bound) continue;
                if (Moved.TryGetValue(name, out var moved) && Text(moved.File).Contains(moved.Command, StringComparison.Ordinal)) continue;
                missing.Add(file + ": " + name);
            }
        }
        Assert.True(missing.Count == 0, "No longer bound: " + string.Join(", ", missing));
    }
}
