using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Data;
using Olympus_2.Models.Reporting;
using Olympus_2.Services;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using SkiaSharp;
using Window = Avalonia.Controls.Window;
using Olympus_2.Tests.TestSupport;

namespace Olympus_2.Tests.ReportDesigner;

/// <summary>
/// The generic properties form of the report designer (Stage D, D3.7): the fields built from the block catalogue, every edit going
/// through <see cref="LayoutEditor"/> and the host, refused edits, the page and style settings, and the real
/// <see cref="BlockPropertiesPane"/> drawn in a headless window.
/// </summary>
public sealed class BlockPropertiesTests : IDisposable
{
    // Each test that stores a picture uses its own folder under the throw-away test Assets folder.
    private readonly string _subfolder = "ReportTemplates/images-props-" + Guid.NewGuid().ToString("N");
    private readonly List<string> _tempFiles = new();

    public void Dispose()
    {
        var folder = Path.Combine(GlobalConfig.assetsRoot, _subfolder.Replace('/', Path.DirectorySeparatorChar));
        if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
        foreach (var file in _tempFiles.Where(File.Exists)) File.Delete(file);
    }

    /// <summary>A small stand-in for the open template draft: it keeps the layout, applies edits and says what it was asked to apply.</summary>
    private sealed class FakeHost : ILayoutHost
    {
        private string? _selected;
        private bool _canEdit = true;

        public FakeHost(ReportLayout layout) => Layout = layout;

        public event PropertyChangedEventHandler? PropertyChanged;

        public ReportLayout Layout { get; private set; }

