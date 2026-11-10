using Avalonia.Headless.XUnit;
using Olympus_2.Models.Imaging;
using Olympus_2.Services.Dicom;
using Olympus_2.Services.Imaging;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.Imaging;

/// <summary>Tests of the side panel's Header tab: the header summary and the tag list.</summary>
public class HeaderTabTests
{
    public HeaderTabTests() => TestEnvironment.UseInvariantNumbers();

    private sealed class Counter
    {
        public int Reads;
    }

    private static async Task<(DicomViewerViewModel Vm, Counter Counter)> Loaded(TempFolder t, int slices = 4)
    {
        SyntheticDicom.WriteCtSeries(t.Path, slices, size: 8);
        var vm = new DicomViewerViewModel();
        var counter = new Counter();
        vm.HeaderReader = path =>
        {
            Interlocked.Increment(ref counter.Reads);
            return DicomFileReader.ReadTags(path);
        };
        await vm.ImportPathsAsync(new[] { t.Path });
        await vm.ActivePane.LoadTask;
        return (vm, counter);
    }

    private static List<DicomTagRow> FixedRows() => new()
    {
        new DicomTagRow("(0018,0050)", "Slice Thickness", "DS", "5") { Group = "Acquisition" },
        new DicomTagRow("(0018,0060)", "KVP", "DS", "120") { Group = "Acquisition" },
        new DicomTagRow("(0008,1140)", "Referenced Image Sequence", "SQ", "1 item") { Group = "Identification", IsSequence = true },
        new DicomTagRow("(0008,1150)", "Referenced SOP Class UID", "UI", "1.2.3") { Group = "Identification", Depth = 1 },
        new DicomTagRow("(0009,0010)", "Private Creator", "LO", "ACME") { Group = "Private" },
    };

    private static async Task<DicomViewerViewModel> WithFixedRows(TempFolder t)
    {
        var (vm, _) = await Loaded(t);
        var rows = FixedRows();
        vm.HeaderReader = _ => rows;
        vm.SelectedSideTab = SidePanelTab.Header;
        vm.ShowAllTags = true;
        await vm.HeaderTask;
        return vm;
    }

    [AvaloniaFact]
    public async Task The_summary_is_built_without_reading_the_file()
    {
        using var t = new TempFolder();
        var (vm, counter) = await Loaded(t);
        using var _ = vm;
        vm.SelectedSideTab = SidePanelTab.Header;
        await vm.HeaderTask;
        Assert.True(vm.HasHeaderSummary);
        var technique = vm.HeaderSummary.Single(s => s.Title == "Technique");
        Assert.Contains(technique.Rows, r => r.Label == "kVp");
        Assert.Equal(0, counter.Reads);
    }

    [AvaloniaFact]
    public async Task The_summary_follows_the_slice()
    {
        using var t = new TempFolder();
        var (vm, _) = await Loaded(t);
        using var _ = vm;
        vm.SelectedSideTab = SidePanelTab.Header;
        vm.ActivePane.Step(1);
        await vm.ActivePane.LoadTask;
        var series = vm.HeaderSummary.Single(s => s.Title == "Series");
        Assert.Equal("2 of 4", series.Rows.Single(r => r.Label == "Image").Value);
    }

    [AvaloniaFact]
    public async Task The_summary_is_not_built_on_other_tabs()
    {
        using var t = new TempFolder();
        var (vm, _) = await Loaded(t);
        using var _ = vm;
        vm.SelectedSideTab = SidePanelTab.Header;
        var before = vm.HeaderSummary;
        vm.SelectedSideTab = SidePanelTab.Measurements;
        vm.ActivePane.Step(1);
        await vm.ActivePane.LoadTask;
        Assert.Same(before, vm.HeaderSummary);
    }

    [AvaloniaFact]
    public async Task Tags_are_read_only_while_the_tag_list_is_on_screen()
    {
        using var t = new TempFolder();
        var (vm, counter) = await Loaded(t);
        using var _ = vm;
        vm.SelectedSideTab = SidePanelTab.Header;
        await vm.HeaderTask;
        Assert.Equal(0, counter.Reads);
        vm.ShowAllTags = true;
        await vm.HeaderTask;
        Assert.Equal(1, counter.Reads);
        Assert.NotEmpty(vm.HeaderRows);
        vm.SelectedSideTab = SidePanelTab.Measurements;
        vm.ActivePane.Step(1);
        await vm.ActivePane.LoadTask;
        await vm.HeaderTask;
        Assert.Equal(1, counter.Reads);
        vm.SelectedSideTab = SidePanelTab.Header;
        await vm.HeaderTask;
        Assert.Equal(2, counter.Reads);
    }

