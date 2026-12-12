using System.ComponentModel;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Reporting;
using Olympus_2.Models.Testing;
using Olympus_2.Services.Reporting;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.Reporting;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using Window = Avalonia.Controls.Window;
using TestResult = Olympus_2.Models.Testing.TestResult;

namespace Olympus_2.Tests.ReportDesigner;

/// <summary>
/// The block palette and the preview pane of the report designer (Stage D, D3.11): the palette's entries and where an insert goes, the preview's
/// session list, Client Copy, Refresh Preview (newest render wins, failures shown, markers going stale, one real PDF), and the real
/// <see cref="BlockPalettePane"/> and <see cref="ReportPreviewPane"/> drawn in a headless window.
/// </summary>
public sealed class PreviewTests : IDisposable
{
    private TestDatabase? _db;
    private readonly List<string> _files = new();

    public void Dispose()
    {
        GlobalConfig.currentUser = null;
        _db?.Dispose();
        foreach (var file in _files.Where(File.Exists)) File.Delete(file);
    }

    // ------------------------------------------------------------------ helpers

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

        public IReadOnlyList<TestChoice> TestChoices { get; } = Array.Empty<TestChoice>();

        public IReadOnlyList<string> SectionChoices { get; } = Array.Empty<string>();

        public List<LayoutEdit> Applied { get; } = new();

        public bool Apply(LayoutEdit edit)
        {
            Applied.Add(edit);
            if (!edit.Ok) return false;
            Replace(edit.Layout);
            return true;
        }