        public string? SelectedBlockId
        {
            get => _selected;
            set
            {
                _selected = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(SelectedBlockId)));
            }
        }

        public bool CanEdit
        {
            get => _canEdit;
            set
            {
                _canEdit = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CanEdit)));
            }
        }

        public IReadOnlyList<TestChoice> TestChoices { get; set; } = new[] { new TestChoice("alpha", "Alpha test"), new TestChoice("beta", "Beta test") };

        public IReadOnlyList<string> SectionChoices { get; set; } = new[] { "Beam quality", "Dose" };

        /// <summary>Every edit the form asked this host to apply.</summary>
        public List<LayoutEdit> Applied { get; } = new();

        public bool Apply(LayoutEdit edit)
        {
            Applied.Add(edit);
            if (!edit.Ok) return false;
            Layout = edit.Layout;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Layout)));
            return true;
        }
    }

    private static ReportBlock Block(string type, string id) => new() { Type = type, Id = id };

    private static FakeHost HostWith(params ReportBlock[] body)
    {
        var layout = new ReportLayout();
        layout.Body.AddRange(body);
        return new FakeHost(layout);
    }

    private static BlockPropertiesViewModel Open(FakeHost host, string? selectedId, ContentImageStore? store = null)
    {
        host.SelectedBlockId = selectedId;
        return new BlockPropertiesViewModel(host, store);
    }

    private static ReportBlock Stored(FakeHost host, string id) => host.Layout.Body.Single(b => b.Id == id);

    private static PropertyFieldViewModel Field(BlockPropertiesViewModel vm, string name) => vm.Fields.Single(f => f.Name == name);

    private static string Order(IEnumerable<ChoiceOptionViewModel> options) => string.Join(",", options.Where(o => o.IsChecked).Select(o => o.Name));

    // ------------------------------------------------------------------ fields built from the catalogue

    [Fact]
    public void A_text_block_gets_one_field_per_catalogue_property_with_the_stored_values()
    {
        var block = Block("text", "b1");
        block.Props["text"] = "Hello";
        var host = HostWith(block);
        var vm = Open(host, "b1");

        var description = BlockCatalogue.Find("text")!;
        Assert.Equal("Text", vm.Title);
        Assert.True(vm.HasBlock);
        // RPT-08: Content fields first, then Style, each group in the catalogue's order.
        var ordered = description.Properties.OrderBy(p => vm.Fields.Single(f => f.Name == p.Name).Group == "Style" ? 1 : 0).ToList();
        Assert.Equal(ordered.Select(p => p.Name), vm.Fields.Select(f => f.Name));
        Assert.Equal(ordered.Select(p => p.Label), vm.Fields.Select(f => f.Label));
        Assert.Equal(ordered.Select(p => p.Kind), vm.Fields.Select(f => f.Kind));
        Assert.Equal("Hello", Field(vm, "text").Text);
        Assert.Equal("body", Field(vm, "style").Selected);
        Assert.Equal(new[] { "body", "title", "subtitle", "caption", "small" }, Field(vm, "style").Choices);
        Assert.Null(Field(vm, "size").Number);
        Assert.False(Field(vm, "semibold").Flag);
    }

    [Fact]
    public void A_summary_table_gets_a_column_list_in_stored_order_a_filter_a_section_picker_and_a_tick()
    {
        var host = HostWith(Block("summaryTable", "b1"));
        var vm = Open(host, "b1");

        Assert.Equal(new[] { "Title", "Columns", "Filter", "Section", "Group by section", "Column headers", "Not performed prints as", "Indented tests (ids)",
            "Name the previous column by its year", "Test name color", "Style", "Color the status", "Compact rows (practice style)" }, vm.Fields.Select(f => f.Label));   // Content, then Style (RPT-08)
        var columns = Field(vm, "columns");
        Assert.Equal(PropertyKind.OrderedChoices, columns.Kind);
        Assert.Equal(9, columns.Options.Count);
        Assert.Equal("number,test,section,result,limits,status", Order(columns.Options));
        Assert.Equal(new[] { "previous", "change", "notes" }, columns.Options.Where(o => !o.IsChecked).Select(o => o.Name));
        Assert.True(columns.Options.All(o => o.CanMove));
        Assert.True(Field(vm, "section").IsPicker);
        Assert.True(Field(vm, "groupBySection").IsFlag);
        Assert.Equal("Summary of results", Field(vm, "title").Text);
    }

    [Fact]
    public void Every_property_of_every_block_type_in_the_catalogue_has_a_field_of_its_kind()
    {
        foreach (var description in BlockCatalogue.All)
        {
            var block = Block(description.Type, "b1");
            var host = HostWith(block);
            var vm = Open(host, "b1");

            Assert.Equal(description.Label, vm.Title);
            // A hidden property (the frozen text of a Shared Text block, RPT.07) has no field.
            var shown = description.Properties.Where(p => !BlockCatalogue.IsHidden(p)).ToList();
            Assert.Equal(shown.Count, vm.Fields.Count);
            foreach (var property in shown)
            {
                var field = Field(vm, property.Name);
                Assert.Equal(property.Kind, field.Kind);
                Assert.Equal(property.Label, field.Label);
                Assert.Equal(property.Min, field.Min);
                Assert.Equal(property.Max, field.Max);
                // Each kind has an editor: exactly one of the editor flags is on.
                var editors = new[]
                {
                    field.IsText, field.IsNumber, field.IsFlag, field.IsChoice, field.IsOptionList, field.IsList, field.IsRows, field.IsImage,
                    field.IsPicker
                };
                Assert.True(editors.Count(on => on) == 1, $"{description.Type}.{property.Name} ({property.Kind}) has {editors.Count(on => on)} editors");
            }
        }
    }

    [Fact]
    public void The_page_table_data_chart_and_cover_page_forms_build_with_list_choice_and_picture_fields()
    {
        var vm = Open(HostWith(Block("dataChart", "b1")), "b1");
        Assert.Equal("Data Chart", vm.Title);
        Assert.True(Field(vm, "series").IsList);
        Assert.True(Field(vm, "lines").IsList);
        Assert.Equal(new[] { "scatter", "line", "bar", "numberLine", "gauge" }, Field(vm, "kind").Choices);

        var table = Open(HostWith(Block("pageData", "b1")), "b1");
        Assert.True(Field(table, "columns").IsList);
        Assert.True(Field(table, "skipUnusedRows").Flag);

        var cover = Open(HostWith(Block("coverPage", "b1")), "b1");
        Assert.True(Field(cover, "image").IsImage);
        Assert.True(Field(cover, "performedBy").IsList);
        Assert.True(Field(cover, "bandColor").IsText);
    }

    // ------------------------------------------------------------------ editing

    [Fact]
    public void Editing_a_text_field_applies_a_layout_whose_property_changed()
    {
        var host = HostWith(Block("text", "b1"));
        var vm = Open(host, "b1");
        var original = host.Layout;

        Field(vm, "text").Text = "Report for {site.name}";

        var applied = Assert.Single(host.Applied);
        Assert.True(applied.Ok);
        Assert.NotSame(original, host.Layout);
        Assert.Equal("Report for {site.name}", Stored(host, "b1").Str("text"));
        Assert.Equal(string.Empty, vm.Message);
        Assert.Equal("Report for {site.name}", Field(vm, "text").Text);
    }

    [Fact]
    public void A_choice_a_number_and_a_tick_each_set_their_own_property()
    {
        var host = HostWith(Block("text", "b1"), Block("readings", "b2"));
        var vm = Open(host, "b1");

        Field(vm, "style").Selected = "title";
        Field(vm, "size").Number = 14;
        Field(vm, "semibold").Flag = true;

        var stored = Stored(host, "b1");
        Assert.Equal("title", stored.Str("style"));
        Assert.Equal(14, stored.Num("size"));
        Assert.True(stored.Flag("semibold"));
        Assert.Equal(3, host.Applied.Count);

        // Clearing a number removes the property so the catalogue default applies.
        Field(vm, "size").NumberText = string.Empty;
        Assert.Null(Field(vm, "size").Number);
        Assert.False(Stored(host, "b1").Props.ContainsKey("size"));

        var readings = Open(host, "b2");
        Field(readings, "showWork").Flag = true;
        Assert.True(Stored(host, "b2").Flag("showWork"));
    }

    [Fact]
    public void A_number_outside_the_catalogue_range_is_refused_with_a_message_and_the_stored_value_comes_back()
    {
        var host = HostWith(Block("heading", "b1"));
        var vm = Open(host, "b1");
        var level = Field(vm, "level");
        Assert.Equal(2, level.Number);

        level.Number = 5;

        Assert.Equal("Level must be between 1 and 3.", vm.Message);
        Assert.True(vm.HasMessage);
        Assert.Equal(2, level.Number);
        Assert.Equal("2", level.NumberText);
        Assert.False(Stored(host, "b1").Props.ContainsKey("level"));

        level.Number = 3;

        Assert.Equal(string.Empty, vm.Message);
        Assert.Equal(3, Stored(host, "b1").Num("level"));
    }

    [Fact]
    public void A_number_that_is_not_whole_or_not_a_number_is_refused()
    {
        var host = HostWith(Block("heading", "b1"), Block("text", "b2"));
        var vm = Open(host, "b1");

        Field(vm, "level").Number = 2.5;
        Assert.Equal("Level must be a whole number.", vm.Message);
        Assert.Equal(2, Field(vm, "level").Number);

        var text = Open(host, "b2");
        Field(text, "size").NumberText = "big";
        Assert.Equal("Size must be a number.", text.Message);
        Assert.Null(Field(text, "size").Number);
        Assert.Empty(host.Applied);
    }

    [Fact]
    public void The_Internal_tick_adds_and_removes_the_internal_tag()
    {
        var host = HostWith(Block("notes", "b1"));
        var vm = Open(host, "b1");
        Assert.False(vm.Internal);
        Assert.Equal("Internal (left out of the client copy)", vm.InternalLabel);

        vm.Internal = true;

        Assert.True(Stored(host, "b1").HasTag("internal"));
        Assert.True(vm.Internal);

        vm.Internal = false;

        Assert.False(Stored(host, "b1").HasTag("internal"));
    }

    [Fact]
    public void Editing_the_condition_sets_the_block_when_and_a_bad_condition_shows_its_problem()
    {
        var host = HostWith(Block("notes", "b1"));
        var vm = Open(host, "b1");
        Assert.Equal(string.Empty, vm.When);

        vm.When = "{session.overall} = \"Fail\"";

        Assert.Equal("{session.overall} = \"Fail\"", Stored(host, "b1").When);
        Assert.Equal(string.Empty, vm.WhenProblem);

        vm.When = "{session.failCount} >";
        Assert.NotEqual(string.Empty, vm.WhenProblem);
        Assert.True(vm.HasWhenProblem);

        vm.When = string.Empty;
        Assert.Equal(string.Empty, vm.WhenProblem);
        Assert.True(string.IsNullOrEmpty(Stored(host, "b1").When));
    }

    [Fact]
    public void Nothing_selected_shows_the_page_and_style_settings_and_edits_them()
    {
        var layout = new ReportLayout();
        layout.Body.Add(Block("text", "b1"));
        var host = new FakeHost(layout);
        var vm = Open(host, null);

        Assert.Equal("Page and style", vm.Title);
        Assert.False(vm.HasBlock);
        Assert.Equal(new[] { "Paper size", "Orientation", "Margins (pt)", "Font", "Base size (pt)", "DRAFT watermark on unsigned reports", "INTERNAL watermark on the internal copy",
                "PDF bookmarks from headings", "Archive-ready PDF (PDF/A)", "Accent color", "Stripe table rows", "Near-limit band (% of the limit, 0 = off)" },
            vm.Fields.Select(f => f.Label));
        Assert.Equal("Letter", Field(vm, "size").Selected);
        Assert.Equal("portrait", Field(vm, "orientation").Selected);
        Assert.Equal(43.2, Field(vm, "margins").Number);
        Assert.Equal("Lato", Field(vm, "font").Text);
        Assert.Equal(9, Field(vm, "baseSize").Number);
        Assert.Equal("#1F4E79", Field(vm, "accent").Text);
        Assert.True(Field(vm, "tableStripe").Flag);

        Field(vm, "margins").Number = 50;
        Field(vm, "size").Selected = "A4";
        Field(vm, "tableStripe").Flag = false;

        Assert.Equal(50, host.Layout.Page.Margins);
        Assert.Equal("A4", host.Layout.Page.Size);
        Assert.False(host.Layout.Styles.TableStripe);

        Field(vm, "margins").Number = 100;   // above the 72 pt limit
        Assert.Equal("Margins (pt) must be between 18 and 72.", vm.Message);
        Assert.Equal(50, host.Layout.Page.Margins);
        Assert.Equal(50, Field(vm, "margins").Number);
    }

    [Fact]
    public void Selecting_a_block_replaces_the_page_fields_and_deselecting_brings_them_back()
    {
        var host = HostWith(Block("heading", "b1"));
        var vm = Open(host, null);
        Assert.Equal(12, vm.Fields.Count);

        host.SelectedBlockId = "b1";
        Assert.Equal("Heading", vm.Title);
        Assert.Equal(new[] { "text", "level", "rule", "skipFirstPage", "color" }, vm.Fields.Select(f => f.Name));   // Content, then Style (RPT-08)

        host.SelectedBlockId = null;
        Assert.Equal("Page and style", vm.Title);
        Assert.Equal(12, vm.Fields.Count);
    }

    [Fact]
    public void A_form_on_a_draft_that_cannot_be_edited_is_read_only()
    {
        var host = HostWith(Block("text", "b1"));
        host.CanEdit = false;
        var vm = Open(host, "b1");
        Assert.False(vm.CanEdit);

        Field(vm, "text").Text = "Changed";
        vm.Internal = true;

        Assert.Empty(host.Applied);
        Assert.Equal(BlockPropertiesViewModel.ReadOnlyMessage, vm.Message);
        Assert.Equal(string.Empty, Field(vm, "text").Text);
        Assert.False(vm.Internal);

        host.CanEdit = true;
        Assert.True(vm.CanEdit);
    }

    // ------------------------------------------------------------------ the kinds with their own editors

    [Fact]
    public void The_test_picker_lists_the_suite_tests_after_none_and_a_stored_test_the_suite_lacks_is_noted()
    {
        var formula = Block("formula", "b1");
        var host = HostWith(formula);
        var vm = Open(host, "b1");
        var picker = Field(vm, "testId");

        Assert.Equal(new[] { "(none)", "Alpha test", "Beta test" }, picker.PickerOptions.Select(o => o.Display));
        Assert.Equal("(none)", picker.SelectedPicker!.Display);
        Assert.False(picker.NotInSuite);

        picker.SelectedPicker = picker.PickerOptions.Single(o => o.Value == "beta");
        Assert.Equal("beta", Stored(host, "b1").Str("testId"));

        picker.SelectedPicker = picker.PickerOptions[0];
        Assert.False(Stored(host, "b1").Props.ContainsKey("testId"));

        var stale = Block("formula", "b2");
        stale.Props["testId"] = "gone";
        var staleHost = HostWith(stale);
        var staleVm = Open(staleHost, "b2");
        var stalePicker = Field(staleVm, "testId");

        Assert.Equal(new[] { "(none)", "Alpha test", "Beta test", "gone (not in this suite)" }, stalePicker.PickerOptions.Select(o => o.Display));
        Assert.True(stalePicker.NotInSuite);
        Assert.Equal("gone", stalePicker.SelectedPicker!.Value);
    }

    [Fact]
    public void The_readings_sections_are_a_tick_list_where_none_ticked_removes_the_property()
    {
        var host = HostWith(Block("readings", "b1"));
        var vm = Open(host, "b1");
        var sections = Field(vm, "sections");

        Assert.True(sections.IsMultiSection);
        Assert.Equal(new[] { "Beam quality", "Dose" }, sections.Options.Select(o => o.Name));
        Assert.True(sections.Options.All(o => !o.IsChecked && !o.CanMove));

        sections.Options[1].IsChecked = true;
        Assert.Equal(new[] { "Dose" }, Stored(host, "b1").Strings("sections"));

        sections.Options[1].IsChecked = false;
        Assert.False(Stored(host, "b1").Props.ContainsKey("sections"));
    }

    [Fact]
    public void Summary_table_columns_are_ticked_and_moved_and_the_stored_order_is_what_the_list_shows()
    {
        var host = HostWith(Block("summaryTable", "b1"));
        var vm = Open(host, "b1");
        var columns = Field(vm, "columns");

        columns.Options.Single(o => o.Name == "notes").IsChecked = true;
        Assert.Equal(new[] { "number", "test", "section", "result", "limits", "status", "notes" }, Stored(host, "b1").Strings("columns"));

        columns.Options[0].MoveDownCommand.Execute(null);
        Assert.Equal(new[] { "test", "number", "section", "result", "limits", "status", "notes" }, Stored(host, "b1").Strings("columns"));

        columns.Options.Single(o => o.Name == "section").IsChecked = false;
        Assert.Equal(new[] { "test", "number", "result", "limits", "status", "notes" }, Stored(host, "b1").Strings("columns"));
        Assert.Equal("test,number,result,limits,status,notes", Order(columns.Options));
    }

    [Fact]
    public void Signature_lines_are_added_edited_and_removed()
    {
        var host = HostWith(Block("signature", "b1"));
        var vm = Open(host, "b1");
        var lines = Field(vm, "lines");
        Assert.Equal(2, lines.Lines.Count);
        Assert.Equal("Date", lines.Lines[1].Text);

        lines.AddLineCommand.Execute(null);
        Assert.Equal(3, Stored(host, "b1").Strings("lines").Count);

        lines.Lines[2].Text = "Reviewed by {user.name}";
        Assert.Equal("Reviewed by {user.name}", Stored(host, "b1").Strings("lines")[2]);

        lines.Lines[0].RemoveCommand.Execute(null);
        Assert.Equal(new[] { "Date", "Reviewed by {user.name}" }, Stored(host, "b1").Strings("lines"));
        Assert.Equal(2, lines.Lines.Count);
    }

    [Fact]
    public void Info_panel_rows_are_added_edited_and_removed()
    {
        var host = HostWith(Block("infoPanel", "b1"));
        var vm = Open(host, "b1");
        var rows = Field(vm, "rows");
        Assert.Empty(rows.Rows);

        rows.AddRowCommand.Execute(null);
        rows.Rows[0].Label = "Room";
        rows.Rows[0].Value = "{unit.room}";

        var stored = Assert.Single(Stored(host, "b1").Rows("rows"));
        Assert.Equal("Room", (string?)stored["label"]);
        Assert.Equal("{unit.room}", (string?)stored["value"]);

        rows.AddRowCommand.Execute(null);
        Assert.Equal(2, Stored(host, "b1").Rows("rows").Count);

        rows.Rows[0].RemoveCommand.Execute(null);
        Assert.Single(Stored(host, "b1").Rows("rows"));
        Assert.Single(rows.Rows);
    }

    [Fact]
    public void Column_widths_are_typed_as_numbers_separated_by_commas_and_bad_text_is_refused()
    {
        var columns = Block("columns", "b1");
        columns.Children = new List<List<ReportBlock>> { new(), new() };
        var host = HostWith(columns);
        var vm = Open(host, "b1");
        var widths = Field(vm, "widths");
        Assert.Equal("1, 1", widths.Text);

        widths.Text = "2, 1";
        Assert.Equal(new[] { 2.0, 1.0 }, Stored(host, "b1").Numbers("widths"));

        widths.Text = "wide, 1";
        Assert.Contains("numbers separated by commas", vm.Message);
        Assert.Equal("2, 1", widths.Text);
        Assert.Equal(new[] { 2.0, 1.0 }, Stored(host, "b1").Numbers("widths"));
    }

    [Fact]
    public async Task A_picture_is_stored_through_the_image_store_set_as_the_property_and_removed()
    {
        var host = HostWith(Block("image", "b1"));
        var store = new ContentImageStore(_subfolder);
        var vm = Open(host, "b1", store);
        var image = Field(vm, "image");
        Assert.False(image.HasImage);
        Assert.Equal("No picture", image.ImageName);

        var file = Path.Combine(Path.GetTempPath(), "olympus-props-" + Guid.NewGuid().ToString("N") + ".png");
        _tempFiles.Add(file);
        using (var bitmap = new SKBitmap(20, 10))
        {
            bitmap.Erase(new SKColor(30, 90, 160));
            using var picture = SKImage.FromBitmap(bitmap);
            using var data = picture.Encode(SKEncodedImageFormat.Png, 90);
            await File.WriteAllBytesAsync(file, data.ToArray(), TestContext.Current.CancellationToken);
        }

        vm.PickImageFile = () => Task.FromResult<string?>(file);
        await image.ChooseImageCommand.ExecuteAsync(null);

        var stored = Stored(host, "b1").Str("image");
        Assert.NotNull(stored);
        Assert.StartsWith(_subfolder + "/", stored);
        Assert.True(store.Exists(stored));
        Assert.True(image.HasImage);
        Assert.EndsWith(".png", image.ImageName);

        image.RemoveImageCommand.Execute(null);
        Assert.False(Stored(host, "b1").Props.ContainsKey("image"));
        Assert.False(image.HasImage);

        // A file that is not a picture is refused with a message and nothing is stored.
        var notAPicture = Path.Combine(Path.GetTempPath(), "olympus-props-" + Guid.NewGuid().ToString("N") + ".png");
        _tempFiles.Add(notAPicture);
        await File.WriteAllBytesAsync(notAPicture, new byte[] { 1, 2, 3 }, TestContext.Current.CancellationToken);
        vm.PickImageFile = () => Task.FromResult<string?>(notAPicture);
        await image.ChooseImageCommand.ExecuteAsync(null);

        Assert.Equal(BlockPropertiesViewModel.PictureRejectedMessage, vm.Message);
        Assert.False(Stored(host, "b1").Props.ContainsKey("image"));
    }

    // ------------------------------------------------------------------ the real pane, drawn

    private static Window ShowIn(Control pane)
    {
        var window = TestWindows.Show(pane, 520, 1800);
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    private static List<string?> Labels(Visual root) =>
        root.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text).ToList();

    private static List<string?> Ticks(Visual root) =>
        root.GetVisualDescendants().OfType<CheckBox>().Where(c => c.IsEffectivelyVisible).Select(c => c.Content as string).ToList();

    private static T Named<T>(Visual root, string name) where T : Control =>
        root.GetVisualDescendants().OfType<T>().Single(c => c.Name == name);

    [AvaloniaFact]
    public void The_pane_draws_the_fields_of_a_text_block_with_its_condition_and_the_Internal_tick()
    {
        var block = Block("text", "b1");
        block.Props["text"] = "Hello";
        var host = HostWith(block);
        var vm = Open(host, "b1");
        var pane = new BlockPropertiesPane { DataContext = vm };
        var window = ShowIn(pane);
        try
        {
            Assert.True(pane.Bounds.Width > 0 && pane.Bounds.Height > 0, $"pane bounds {pane.Bounds}");
            var labels = Labels(pane);
            Assert.Equal("Text", Named<TextBlock>(pane, "TitleText").Text);
            foreach (var label in new[] { "Text", "Style", "Align", "Size", "Letter spacing", "Show this block only when" })
                Assert.Contains(label, labels);
            Assert.Contains("Semi-bold", Ticks(pane));
            Assert.Contains(vm.InternalLabel, Ticks(pane));

            Assert.Contains(pane.GetVisualDescendants().OfType<TextBox>(), t => t.IsEffectivelyVisible && t.Text == "Hello" && t.Bounds.Width > 0);
            Assert.Contains(pane.GetVisualDescendants().OfType<ComboBox>(), c => c.IsEffectivelyVisible && Equals(c.SelectedItem, "body"));
            Assert.True(Named<StackPanel>(pane, "BlockExtras").IsEffectivelyVisible);
            Assert.True(Named<TextBox>(pane, "WhenBox").Bounds.Height > 0);
            Assert.False(Named<TextBlock>(pane, "MessageText").IsEffectivelyVisible);
            Assert.False(Named<TextBlock>(pane, "WhenProblemText").IsEffectivelyVisible);

            // The fields sit under Content and Style headings, then Show when and Copies (RPT-08).
            foreach (var heading in new[] { "Content", "Show when", "Copies" })
                Assert.Contains(heading, labels);
            Assert.Equal(new[] { "Content", "Style" }, vm.Fields.Where(f => f.ShowsGroupHeading).Select(f => f.Group));

            // A refused change shows its message under its field, not above the form (RPT-08).
            Field(vm, "size").Number = 99;
            Dispatcher.UIThread.RunJobs();
            Assert.False(Named<TextBlock>(pane, "MessageText").IsEffectivelyVisible);
            Assert.Equal("Size must be between 6 and 36.", Field(vm, "size").Error);
            Assert.Contains(pane.GetVisualDescendants().OfType<TextBlock>(),
                t => t.Name == "FieldError" && t.IsEffectivelyVisible && t.Text == "Size must be between 6 and 36.");

            // The next accepted change clears it.
            Field(vm, "size").Number = 12;
            Dispatcher.UIThread.RunJobs();
            Assert.False(Field(vm, "size").HasError);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void The_pane_draws_a_readings_block_with_its_ticks_and_the_sections_list()
    {
        var host = HostWith(Block("readings", "b1"));
        var vm = Open(host, "b1");
        var pane = new BlockPropertiesPane { DataContext = vm };
        var window = ShowIn(pane);
        try
        {
            Assert.Equal("Readings", Named<TextBlock>(pane, "TitleText").Text);
            var ticks = Ticks(pane);
            foreach (var label in new[]
                     {
                         "Group by section", "Show targets", "Show criteria", "Show notes", "Show formula", "Show work", "Show step images",
                         "Skip not performed"
                     })
                Assert.Contains(label, ticks);
            Assert.Contains("Beam quality", ticks);
            Assert.Contains("Dose", ticks);

            var labels = Labels(pane);
            Assert.Contains("Title", labels);
            Assert.Contains("Sections", labels);
            Assert.Contains("Tick none to include every section.", labels);
            var showTargets = pane.GetVisualDescendants().OfType<CheckBox>().Single(c => Equals(c.Content, "Show targets"));
            Assert.True(showTargets.IsChecked);
            Assert.True(showTargets.Bounds.Height > 0);

            showTargets.IsChecked = false;
            Dispatcher.UIThread.RunJobs();
            Assert.False(Stored(host, "b1").Flag("showTargets", true));
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void The_pane_with_nothing_selected_draws_the_page_and_style_settings_and_no_condition()
    {
        var host = HostWith(Block("text", "b1"));
        var vm = Open(host, null);
        var pane = new BlockPropertiesPane { DataContext = vm };
        var window = ShowIn(pane);
        try
        {
            Assert.True(pane.Bounds.Width > 0 && pane.Bounds.Height > 0, $"pane bounds {pane.Bounds}");
            Assert.Equal("Page and style", Named<TextBlock>(pane, "TitleText").Text);
            Assert.True(Named<StackPanel>(pane, "NoBlockState").IsEffectivelyVisible);   // the no-block-selected empty state
            var labels = Labels(pane);
            foreach (var label in new[] { "Paper size", "Orientation", "Margins (pt)", "Font", "Base size (pt)", "Accent color" })
                Assert.Contains(label, labels);
            Assert.Contains("Stripe table rows", Ticks(pane));
            Assert.Contains(pane.GetVisualDescendants().OfType<TextBox>(), t => t.IsEffectivelyVisible && t.Text == "Lato");
            Assert.Contains(pane.GetVisualDescendants().OfType<ComboBox>(), c => c.IsEffectivelyVisible && Equals(c.SelectedItem, "Letter"));

            Assert.False(Named<StackPanel>(pane, "BlockExtras").IsEffectivelyVisible);
            Assert.DoesNotContain("Show this block only when", labels);
            Assert.DoesNotContain(vm.InternalLabel, Ticks(pane));

            // Selecting a block redraws the form for it.
            host.SelectedBlockId = "b1";
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            Assert.Equal("Text", Named<TextBlock>(pane, "TitleText").Text);
            Assert.False(Named<StackPanel>(pane, "NoBlockState").IsEffectivelyVisible);
            Assert.Contains("Show this block only when", Labels(pane));
            Assert.DoesNotContain("Paper size", Labels(pane));
        }
        finally
        {
            window.Close();
        }
    }
}
