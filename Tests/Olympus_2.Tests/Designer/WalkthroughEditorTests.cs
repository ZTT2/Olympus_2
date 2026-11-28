using System.Text.RegularExpressions;
using Olympus_2.Data;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.ViewModels;
using SkiaSharp;

namespace Olympus_2.Tests.Designer;

/// <summary>The walkthrough editor view models: steps (add, duplicate, remove, move), step images, equipment, notes and manufacturer notes.</summary>
public sealed class WalkthroughEditorTests : IDisposable
{
    // Each test uses its own image folder under the throw-away test Assets folder.
    private readonly string _subfolder = "TestSuites/images-test-" + Guid.NewGuid().ToString("N");
    private readonly ContentImageStore _store;
    private int _changedCalls;

    public WalkthroughEditorTests() => _store = new ContentImageStore(_subfolder);

    public void Dispose()
    {
        // Each step reads its picture file on the thread pool; wait for those reads (pure pool work) so none still holds a file.
        foreach (var editor in _editors) editor.PoolReads.Wait(TimeSpan.FromSeconds(10));
        var folder = FolderPath();
        if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
    }

    private readonly List<WalkthroughEditorViewModel> _editors = new();

    private string FolderPath() => Path.Combine(GlobalConfig.assetsRoot, _subfolder.Replace('/', Path.DirectorySeparatorChar));

    private string[] FilesInFolder() => Directory.Exists(FolderPath()) ? Directory.GetFiles(FolderPath()) : Array.Empty<string>();