    [AvaloniaFact]
    public async Task Typing_a_filter_shows_the_tag_list_and_clearing_it_returns_to_the_summary()
    {
        using var t = new TempFolder();
        var (vm, _) = await Loaded(t);
        using var _ = vm;
        vm.SelectedSideTab = SidePanelTab.Header;
        Assert.False(vm.IsTagListShown);
        vm.HeaderFilter = "kvp";
        Assert.True(vm.IsTagListShown);
        Assert.True(vm.IsTagListOnScreen);
        await vm.HeaderTask;
        Assert.NotEmpty(vm.HeaderRows);
        vm.HeaderFilter = string.Empty;
        Assert.False(vm.IsTagListShown);
        Assert.False(vm.IsTagListOnScreen);
    }

    [AvaloniaFact]
    public async Task Header_items_group_the_tags_with_counts_and_private_collapsed()
    {
        using var t = new TempFolder();
        using var vm = await WithFixedRows(t);
        var rows = FixedRows();
        Assert.Equal(6, vm.HeaderItems.Count);
        Assert.Equal(new HeaderGroupItem("Acquisition", 2, true), vm.HeaderItems[0]);
        Assert.Equal("(0018,0050)", ((HeaderTagItem)vm.HeaderItems[1]).Row.Tag);
        Assert.Equal("(0018,0060)", ((HeaderTagItem)vm.HeaderItems[2]).Row.Tag);
        Assert.Equal(new HeaderGroupItem("Identification", 1, true), vm.HeaderItems[3]);
        var sequence = Assert.IsType<HeaderTagItem>(vm.HeaderItems[4]);
        Assert.False(sequence.IsExpanded);
        Assert.Equal(rows[2].Tag, sequence.Row.Tag);
        Assert.Equal(new HeaderGroupItem("Private", 1, false), vm.HeaderItems[5]);
        Assert.DoesNotContain(vm.HeaderItems, i => i is HeaderTagItem { Row.Depth: 1 });
    }

    [AvaloniaFact]
    public async Task Expanding_a_sequence_and_a_group_shows_their_rows()
    {
        using var t = new TempFolder();
        using var vm = await WithFixedRows(t);
        var sequence = vm.HeaderItems.OfType<HeaderTagItem>().Single(i => i.Row.IsSequence);
        vm.ToggleHeaderSequenceCommand.Execute(sequence);
        Assert.Contains(vm.HeaderItems, i => i is HeaderTagItem { Row.Depth: 1 });
        Assert.Contains(vm.HeaderItems, i => i is HeaderTagItem { Row.IsSequence: true, IsExpanded: true });
        var priv = vm.HeaderItems.OfType<HeaderGroupItem>().Single(g => g.Title == "Private");
        vm.ToggleHeaderGroupCommand.Execute(priv);
        Assert.Contains(vm.HeaderItems, i => i is HeaderTagItem { Row.Tag: "(0009,0010)" });
        Assert.Contains(vm.HeaderItems, i => i is HeaderGroupItem { Title: "Private", IsExpanded: true });
        vm.ToggleHeaderGroupCommand.Execute(vm.HeaderItems.OfType<HeaderGroupItem>().Single(g => g.Title == "Identification"));
        Assert.DoesNotContain(vm.HeaderItems, i => i is HeaderTagItem { Row.Group: "Identification" });
    }

    [AvaloniaFact]
    public async Task A_filter_lists_matches_under_their_groups_and_counts_them()
    {
        using var t = new TempFolder();
        using var vm = await WithFixedRows(t);
        Assert.Equal("5 tags", vm.HeaderCountText);
        vm.HeaderFilter = "kvp";
        Assert.Equal("1 of 5 tags", vm.HeaderCountText);
        Assert.Equal(2, vm.HeaderItems.Count);
        Assert.Equal(new HeaderGroupItem("Acquisition", 1, true), vm.HeaderItems[0]);
        Assert.Equal("(0018,0060)", ((HeaderTagItem)vm.HeaderItems[1]).Row.Tag);
    }

    [AvaloniaFact]
    public async Task Header_filter_matches_tag_number_name_or_value_and_hides_the_rest()
    {
        using var t = new TempFolder();
        using var vm = await WithFixedRows(t);
        Assert.Equal(5, vm.HeaderRows.Count);

        vm.HeaderFilter = "0018,0060";
        Assert.Equal(new[] { "(0018,0060)" }, vm.HeaderRows.Select(r => r.Tag));
        vm.HeaderFilter = "ACME";
        Assert.Equal(new[] { "(0009,0010)" }, vm.HeaderRows.Select(r => r.Tag));
        vm.HeaderFilter = "kvp";
        Assert.Equal(new[] { "(0018,0060)" }, vm.HeaderRows.Select(r => r.Tag));
        vm.HeaderFilter = "slice";
        Assert.Equal(new[] { "(0018,0050)" }, vm.HeaderRows.Select(r => r.Tag));
    }