        /// <summary>The draft changes (an edit, an undo): a new layout object and a change notice.</summary>
        public void Replace(ReportLayout layout)
        {
            Layout = layout;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Layout)));
        }
    }

    private static ReportBlock Block(string type, string id) => new() { Type = type, Id = id };

    private static FakeHost HostWith(params ReportBlock[] body)
    {
        var layout = new ReportLayout();
        layout.Body.AddRange(body);
        return new FakeHost(layout);
    }

    private static List<string> BodyTypes(FakeHost host) => host.Layout.Body.Select(b => b.Type).ToList();

    // ------------------------------------------------------------------ the palette

    [Fact]
    public void The_palette_lists_every_catalogue_type_then_every_preset()
    {
        var vm = new BlockPaletteViewModel(HostWith());

        var catalogue = BlockCatalogue.All;
        Assert.Equal(28, catalogue.Count);
        Assert.Equal(catalogue.Select(d => d.Type), vm.Entries.Take(catalogue.Count).Select(e => e.Id));
        Assert.All(vm.Entries.Take(catalogue.Count), e => Assert.False(e.IsPreset));
        Assert.Equal(catalogue.Select(d => d.Label), vm.Entries.Take(catalogue.Count).Select(e => e.Label));

        var presets = vm.Entries.Skip(catalogue.Count).ToList();
        Assert.Equal(BlockPresets.All.Select(p => BlockPresets.PresetPrefix + p.Key), presets.Select(e => e.Id));
        Assert.Equal(BlockPresets.All.Select(p => p.Label), presets.Select(e => e.Label));
        Assert.All(presets, e => Assert.True(e.IsPreset));

        Assert.Equal(new[] { "Blocks", "Presets" }, vm.Groups.Select(g => g.Name));
        Assert.Equal(catalogue.Count, vm.Groups[0].Entries.Count);
        Assert.Equal(presets.Count, vm.Groups[1].Entries.Count);
        Assert.All(vm.Entries, e => Assert.False(string.IsNullOrWhiteSpace(e.Hint)));
        Assert.Equal("Body only", vm.Entries.Single(e => e.Id == "pageBreak").Hint);
        Assert.Equal("Body only", vm.Entries.Single(e => e.Id == "coverPage").Hint);
        Assert.Equal(new[] { "Page Data Table", "Data Chart", "Cover Page" },
            vm.Entries.Where(e => e.Id is "pageData" or "dataChart" or "coverPage").Select(e => e.Label));
        Assert.All(vm.Entries.Where(e => e.Id is "pageData" or "dataChart" or "coverPage"), e => Assert.NotEqual(Lucide.Avalonia.LucideIconKind.Square, e.Icon));
        Assert.Equal("Body, columns", vm.Entries.Single(e => e.Id == "infoPanel").Hint);
    }

    [Fact]
    public void Insert_after_the_selected_block_places_the_new_block_right_after_it_and_selects_it()
    {
        var host = HostWith(Block("text", "b1"), Block("text", "b2"));
        host.SelectedBlockId = "b1";
        var vm = new BlockPaletteViewModel(host);

        var ok = vm.InsertAfterSelected(vm.Entries.Single(e => e.Id == "heading"));

        Assert.True(ok);
        Assert.Equal(new[] { "text", "heading", "text" }, BodyTypes(host));
        Assert.Equal("b1", host.Layout.Body[0].Id);
        Assert.Equal("b2", host.Layout.Body[2].Id);
        Assert.Equal(host.Layout.Body[1].Id, host.SelectedBlockId);
        Assert.Equal(string.Empty, vm.Message);
    }

    [Fact]
    public void Insert_with_nothing_selected_goes_to_the_end_of_the_body()
    {
        var host = HostWith(Block("text", "b1"), Block("text", "b2"));
        var vm = new BlockPaletteViewModel(host);

        Assert.True(vm.InsertAfterSelected(vm.Entries.Single(e => e.Id == "spacer")));

        Assert.Equal(new[] { "text", "text", "spacer" }, BodyTypes(host));
        Assert.Equal(host.Layout.Body[2].Id, host.SelectedBlockId);
    }

    [Fact]
    public void A_preset_goes_after_the_selected_block_and_arrives_with_its_properties()
    {
        var host = HostWith(Block("text", "b1"));
        host.SelectedBlockId = "b1";
        var vm = new BlockPaletteViewModel(host);

        Assert.True(vm.InsertAfterSelected(vm.Entries.Single(e => e.Id == "preset:failedOnly")));

        var added = host.Layout.Body[1];
        Assert.Equal("summaryTable", added.Type);
        Assert.Equal("failed", added.Str("filter"));
        Assert.Equal(added.Id, host.SelectedBlockId);
    }

    [Fact]
    public void The_page_header_and_footer_presets_go_to_the_header_and_the_footer_even_with_a_body_block_selected()
    {
        var host = HostWith(Block("text", "b1"));
        host.SelectedBlockId = "b1";
        var vm = new BlockPaletteViewModel(host);

        Assert.True(vm.InsertAfterSelected(vm.Entries.Single(e => e.Id == "preset:pageHeader")));
        host.SelectedBlockId = "b1";
        Assert.True(vm.InsertAfterSelected(vm.Entries.Single(e => e.Id == "preset:pageFooter")));

        Assert.Single(host.Layout.Header);
        Assert.Equal("text", host.Layout.Header[0].Type);
        Assert.Contains("{site.name}", host.Layout.Header[0].Str("text"));
        Assert.Single(host.Layout.Footer);
        Assert.Equal("Page {page.number} of {page.count}", host.Layout.Footer[0].Str("text"));
        Assert.Single(host.Layout.Body);
    }

    [Fact]
    public void A_block_that_may_not_go_after_the_selected_block_falls_back_to_the_end_of_the_body()
    {
        var host = HostWith(Block("text", "b2"));
        host.Layout.Header.Add(Block("text", "b1"));
        host.SelectedBlockId = "b1";   // in the header, where an info panel is not allowed
        var vm = new BlockPaletteViewModel(host);

        Assert.True(vm.InsertAfterSelected(vm.Entries.Single(e => e.Id == "infoPanel")));

        Assert.Single(host.Layout.Header);
        Assert.Equal(new[] { "text", "infoPanel" }, BodyTypes(host));
    }

    [Fact]
    public void A_read_only_draft_refuses_the_insert_and_disables_the_command()
    {
        var host = HostWith(Block("text", "b1"));
        host.CanEdit = false;
        var vm = new BlockPaletteViewModel(host);
        var entry = vm.Entries.Single(e => e.Id == "heading");
        var before = host.Layout;

        Assert.False(vm.CanEdit);
        Assert.False(vm.InsertCommand.CanExecute(entry));
        Assert.False(vm.InsertAfterSelected(entry));

        Assert.Equal(BlockPropertiesViewModel.ReadOnlyMessage, vm.Message);
        Assert.True(vm.HasMessage);
        Assert.Empty(host.Applied);
        Assert.Same(before, host.Layout);

        host.CanEdit = true;
        Assert.True(vm.InsertCommand.CanExecute(entry));
        vm.InsertCommand.Execute(entry);
        Assert.Equal(2, host.Layout.Body.Count);
    }

    [Fact]
    public void A_refused_placement_puts_the_reason_in_the_message_and_changes_nothing()
    {
        // columns > columns > text: a third level of columns is refused.
        var layout = new ReportLayout();
        var outer = LayoutEditor.Insert(layout, "columns", new BlockTarget(BlockTarget.Body, null, 0, 0));
        var inner = LayoutEditor.Insert(outer.Layout, "columns", new BlockTarget(BlockTarget.Body, outer.BlockId, 0, 0));
        var text = LayoutEditor.Insert(inner.Layout, "text", new BlockTarget(BlockTarget.Body, inner.BlockId, 0, 0));
        var host = new FakeHost(text.Layout) { SelectedBlockId = text.BlockId };
        var before = host.Layout;
        var vm = new BlockPaletteViewModel(host);

        var ok = vm.InsertAfterSelected(vm.Entries.Single(e => e.Id == "columns"));

        Assert.False(ok);
        Assert.False(string.IsNullOrWhiteSpace(vm.Message));
        Assert.Same(before, host.Layout);
        Assert.Equal(text.BlockId, host.SelectedBlockId);
    }

    // ------------------------------------------------------------------ the preview: seams

    private static readonly byte[] FakePdf = Encoding.ASCII.GetBytes("%PDF-fake");

    private static PreviewSessionChoice Choice(int id, string label, int day) => new(id, label, new DateTime(2026, 3, day));

    private static ReportPreviewSeams Seams(
        Func<ReportLayout, ReportContext, RenderOptions, CancellationToken, Task<byte[]>>? render = null,
        Func<PreviewSessionChoice, ReportLayout, CancellationToken, Task<ReportContext>>? build = null,
        Func<byte[], IReadOnlyList<string>>? pageTexts = null,
        IReadOnlyList<PreviewSessionChoice>? sessions = null) => new()
    {
        ListSessions = _ => sessions ?? new[] { Choice(1, "Riverside Imaging · Acme RX-100 · 2026-03-02", 2) },
        BuildContext = build ?? ((_, _, _) => Task.FromResult(ReportTestContext.Sample())),
        Render = render ?? ((_, _, _, _) => Task.FromResult(FakePdf)),
        PageTexts = pageTexts ?? (_ => new[] { "page one" }),
        CreateViewer = _ => null
    };

    [Fact]
    public void The_session_list_is_sorted_newest_first_and_the_newest_is_chosen()
    {
        var host = HostWith(Block("text", "b1"));
        var sessions = new[] { Choice(1, "old", 1), Choice(3, "newest", 20), Choice(2, "middle", 10) };

        using var vm = new ReportPreviewViewModel(host, "Any", Seams(sessions: sessions));

        Assert.Equal(new[] { "newest", "middle", "old" }, vm.Sessions.Select(s => s.Label));
        Assert.Equal(3, vm.SelectedSession!.SessionId);
        Assert.True(vm.RefreshPreviewCommand.CanExecute(null));
    }

    [Fact]
    public async Task With_no_complete_test_session_nothing_is_chosen_and_Refresh_Preview_is_disabled()
    {
        var host = HostWith(Block("text", "b1"));
        using var vm = new ReportPreviewViewModel(host, "Any", Seams(sessions: Array.Empty<PreviewSessionChoice>()));

        Assert.Null(vm.SelectedSession);
        Assert.Null(vm.Facts);
        Assert.False(vm.RefreshPreviewCommand.CanExecute(null));

        await vm.RefreshAsync();

        Assert.Null(vm.PreviewPdf);
        Assert.False(vm.HasError);
    }

    /// <summary>A unit of another modality, a draft and completed sessions of two dates are all in the database; the picker lists the right ones.</summary>
    [Fact]
    public async Task The_session_picker_lists_only_complete_test_sessions_of_the_scope_newest_first()
    {
        _db = TestDatabase.Create(includeSuites: true);
        _db.SkipAdminPasswordChange();
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        var (site, room) = _db.AddSiteAndUnit();
        EquipmentManager.AddUnit(new Units
        {
            SiteID = site.SiteID, Modality = Modalities.XRayPortable, Make = "GE", Model = "AMX", SerialNumber = "SN-2", Room = "1", Department = "Radiology"
        });
        var portable = EquipmentManager.GetUnits().Single(u => u.SerialNumber == "SN-2");

        int Save(Units unit, DateTime date, string status)
        {
            var session = new TestSession
            {
                UnitId = unit.id!.Value, UnitType = unit.Modality!, TestType = "Annual survey", Physicist = "Tester", TestDate = date,
                Status = status, ProtocolName = "Sample", ProtocolVersion = 1,
                Results = { new TestResult { TestId = "t1", TestName = "Test one", Section = "General", ResultValue = 1, Status = TestStatus.Pass, SortOrder = 1 } }
            };
            TestManager.SaveSession(session);
            return session.Id!.Value;
        }

        var older = Save(room, new DateTime(2026, 1, 10), TestSession.Complete);
        var newer = Save(room, new DateTime(2026, 3, 1), TestSession.Complete);
        Save(room, new DateTime(2026, 4, 1), TestSession.Draft);
        var other = Save(portable, new DateTime(2026, 2, 1), TestSession.Complete);
        var host = HostWith(Block("text", "b1"));
        var seams = new ReportPreviewSeams { BuildContext = (_, _, _) => Task.FromResult(ReportTestContext.Sample()), CreateViewer = _ => null };

        using var scoped = new ReportPreviewViewModel(host, Modalities.XRayRoom, seams);
        using var any = new ReportPreviewViewModel(host, "Any", seams);
        await scoped.SessionsTask;   // the sessions are listed off the UI thread (RPT-04), then the newest is chosen
        await scoped.FactsTask;
        await any.SessionsTask;   // the sessions are listed off the UI thread (RPT-04), then the newest is chosen
        await any.FactsTask;

        Assert.Equal(new[] { newer, older }, scoped.Sessions.Select(s => s.SessionId));
        Assert.Equal("Test Hospital · Siemens Ysio · 2026-03-01", scoped.Sessions[0].Label);
        Assert.Equal(new[] { newer, other, older }, any.Sessions.Select(s => s.SessionId));
        Assert.Equal(newer, scoped.SelectedSession!.SessionId);
    }

    [Fact]
    public async Task Client_Copy_is_on_by_default_and_the_choice_reaches_the_render_with_anchors_on()
    {
        var host = HostWith(Block("text", "b1"));
        var seen = new List<RenderOptions>();
        using var vm = new ReportPreviewViewModel(host, "Any", Seams(render: (_, _, options, _) =>
        {
            seen.Add(options);
            return Task.FromResult(FakePdf);
        }));

        Assert.True(vm.ClientCopy);
        await vm.RefreshAsync();
        vm.ClientCopy = false;
        await vm.RefreshAsync();

        Assert.Equal(2, seen.Count);
        Assert.True(seen[0].ClientCopy);
        Assert.False(seen[1].ClientCopy);
        Assert.All(seen, o => Assert.True(o.Anchors));
    }

    [Fact]
    public async Task A_refresh_shows_the_pdf_the_page_map_and_the_facts_and_markers_go_stale_when_the_draft_changes()
    {
        var host = HostWith(Block("text", "b1"), Block("text", "b2"));
        using var vm = new ReportPreviewViewModel(host, "Any", Seams(pageTexts: _ => new[] { "@@b1@@ first page", "@@b2@@ second page" }));
        await vm.SessionsTask;   // the sessions are listed off the UI thread (RPT-04), then the newest is chosen
        await vm.FactsTask;
        Assert.False(vm.MarkersStale);
        Assert.Null(vm.PageMap);

        await vm.RefreshAsync();

        Assert.False(vm.IsBusy);
        Assert.False(vm.HasError);
        Assert.True(File.Exists(vm.PreviewPdf));
        Assert.Equal(FakePdf, File.ReadAllBytes(vm.PreviewPdf!));
        Assert.Equal(2, vm.PageMap!.PageCount);
        Assert.Equal(1, vm.PageMap.FirstPage("b1"));
        Assert.Equal(2, vm.PageMap.FirstPage("b2"));
        Assert.False(vm.MarkersStale);

        host.Replace(host.Layout);   // an edit: a change notice for the layout
        Assert.True(vm.MarkersStale);

        await vm.RefreshAsync();
        Assert.False(vm.MarkersStale);
    }

    [Fact]
    public async Task The_facts_of_the_chosen_test_session_are_there_before_any_refresh()
    {
        var host = HostWith(Block("text", "b1"));
        var rendered = 0;
        using var vm = new ReportPreviewViewModel(host, "Any", Seams(
            render: (_, _, _, _) =>
            {
                rendered++;
                return Task.FromResult(FakePdf);
            },
            build: (_, _, _) =>
            {
                var context = ReportTestContext.Sample();
                context.Session.OverallResult = "Fail";
                return Task.FromResult(context);
            }));

        await vm.SessionsTask;   // the sessions are listed off the UI thread (RPT-04), then the newest is chosen
        await vm.FactsTask;

        var facts = vm.Facts!;
        Assert.Equal(3, facts.TestCount);
        Assert.Equal(1, facts.FailedCount);
        Assert.Equal(5, facts.ReadingCount);
        Assert.Equal("Riverside Imaging", facts.SiteName);
        Assert.Equal("Acme RX-100", facts.UnitLabel);
        Assert.Equal("Pat Physicist", facts.PhysicistName);
        Assert.Equal("Fail", facts.ResultText);
        Assert.Equal(new DateTime(2026, 3, 2), facts.SessionDate);
        Assert.Equal(0, rendered);
        Assert.Null(vm.PreviewPdf);
    }

    [Fact]
    public async Task The_newest_render_wins_when_two_refreshes_overlap()
    {
        var host = HostWith(Block("text", "b1"));
        var gate = new TaskCompletionSource();
        var calls = 0;
        using var vm = new ReportPreviewViewModel(host, "Any", Seams(render: async (_, _, _, _) =>
        {
            var n = Interlocked.Increment(ref calls);
            if (n == 1) await gate.Task;   // the first render is slow
            return Encoding.ASCII.GetBytes("%PDF-render-" + n);
        }));

        var slow = vm.RefreshAsync();
        var fast = vm.RefreshAsync();
        await fast;
        var shown = vm.PreviewPdf;
        Assert.Equal("%PDF-render-2", File.ReadAllText(shown!));

        gate.SetResult();
        await slow;

        Assert.Equal(shown, vm.PreviewPdf);
        Assert.Equal("%PDF-render-2", File.ReadAllText(vm.PreviewPdf!));
        Assert.False(vm.IsBusy);
        Assert.False(vm.HasError);
    }

    [Fact]
    public async Task A_render_that_fails_shows_the_error_and_never_throws()
    {
        var host = HostWith(Block("text", "b1"));
        using var vm = new ReportPreviewViewModel(host, "Any", Seams(render: (_, _, _, _) => throw new InvalidOperationException("boom in the renderer")));

        await vm.RefreshAsync();

        Assert.True(vm.HasError);
        Assert.Contains("boom in the renderer", vm.Error);
        Assert.False(vm.IsBusy);
        Assert.Null(vm.PreviewPdf);
        Assert.Null(vm.PageMap);

        // A context that cannot be built is the same: a message, no exception; the next good refresh clears it.
        using var vm2 = new ReportPreviewViewModel(host, "Any", Seams(build: (_, _, _) => throw new InvalidOperationException("no such session")));
        await vm2.RefreshAsync();
        Assert.Contains("no such session", vm2.Error);
    }

    [Fact]
    public async Task A_good_refresh_after_a_failure_clears_the_error_and_older_preview_files_are_deleted()
    {
        var host = HostWith(Block("text", "b1"));
        var fail = true;
        using var vm = new ReportPreviewViewModel(host, "Any", Seams(render: (_, _, _, _) =>
            fail ? throw new InvalidOperationException("first try fails") : Task.FromResult(FakePdf)));

        await vm.RefreshAsync();
        Assert.True(vm.HasError);

        fail = false;
        await vm.RefreshAsync();
        Assert.False(vm.HasError);
        var first = vm.PreviewPdf!;
        Assert.True(File.Exists(first));

        await vm.RefreshAsync();
        var second = vm.PreviewPdf!;
        Assert.NotEqual(first, second);
        Assert.False(File.Exists(first));
        Assert.True(File.Exists(second));

        vm.Dispose();
        Assert.False(File.Exists(second));
    }

    [AvaloniaFact]
    public async Task A_real_report_is_rendered_end_to_end_for_a_stored_test_session()
    {
        _db = TestDatabase.Create(includeSuites: true);
        _db.SkipAdminPasswordChange();
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        var (_, unit) = _db.AddSiteAndUnit();
        var session = new TestSession
        {
            UnitId = unit.id!.Value, UnitType = unit.Modality!, TestType = "Annual survey", Physicist = "Tester", TestDate = new DateTime(2026, 3, 1),
            Status = TestSession.Complete, ProtocolName = "Sample", ProtocolVersion = 1,
            Results = { new TestResult { TestId = "t1", TestName = "Test one", Section = "General", ResultValue = 1, Status = TestStatus.Pass, SortOrder = 1 } }
        };
        TestManager.SaveSession(session);

        var layout = new ReportLayout();
        layout.Body.Add(new ReportBlock { Type = "text", Id = "b1", Props = new System.Text.Json.Nodes.JsonObject { ["text"] = "Preview of {site.name}" } });
        layout.Body.Add(new ReportBlock { Type = "summaryTable", Id = "b2" });
        var host = new FakeHost(layout);
        using var vm = new ReportPreviewViewModel(host, unit.Modality!);
        await vm.SessionsTask;   // the sessions are listed off the UI thread (RPT-04), then the newest is chosen
        await vm.FactsTask;
        Assert.Equal(1, vm.Facts!.TestCount);
        Assert.Equal("Test Hospital", vm.Facts.SiteName);

        await vm.RefreshAsync();

        Assert.False(vm.HasError, vm.Error);
        Assert.False(vm.IsBusy);
        var bytes = File.ReadAllBytes(vm.PreviewPdf!);
        Assert.Equal("%PDF", Encoding.ASCII.GetString(bytes, 0, 4));
        Assert.NotNull(vm.PageMap);
        Assert.True(vm.PageMap!.PageCount >= 1);
        Assert.Equal(1, vm.PageMap.FirstPage("b1"));
        Assert.Equal(1, vm.PageMap.FirstPage("b2"));
        Assert.False(vm.MarkersStale);

        await vm.Viewer!.LoadTask;
        Assert.True(vm.Viewer.PageCount >= 1);
        Assert.NotNull(vm.Viewer.Picture);
    }

    // ------------------------------------------------------------------ the real panes, drawn

    private static Window ShowIn(Control pane, double width = 420, double height = 3600)
    {
        var window = new Window { Width = width, Height = height, Content = pane };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    private static T Named<T>(Visual root, string name) where T : Control =>
        root.GetVisualDescendants().OfType<T>().Single(c => c.Name == name);

    private static List<string?> Labels(Visual root) =>
        root.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text).ToList();

    [AvaloniaFact]
    public void The_block_palette_pane_draws_every_entry_in_its_two_groups()
    {
        var host = HostWith(Block("text", "b1"));
        var vm = new BlockPaletteViewModel(host);
        var pane = new BlockPalettePane { DataContext = vm };
        var window = ShowIn(pane, 420, 7200);   // tall enough that every entry is realized
        try
        {
            Assert.True(pane.Bounds.Width > 0 && pane.Bounds.Height > 0, $"pane bounds {pane.Bounds}");
            var labels = Labels(pane);
            foreach (var label in new[] { "Blocks", "Presets" })
                Assert.Contains(label, labels);
            foreach (var entry in vm.Entries)
                Assert.Contains(entry.Label, labels);

            var items = pane.GetVisualDescendants().OfType<ListBoxItem>().ToList();
            Assert.Equal(vm.Entries.Count, items.Count);
            Assert.All(items, i => Assert.True(i.Bounds.Width > 0 && i.Bounds.Height > 0));
            Assert.False(Named<TextBlock>(pane, "MessageText").IsEffectivelyVisible);

            host.CanEdit = false;
            vm.InsertAfterSelected(vm.Entries[0]);
            Dispatcher.UIThread.RunJobs();
            Assert.True(Named<TextBlock>(pane, "MessageText").IsEffectivelyVisible);
            Assert.Equal(BlockPropertiesViewModel.ReadOnlyMessage, Named<TextBlock>(pane, "MessageText").Text);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task The_preview_pane_draws_the_controls_the_error_and_the_rendered_page()
    {
        var host = HostWith(Block("text", "b1"));
        var failing = true;
        var gate = new TaskCompletionSource();
        var vm = new ReportPreviewViewModel(host, "Any", new ReportPreviewSeams
        {
            ListSessions = _ => new[] { Choice(1, "Riverside Imaging · Acme RX-100 · 2026-03-02", 2), Choice(2, "Riverside Imaging · Acme RX-100 · 2026-03-01", 1) },
            BuildContext = (_, _, _) => Task.FromResult(ReportTestContext.Sample()),
            Render = async (layout, context, options, _) =>
            {
                await gate.Task;
                return failing ? throw new InvalidOperationException("the preview broke") : ReportRenderer.Render(layout, context, options);
            }
        });
        var pane = new ReportPreviewPane { DataContext = vm };
        var window = ShowIn(pane, 420, 900);
        try
        {
            Assert.True(pane.Bounds.Width > 0 && pane.Bounds.Height > 0, $"pane bounds {pane.Bounds}");
            var combo = Named<ComboBox>(pane, "SessionBox");
            Assert.Equal(2, combo.ItemCount);
            Assert.Same(vm.SelectedSession, combo.SelectedItem);
            var copy = Named<CheckBox>(pane, "ClientCopyBox");
            Assert.Equal("Client Copy", copy.Content);
            Assert.True(copy.IsChecked);
            var refresh = Named<Button>(pane, "RefreshButton");
            Assert.True(refresh.IsEffectivelyEnabled);
            Assert.Contains("Refresh Preview", Labels(pane));
            Assert.False(Named<ProgressBar>(pane, "BusyBar").IsEffectivelyVisible);
            Assert.False(Named<TextBlock>(pane, "ErrorText").IsEffectivelyVisible);
            Assert.True(Named<TextBlock>(pane, "EmptyText").IsEffectivelyVisible);

            // Busy while the render runs.
            var running = vm.RefreshAsync();
            Dispatcher.UIThread.RunJobs();
            Assert.True(Named<ProgressBar>(pane, "BusyBar").IsEffectivelyVisible);
            gate.SetResult();
            await running;
            Dispatcher.UIThread.RunJobs();

            // The failure is shown in the pane.
            Assert.False(Named<ProgressBar>(pane, "BusyBar").IsEffectivelyVisible);
            Assert.True(Named<TextBlock>(pane, "ErrorText").IsEffectivelyVisible);
            Assert.Contains("the preview broke", Named<TextBlock>(pane, "ErrorText").Text);

            // A good render shows the page in the inline viewer.
            failing = false;
            await vm.RefreshAsync();
            await vm.Viewer!.LoadTask;
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            Dispatcher.UIThread.RunJobs();

            Assert.False(Named<TextBlock>(pane, "ErrorText").IsEffectivelyVisible);
            Assert.False(Named<TextBlock>(pane, "EmptyText").IsEffectivelyVisible);
            Assert.Contains("of 1", Labels(pane));   // the shared viewer toolbar: Page [1] of 1
            var image = pane.GetVisualDescendants().OfType<Image>().Single(i => i.IsEffectivelyVisible);
            Assert.NotNull(image.Source);
            Assert.True(image.Bounds.Width > 0 && image.Bounds.Height > 0, $"page image bounds {image.Bounds}");

            // Zoom: Ctrl with the wheel and the buttons change it, the plain wheel does not, and a refresh keeps it.
            Assert.Contains("100 %", Labels(pane));
            Assert.False(pane.ZoomByWheel(-1, KeyModifiers.None));
            Assert.Equal(100, vm.Viewer.Zoom);
            Assert.True(pane.ZoomByWheel(-1, KeyModifiers.Control));
            Assert.Equal(75, vm.Viewer.Zoom);
            Assert.True(pane.ZoomByWheel(1, KeyModifiers.Control));
            Named<Button>(pane, "ZoomInButton").Command!.Execute(null);
            Assert.Equal(125, vm.Zoom);
            Dispatcher.UIThread.RunJobs();
            Assert.Contains("125 %", Labels(pane));
            Named<Button>(pane, "ZoomOutButton").Command!.Execute(null);
            Named<Button>(pane, "ZoomOutButton").Command!.Execute(null);
            Assert.Equal(75, vm.Zoom);

            await vm.RefreshAsync();
            await vm.Viewer!.LoadTask;
            Assert.Equal(75, vm.Viewer.Zoom);
            Named<Button>(pane, "ZoomResetButton").Command!.Execute(null);
            Assert.Equal(100, vm.Zoom);
        }
        finally
        {
            window.Close();
            vm.Dispose();
        }
    }
}