    private static byte[] Png(int width, int height, SKColor? color = null)
    {
        using var bitmap = new SKBitmap(width, height);
        bitmap.Erase(color ?? new SKColor(30, 90, 160));
        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Png, 90);
        return data.ToArray();
    }

    private WalkthroughEditorViewModel Editor(TestWalkthrough? walkthrough = null, WalkthroughEditorContext? context = null)
    {
        _changedCalls = 0;
        var editor = new WalkthroughEditorViewModel(
            walkthrough ?? new TestWalkthrough(),
            () => _changedCalls++,
            context ?? new WalkthroughEditorContext { ImageStore = _store });
        _editors.Add(editor);
        return editor;
    }

    private static TestWalkthrough WithSteps(params string[] texts)
    {
        var w = new TestWalkthrough();
        foreach (var t in texts) w.Steps.Add(WalkthroughStep.From(t));
        return w;
    }

    /// <summary>The model's step texts and the view-model step texts and numbers must always agree.</summary>
    private static void AssertInSync(WalkthroughEditorViewModel editor, params string[] expectedTexts)
    {
        Assert.Equal(expectedTexts, editor.Walkthrough.Steps.Select(s => s.Text ?? string.Empty));
        Assert.Equal(expectedTexts, editor.Steps.Select(s => s.Text));
        Assert.Equal(Enumerable.Range(1, expectedTexts.Length), editor.Steps.Select(s => s.Number));
        for (var i = 0; i < editor.Steps.Count; i++)
            Assert.Same(editor.Walkthrough.Steps[i], editor.Steps[i].Step);
        Assert.Equal(expectedTexts.Length > 0, editor.HasSteps);
    }

    // ------------------------------------------------------------------ loading

    [Fact]
    public void The_editor_shows_what_the_walkthrough_already_holds()
    {
        var w = WithSteps("one", "two");
        w.Purpose = "Check the output";
        w.Equipment.Add("Dosimeter");
        w.Notes.Add("Warm up first");
        w.ManufacturerNotes.Add(new ManufacturerNote { Make = "Hologic", Model = "Selenia", Note = "Use the service mode" });

        var editor = Editor(w);

        Assert.Equal("Check the output", editor.Purpose);
        Assert.Equal(new[] { "Dosimeter" }, editor.Equipment.Select(r => r.Text));
        Assert.Equal(new[] { "Warm up first" }, editor.Notes.Select(r => r.Text));
        var row = Assert.Single(editor.ManufacturerNotes);
        Assert.Equal("Hologic", row.Make);
        Assert.Equal("Selenia", row.ModelText);
        Assert.Equal("Use the service mode", row.Note);
        AssertInSync(editor, "one", "two");
        Assert.Same(editor.Steps[0], editor.SelectedStep);
        Assert.Equal("2 steps", editor.StepCountText);
        Assert.Equal(0, _changedCalls);
    }

    [Fact]
    public void An_empty_walkthrough_has_no_steps_and_no_selection()
    {
        var editor = Editor();

        Assert.False(editor.HasSteps);
        Assert.False(editor.HasSelectedStep);
        Assert.Null(editor.SelectedStep);
        Assert.Equal("No steps", editor.StepCountText);
        Assert.Equal(string.Empty, editor.Purpose);
    }

    [Fact]
    public void Purpose_and_step_text_store_null_when_blank()
    {
        var editor = Editor(WithSteps("one"));

        editor.Purpose = "  ";
        editor.Steps[0].Text = "";

        Assert.Null(editor.Walkthrough.Purpose);
        Assert.Null(editor.Walkthrough.Steps[0].Text);

        editor.Purpose = "Line one\nLine two";
        editor.Steps[0].Text = "Do this";
        Assert.Equal("Line one\nLine two", editor.Walkthrough.Purpose);
        Assert.Equal("Do this", editor.Walkthrough.Steps[0].Text);
    }

    // ------------------------------------------------------------------ steps

    [Fact]
    public void Add_step_appends_an_empty_step_and_selects_it()
    {
        var editor = Editor(WithSteps("one"));

        editor.AddStepCommand.Execute(null);

        AssertInSync(editor, "one", "");
        Assert.Same(editor.Steps[1], editor.SelectedStep);
        Assert.Equal("2 steps", editor.StepCountText);
        Assert.Equal(1, _changedCalls);
    }

    [Fact]
    public void Add_step_at_inserts_between_cards_and_limits_the_position()
    {
        var editor = Editor(WithSteps("one", "two"));

        var inserted = editor.AddStepAt(1);
        Assert.Same(editor.Steps[1], inserted);
        AssertInSync(editor, "one", "", "two");

        editor.AddStepAt(99);
        editor.AddStepAt(-5);
        AssertInSync(editor, "", "one", "", "two", "");
        Assert.Equal(3, _changedCalls);
    }

    [Fact]
    public void Duplicate_copies_text_image_and_caption_inserts_after_the_original_and_selects_the_copy()
    {
        var w = WithSteps("one", "two");
        w.Steps[0].Image = _subfolder + "/" + new string('a', 32) + ".png";
        w.Steps[0].Caption = "The setup";
        var editor = Editor(w);

        editor.SelectedStep = editor.Steps[0];
        editor.DuplicateStepCommand.Execute(null);

        AssertInSync(editor, "one", "one", "two");
        var copy = editor.Walkthrough.Steps[1];
        Assert.NotSame(w.Steps[0], copy);
        Assert.Equal(w.Steps[0].Image, copy.Image);
        Assert.Equal("The setup", copy.Caption);
        Assert.Same(editor.Steps[1], editor.SelectedStep);

        // editing the copy leaves the original alone
        editor.Steps[1].Caption = "Changed";
        Assert.Equal("The setup", editor.Walkthrough.Steps[0].Caption);
        Assert.Equal(2, _changedCalls);   // duplicate + caption edit
    }

    [Fact]
    public void Duplicate_with_no_selection_does_nothing()
    {
        var editor = Editor();

        editor.DuplicateStepCommand.Execute(null);

        Assert.Empty(editor.Steps);
        Assert.Empty(editor.Walkthrough.Steps);
        Assert.Equal(0, _changedCalls);
    }

    [Fact]
    public void Remove_step_keeps_the_lists_and_numbers_right_and_selects_a_neighbour()
    {
        var editor = Editor(WithSteps("one", "two", "three"));
        editor.SelectedStep = editor.Steps[1];

        editor.RemoveStepCommand.Execute(null);

        AssertInSync(editor, "one", "three");
        Assert.Same(editor.Steps[1], editor.SelectedStep);   // the step that followed

        editor.RemoveStepCommand.Execute(editor.Steps[1]);
        AssertInSync(editor, "one");
        Assert.Same(editor.Steps[0], editor.SelectedStep);

        editor.RemoveStepCommand.Execute(null);
        AssertInSync(editor);
        Assert.Null(editor.SelectedStep);
        Assert.False(editor.HasSelectedStep);
        Assert.Equal("No steps", editor.StepCountText);
        Assert.Equal(3, _changedCalls);
    }

    [Fact]
    public void Removing_a_step_that_is_not_selected_keeps_the_selection()
    {
        var editor = Editor(WithSteps("one", "two", "three"));
        editor.SelectedStep = editor.Steps[2];

        editor.RemoveStepCommand.Execute(editor.Steps[0]);

        AssertInSync(editor, "two", "three");
        Assert.Same(editor.Steps[1], editor.SelectedStep);
    }

    [Fact]
    public void Move_step_up_and_down_reorder_both_lists_and_renumber()
    {
        var editor = Editor(WithSteps("one", "two", "three"));
        editor.SelectedStep = editor.Steps[2];
        var moved = editor.SelectedStep;

        editor.MoveStepUpCommand.Execute(null);
        AssertInSync(editor, "one", "three", "two");
        Assert.Same(moved, editor.SelectedStep);

        editor.MoveStepUpCommand.Execute(null);
        AssertInSync(editor, "three", "one", "two");

        editor.MoveStepUpCommand.Execute(null);   // already first: nothing happens
        AssertInSync(editor, "three", "one", "two");
        Assert.Equal(2, _changedCalls);

        editor.MoveStepDownCommand.Execute(null);
        AssertInSync(editor, "one", "three", "two");
        editor.MoveStepDownCommand.Execute(null);
        editor.MoveStepDownCommand.Execute(null);   // already last: nothing happens
        AssertInSync(editor, "one", "two", "three");
        Assert.Equal(4, _changedCalls);
        Assert.Same(moved, editor.SelectedStep);
    }

    [Fact]
    public void Move_step_drag_reorder_puts_the_step_at_the_target_position()
    {
        var editor = Editor(WithSteps("one", "two", "three", "four"));

        editor.MoveStep(0, 2);
        AssertInSync(editor, "two", "three", "one", "four");

        editor.MoveStep(3, 0);
        AssertInSync(editor, "four", "two", "three", "one");

        editor.MoveStep(1, 1);    // same place
        editor.MoveStep(-1, 2);   // not a step
        editor.MoveStep(9, 2);    // not a step
        AssertInSync(editor, "four", "two", "three", "one");

        editor.MoveStep(0, 99);   // limited to the last place
        AssertInSync(editor, "two", "three", "one", "four");
        Assert.Equal(3, _changedCalls);
    }

    // ------------------------------------------------------------------ step images

    [Fact]
    public async Task Setting_a_picture_stores_it_under_the_images_folder_and_names_it_on_the_step()
    {
        var editor = Editor(WithSteps("one"));
        var step = editor.Steps[0];

        await step.SetImageFromBytesAsync(Png(200, 100), TestContext.Current.CancellationToken);

        Assert.NotNull(step.ImagePath);
        Assert.Matches("^" + Regex.Escape(_subfolder) + "/[0-9a-f]{32}\\.png$", step.ImagePath!);
        Assert.Equal(step.ImagePath, editor.Walkthrough.Steps[0].Image);
        Assert.True(step.HasImage);
        Assert.False(step.ImageMissing);
        Assert.False(step.IsImageLoading);
        Assert.True(_store.Exists(step.ImagePath));   // written before the step names it
        await step.LoadImageBytesAsync();
        Assert.Equal(_store.ReadBytes(step.ImagePath), step.ImageBytes);
        Assert.Equal(1, _changedCalls);
    }

    [Fact]
    public async Task A_picture_stored_in_the_default_images_folder_has_the_images_path_form()
    {
        // No store in the context: the editor uses the TestSuites/images store. A colour no other test uses keeps this test's file its own.
        var editor = Editor(WithSteps("one"), new WalkthroughEditorContext());
        var step = editor.Steps[0];

        await step.SetImageFromBytesAsync(Png(37, 23, new SKColor(251, 3, 77)), TestContext.Current.CancellationToken);

        try
        {
            Assert.Matches("^TestSuites/images/[0-9a-f]{32}\\.png$", step.ImagePath!);
        }
        finally
        {
            await editor.PoolReads;   // the step reads its new picture file on the pool; let that finish before deleting it
            var file = editor.ImageStore.Resolve(step.ImagePath);
            if (file is not null) File.Delete(file);
        }
    }

    [Fact]
    public async Task The_same_picture_twice_gives_one_path_and_one_file()
    {
        var editor = Editor(WithSteps("one", "two"));
        var bytes = Png(120, 80);

        await editor.Steps[0].SetImageFromBytesAsync(bytes, TestContext.Current.CancellationToken);
        await editor.Steps[1].SetImageFromBytesAsync(bytes, TestContext.Current.CancellationToken);

        Assert.Equal(editor.Steps[0].ImagePath, editor.Steps[1].ImagePath);
        Assert.Single(FilesInFolder());

        // replacing a step's picture with the same bytes is not a change
        var before = _changedCalls;
        await editor.Steps[0].SetImageFromBytesAsync(bytes, TestContext.Current.CancellationToken);
        Assert.Equal(before, _changedCalls);
    }

    [Fact]
    public async Task Replacing_a_picture_gives_the_step_the_new_path()
    {
        var editor = Editor(WithSteps("one"));
        var step = editor.Steps[0];

        await step.SetImageFromBytesAsync(Png(100, 100, new SKColor(200, 0, 0)), TestContext.Current.CancellationToken);
        var first = step.ImagePath;
        await step.SetImageFromBytesAsync(Png(100, 100, new SKColor(0, 200, 0)), TestContext.Current.CancellationToken);

        Assert.NotNull(first);
        Assert.NotEqual(first, step.ImagePath);
        Assert.Equal(step.ImagePath, editor.Walkthrough.Steps[0].Image);
        Assert.Equal(2, FilesInFolder().Length);   // files are never overwritten or edited
    }

    [Fact]
    public async Task Unreadable_bytes_change_nothing_and_report_the_picture_rejected()
    {
        var editor = Editor(WithSteps("one"));
        var step = editor.Steps[0];
        await step.SetImageFromBytesAsync(Png(60, 60), TestContext.Current.CancellationToken);
        var stored = step.ImagePath;
        step.Caption = "Keep me";
        var before = _changedCalls;

        var fromStep = new List<string>();
        var fromEditor = new List<string>();
        step.ImageRejected += fromStep.Add;
        editor.ImageRejected += fromEditor.Add;

        await step.SetImageFromBytesAsync(new byte[] { 1, 2, 3, 4, 5 }, TestContext.Current.CancellationToken);
        await step.SetImageFromBytesAsync(Array.Empty<byte>(), TestContext.Current.CancellationToken);

        Assert.Equal(stored, step.ImagePath);
        Assert.Equal("Keep me", step.Caption);
        Assert.Equal(before, _changedCalls);
        Assert.False(step.IsImageLoading);
        Assert.Equal(2, fromStep.Count);
        Assert.Equal(2, fromEditor.Count);
        Assert.Equal("That picture could not be added: it is not a readable image or is over 20 MB.", fromStep[0]);
        Assert.Single(FilesInFolder());
    }

    [Fact]
    public async Task A_picture_over_20_MB_is_rejected()
    {
        var editor = Editor(WithSteps("one"));
        var rejected = 0;
        editor.ImageRejected += _ => rejected++;

        await editor.Steps[0].SetImageFromBytesAsync(new byte[ContentImageStore.MaxSourceBytes + 1], TestContext.Current.CancellationToken);

        Assert.Null(editor.Steps[0].ImagePath);
        Assert.Equal(1, rejected);
        Assert.Equal(0, _changedCalls);
        Assert.Empty(FilesInFolder());
    }

    [Fact]
    public async Task Remove_image_clears_the_picture_and_the_caption()
    {
        var editor = Editor(WithSteps("one"));
        var step = editor.Steps[0];
        await step.SetImageFromBytesAsync(Png(50, 50), TestContext.Current.CancellationToken);
        step.Caption = "The set-up";
        var before = _changedCalls;

        step.RemoveImage();

        Assert.Null(editor.Walkthrough.Steps[0].Image);
        Assert.Null(editor.Walkthrough.Steps[0].Caption);
        Assert.Null(step.ImagePath);
        Assert.Equal(string.Empty, step.Caption);
        Assert.False(step.HasImage);
        await step.LoadImageBytesAsync();
        Assert.Null(step.ImageBytes);
        Assert.Equal(before + 1, _changedCalls);

        step.RemoveImage();   // nothing left to remove
        Assert.Equal(before + 1, _changedCalls);
    }

    [Fact]
    public async Task The_caption_box_shows_only_when_there_is_a_picture()
    {
        var editor = Editor(WithSteps("one"));
        var step = editor.Steps[0];
        var raised = new List<string>();
        step.PropertyChanged += (_, e) => raised.Add(e.PropertyName!);

        Assert.False(step.HasImage);
        Assert.False(step.IsCaptionVisible);

        await step.SetImageFromBytesAsync(Png(40, 40), TestContext.Current.CancellationToken);
        Assert.True(step.HasImage);
        Assert.True(step.IsCaptionVisible);
        Assert.Contains(nameof(step.IsCaptionVisible), raised);
        Assert.Contains(nameof(step.ImagePath), raised);

        step.RemoveImage();
        Assert.False(step.IsCaptionVisible);
    }

    [Fact]
    public void Caption_stores_null_when_blank()
    {
        var w = WithSteps("one");
        w.Steps[0].Image = _subfolder + "/" + new string('b', 32) + ".png";
        var editor = Editor(w);

        editor.Steps[0].Caption = "Seen from the side";
        Assert.Equal("Seen from the side", w.Steps[0].Caption);
        editor.Steps[0].Caption = " ";
        Assert.Null(w.Steps[0].Caption);
    }

    [Fact]
    public async Task Image_missing_is_true_for_a_stored_path_whose_file_does_not_exist()
    {
        var w = WithSteps("no picture", "gone", "there");
        w.Steps[1].Image = _subfolder + "/" + new string('c', 32) + ".png";
        var editor = Editor(w);
        await editor.Steps[2].SetImageFromBytesAsync(Png(30, 30), TestContext.Current.CancellationToken);

        Assert.False(editor.Steps[0].ImageMissing);
        Assert.True(editor.Steps[1].ImageMissing);
        Assert.True(editor.Steps[1].HasImage);
        await editor.Steps[1].LoadImageBytesAsync();
        Assert.Null(editor.Steps[1].ImageBytes);
        Assert.False(editor.Steps[2].ImageMissing);
    }

    [Fact]
    public async Task A_picture_is_in_the_store_before_the_step_names_it()
    {
        var editor = Editor(WithSteps("one"));
        var step = editor.Steps[0];
        string? existedWhenNamed = null;
        step.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(step.ImagePath)) existedWhenNamed = _store.Exists(step.ImagePath) ? "yes" : "no";
        };

        await step.SetImageFromBytesAsync(Png(64, 48), TestContext.Current.CancellationToken);

        Assert.Equal("yes", existedWhenNamed);
    }

    // ------------------------------------------------------------------ equipment and notes

    [Fact]
    public void Equipment_rows_add_edit_remove_and_reorder_write_through()
    {
        var w = new TestWalkthrough();
        var editor = Editor(w);

        editor.AddEquipmentCommand.Execute(null);
        editor.AddEquipmentCommand.Execute(null);
        editor.AddEquipmentCommand.Execute(null);
        Assert.Equal(new[] { "", "", "" }, w.Equipment);

        editor.Equipment[0].Text = "Dosimeter";
        editor.Equipment[1].Text = "Phantom";
        editor.Equipment[2].Text = "Ruler";
        Assert.Equal(new[] { "Dosimeter", "Phantom", "Ruler" }, w.Equipment);

        editor.MoveEquipmentUpCommand.Execute(editor.Equipment[2]);
        Assert.Equal(new[] { "Dosimeter", "Ruler", "Phantom" }, w.Equipment);
        Assert.Equal(w.Equipment, editor.Equipment.Select(r => r.Text));

        editor.MoveEquipmentDownCommand.Execute(editor.Equipment[0]);
        Assert.Equal(new[] { "Ruler", "Dosimeter", "Phantom" }, w.Equipment);

        editor.MoveEquipmentUpCommand.Execute(editor.Equipment[0]);     // already first
        editor.MoveEquipmentDownCommand.Execute(editor.Equipment[2]);   // already last
        Assert.Equal(new[] { "Ruler", "Dosimeter", "Phantom" }, w.Equipment);

        // an edit after a move lands at the row's new place
        editor.Equipment[1].Text = "Electrometer";
        Assert.Equal(new[] { "Ruler", "Electrometer", "Phantom" }, w.Equipment);

        editor.RemoveEquipmentCommand.Execute(editor.Equipment[0]);
        Assert.Equal(new[] { "Electrometer", "Phantom" }, w.Equipment);
        Assert.Equal(w.Equipment, editor.Equipment.Select(r => r.Text));
    }

    [Fact]
    public void Notes_rows_add_edit_remove_and_reorder_write_through()
    {
        var w = new TestWalkthrough();
        w.Notes.Add("first");
        w.Notes.Add("second");
        var editor = Editor(w);

        editor.AddNoteCommand.Execute(null);
        editor.Notes[2].Text = "third";
        Assert.Equal(new[] { "first", "second", "third" }, w.Notes);

        editor.MoveNoteDownCommand.Execute(editor.Notes[0]);
        Assert.Equal(new[] { "second", "first", "third" }, w.Notes);
        editor.MoveNoteUpCommand.Execute(editor.Notes[2]);
        Assert.Equal(new[] { "second", "third", "first" }, w.Notes);
        Assert.Equal(w.Notes, editor.Notes.Select(r => r.Text));

        editor.RemoveNoteCommand.Execute(editor.Notes[1]);
        Assert.Equal(new[] { "second", "first" }, w.Notes);
        Assert.Equal(w.Notes, editor.Notes.Select(r => r.Text));

        // equipment is untouched
        Assert.Empty(w.Equipment);
    }

    // ------------------------------------------------------------------ manufacturer notes

    private static WalkthroughEditorContext Makes() => new()
    {
        KnownMakes = new[] { "Hologic", "GE", "Siemens" },
        ModelsForMake = make => make switch
        {
            "Hologic" => new[] { "Selenia", "3Dimensions" },
            "GE" => new[] { "Senographe Pristina" },
            _ => Array.Empty<string>()
        }
    };

    [Fact]
    public void Manufacturer_notes_add_and_remove_keep_the_model_list_in_step()
    {
        var w = new TestWalkthrough();
        var editor = Editor(w, Makes());

        editor.AddManufacturerNoteCommand.Execute(null);
        editor.AddManufacturerNoteCommand.Execute(null);
        Assert.Equal(2, w.ManufacturerNotes.Count);
        Assert.Same(w.ManufacturerNotes[1], editor.ManufacturerNotes[1].Entry);

        editor.ManufacturerNotes[0].Make = "Hologic";
        editor.ManufacturerNotes[1].Make = "GE";
        editor.ManufacturerNotes[1].Note = "Use the gantry button";
        Assert.Equal("GE", w.ManufacturerNotes[1].Make);
        Assert.Equal("Use the gantry button", w.ManufacturerNotes[1].Note);

        editor.RemoveManufacturerNoteCommand.Execute(editor.ManufacturerNotes[0]);
        var left = Assert.Single(w.ManufacturerNotes);
        Assert.Equal("GE", left.Make);
        Assert.Same(left, Assert.Single(editor.ManufacturerNotes).Entry);
    }

    [Fact]
    public void All_models_is_shown_for_no_model_and_stores_null()
    {
        var w = new TestWalkthrough();
        w.ManufacturerNotes.Add(new ManufacturerNote { Make = "Hologic", Model = null, Note = "x" });
        var editor = Editor(w, Makes());
        var row = editor.ManufacturerNotes[0];

        Assert.Equal("All models", row.ModelText);

        row.ModelText = "Selenia";
        Assert.Equal("Selenia", w.ManufacturerNotes[0].Model);
        Assert.Equal("Selenia", row.ModelText);

        row.ModelText = "All models";
        Assert.Null(w.ManufacturerNotes[0].Model);
        Assert.Equal("All models", row.ModelText);

        row.ModelText = "3Dimensions";
        row.ModelText = "";
        Assert.Null(w.ManufacturerNotes[0].Model);
        Assert.Equal("All models", row.ModelText);

        row.ModelText = "all MODELS";
        Assert.Null(w.ManufacturerNotes[0].Model);
    }

    [Fact]
    public void Suggestions_come_from_the_context_and_refresh_when_the_make_changes()
    {
        var w = new TestWalkthrough();
        w.ManufacturerNotes.Add(new ManufacturerNote { Make = "Hologic" });
        var editor = Editor(w, Makes());
        var row = editor.ManufacturerNotes[0];
        var raised = new List<string>();
        row.PropertyChanged += (_, e) => raised.Add(e.PropertyName!);

        Assert.Equal(new[] { "Hologic", "GE", "Siemens" }, row.MakeSuggestions);
        Assert.Equal(new[] { "All models", "Selenia", "3Dimensions" }, row.ModelSuggestions);

        row.Make = "GE";
        Assert.Equal(new[] { "All models", "Senographe Pristina" }, row.ModelSuggestions);
        Assert.Contains(nameof(row.ModelSuggestions), raised);

        row.Make = "Siemens";   // a known make with no known models
        Assert.Equal(new[] { "All models" }, row.ModelSuggestions);
    }

    [Fact]
    public void A_new_make_and_model_are_accepted_as_free_text()
    {
        var w = new TestWalkthrough();
        var editor = Editor(w, Makes());
        editor.AddManufacturerNoteCommand.Execute(null);
        var row = editor.ManufacturerNotes[0];

        row.Make = "Fujifilm";
        row.ModelText = "Amulet Innovality";

        Assert.Equal("Fujifilm", w.ManufacturerNotes[0].Make);
        Assert.Equal("Amulet Innovality", w.ManufacturerNotes[0].Model);
        Assert.Equal(new[] { "All models" }, row.ModelSuggestions);
        Assert.True(w.ManufacturerNotes[0].AppliesTo("fujifilm", "AMULET innovality"));
    }

    [Fact]
    public void Without_a_context_there_are_no_suggestions_beyond_all_models()
    {
        var w = new TestWalkthrough();
        w.ManufacturerNotes.Add(new ManufacturerNote { Make = "Hologic" });
        var editor = Editor(w, new WalkthroughEditorContext { ImageStore = _store });

        Assert.Empty(editor.ManufacturerNotes[0].MakeSuggestions);
        Assert.Equal(new[] { "All models" }, editor.ManufacturerNotes[0].ModelSuggestions);

        var bare = new ManufacturerNoteRowViewModel(new ManufacturerNote(), () => { }, null);
        Assert.Empty(bare.MakeSuggestions);
    }

    // ------------------------------------------------------------------ changed callback

    [Fact]
    public async Task Every_edit_calls_changed_once_and_reading_calls_it_never()
    {
        var w = WithSteps("one", "two");
        w.Equipment.Add("kit");
        w.Notes.Add("note");
        w.ManufacturerNotes.Add(new ManufacturerNote { Make = "GE" });
        var editor = Editor(w, new WalkthroughEditorContext { ImageStore = _store, KnownMakes = new[] { "GE" } });

        void Edit(Action action, string what)
        {
            var before = _changedCalls;
            action();
            Assert.True(_changedCalls == before + 1, $"{what} should call changed exactly once (was {_changedCalls - before})");
        }

        Edit(() => editor.Purpose = "Purpose", "Purpose");
        Edit(() => editor.AddStepCommand.Execute(null), "AddStep");
        Edit(() => editor.AddStepAt(0), "AddStepAt");
        Edit(() => editor.DuplicateStepCommand.Execute(null), "DuplicateStep");
        Edit(() => editor.MoveStepUpCommand.Execute(null), "MoveStepUp");
        Edit(() => editor.MoveStepDownCommand.Execute(null), "MoveStepDown");
        Edit(() => editor.MoveStep(0, 1), "MoveStep");
        Edit(() => editor.Steps[0].Text = "Text", "step Text");
        Edit(() => editor.Steps[0].Caption = "Caption", "step Caption");
        Edit(() => editor.RemoveStepCommand.Execute(null), "RemoveStep");
        Edit(() => editor.AddEquipmentCommand.Execute(null), "AddEquipment");
        Edit(() => editor.Equipment[0].Text = "Other kit", "equipment Text");
        Edit(() => editor.MoveEquipmentDownCommand.Execute(editor.Equipment[0]), "MoveEquipmentDown");
        Edit(() => editor.RemoveEquipmentCommand.Execute(editor.Equipment[0]), "RemoveEquipment");
        Edit(() => editor.AddNoteCommand.Execute(null), "AddNote");
        Edit(() => editor.Notes[0].Text = "Other note", "note Text");
        Edit(() => editor.MoveNoteDownCommand.Execute(editor.Notes[0]), "MoveNoteDown");
        Edit(() => editor.RemoveNoteCommand.Execute(editor.Notes[0]), "RemoveNote");
        Edit(() => editor.AddManufacturerNoteCommand.Execute(null), "AddManufacturerNote");
        Edit(() => editor.ManufacturerNotes[0].Make = "Hologic", "manufacturer note Make");
        Edit(() => editor.ManufacturerNotes[0].ModelText = "Selenia", "manufacturer note ModelText");
        Edit(() => editor.ManufacturerNotes[0].Note = "Note", "manufacturer note Note");
        Edit(() => editor.RemoveManufacturerNoteCommand.Execute(editor.ManufacturerNotes[0]), "RemoveManufacturerNote");

        var step = editor.Steps[0];
        var before = _changedCalls;
        await step.SetImageFromBytesAsync(Png(20, 20), TestContext.Current.CancellationToken);
        Assert.Equal(before + 1, _changedCalls);
        step.RemoveImage();
        Assert.Equal(before + 2, _changedCalls);

        // setting a value to what it already is is not an edit
        before = _changedCalls;
        var purposeNow = editor.Purpose; var textNow = editor.Steps[0].Text; var makeNow = editor.ManufacturerNotes[0].Make;
        editor.Purpose = purposeNow;
        editor.Steps[0].Text = textNow;
        editor.ManufacturerNotes[0].Make = makeNow;
        Assert.Equal(before, _changedCalls);
    }
}