    [AvaloniaFact]
    public void Copying_the_summary_reports_in_the_status_line()
    {
        using var vm = new DicomViewerViewModel();
        vm.NotifySummaryCopied(true);
        Assert.Equal("Summary copied.", vm.StatusText);
        vm.NotifySummaryCopied(false);
        Assert.Equal("Could not copy the summary.", vm.StatusText);
    }

    [AvaloniaFact]
    public async Task Slice_position_row_shows_the_position_of_the_slice_shown()
    {
        using var t = new TempFolder();
        var (vm, _) = await Loaded(t);
        using var _ = vm;
        vm.SelectedSideTab = SidePanelTab.Header;
        string PositionRow() => vm.HeaderSummary.SelectMany(s => s.Rows).Single(r => r.Label == "Slice position").Value;
        Assert.Equal(vm.ActivePane.PositionText, PositionRow());
        var first = PositionRow();
        vm.ActivePane.Step(1);
        await vm.ActivePane.LoadTask;
        Assert.NotEmpty(vm.ActivePane.PositionText);
        Assert.Equal(vm.ActivePane.PositionText, PositionRow());
        Assert.NotEqual(first, PositionRow());

        // Another series: the row follows its position too.
        using var other = new TempFolder();
        SyntheticDicom.WriteCtSeries(other.Path, 3, sliceSpacing: 7);
        await vm.ImportPathsAsync(new[] { other.Path });
        vm.SelectedSideTab = SidePanelTab.Header;
        Assert.True(vm.DropSeries(vm.Series.Last(), vm.ActivePane));
        await vm.ActivePane.LoadTask;
        Assert.NotEmpty(vm.ActivePane.PositionText);
        Assert.Equal(vm.ActivePane.PositionText, PositionRow());
    }

    [AvaloniaFact]
    public async Task An_open_sequence_stays_open_when_another_slice_is_read()
    {
        using var t = new TempFolder();
        var (vm, _) = await Loaded(t);
        using var _ = vm;
        vm.HeaderReader = _ => FixedRows();
        vm.SelectedSideTab = SidePanelTab.Header;
        vm.ShowAllTags = true;
        await vm.HeaderTask;
        vm.ToggleHeaderSequenceCommand.Execute(vm.HeaderItems.OfType<HeaderTagItem>().Single(i => i.Row.IsSequence));
        Assert.Contains(vm.HeaderItems, i => i is HeaderTagItem { Row.Depth: 1 });

        vm.ActivePane.Step(1);
        await vm.ActivePane.LoadTask;
        await vm.HeaderTask;

        Assert.Contains(vm.HeaderItems, i => i is HeaderTagItem { Row.IsSequence: true, IsExpanded: true });
        Assert.Contains(vm.HeaderItems, i => i is HeaderTagItem { Row.Depth: 1 });
    }

    [AvaloniaFact]
    public async Task Clicking_a_heading_or_chevron_while_a_filter_is_set_does_nothing()
    {
        using var t = new TempFolder();
        using var vm = await WithFixedRows(t);
        vm.HeaderFilter = "e";
        var group = vm.HeaderItems.OfType<HeaderGroupItem>().First();
        var sequence = vm.HeaderItems.OfType<HeaderTagItem>().First(i => i.Row.IsSequence);
        vm.ToggleHeaderGroupCommand.Execute(group);
        vm.ToggleHeaderSequenceCommand.Execute(sequence);
        vm.HeaderFilter = string.Empty;
        Assert.Contains(vm.HeaderItems, i => i is HeaderGroupItem { Title: "Acquisition", IsExpanded: true });
        Assert.Contains(vm.HeaderItems, i => i is HeaderTagItem { Row.IsSequence: true, IsExpanded: false });
    }

    [AvaloniaFact]
    public async Task An_unexpected_read_error_shows_the_error_row_under_Header()
    {
        using var t = new TempFolder();
        var (vm, _) = await Loaded(t);
        using var _ = vm;
        vm.HeaderReader = _ => FixedRows();
        vm.SelectedSideTab = SidePanelTab.Header;
        vm.ShowAllTags = true;
        await vm.HeaderTask;
        Assert.NotEmpty(vm.HeaderRows);

        vm.HeaderReader = _ => throw new InvalidOperationException("boom");
        vm.ActivePane.Step(1);
        await vm.ActivePane.LoadTask;
        await vm.HeaderTask;

        var row = Assert.Single(vm.HeaderRows);
        Assert.Equal("Could not read the header", row.Name);
        Assert.Equal("boom", row.Value);
        Assert.Contains(vm.HeaderItems, i => i is HeaderGroupItem { Title: "Header" });
        Assert.DoesNotContain(vm.HeaderItems, i => i is HeaderGroupItem { Title: "Other" });
    }
}
