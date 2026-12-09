using System.ComponentModel;
using System.Text;
using Olympus_2.Models.Reporting;
using Olympus_2.Services;
using Olympus_2.Services.Reporting;
using Olympus_2.Tests.Reporting;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.ReportDesigner;

/// <summary>
/// The designer's Preview tab after round 2 of the UI/UX unification: the searchable session picker with its scope chip and the last
/// used session first (RPT-04), the "Out of date" pill (RPT-05), Fit Width on the canvas and in the shared viewer toolbar (RPT-06), and
/// the preview header's hand-off to the Site Workspace (RPT-09).
/// </summary>
public sealed class PreviewPickerTests
{
    private sealed class Host : ILayoutHost
    {
        public Host()
        {
            Layout = new ReportLayout();
            Layout.Body.Add(new ReportBlock { Type = "text", Id = "b1" });
        }

        public event PropertyChangedEventHandler? PropertyChanged;
        public ReportLayout Layout { get; private set; }
        public string? SelectedBlockId { get; set; }
        public bool CanEdit => true;
        public IReadOnlyList<TestChoice> TestChoices { get; } = Array.Empty<TestChoice>();
        public IReadOnlyList<string> SectionChoices { get; } = Array.Empty<string>();
        public bool Apply(LayoutEdit edit) => false;

        public void Edit()
        {
            Layout = new ReportLayout();
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Layout)));
        }
    }

    private static readonly PreviewSessionChoice NorthCt = new(1, "North Valley Hospital · CT 1 · 2026-11-18", new DateTime(2026, 11, 18), SiteId: 4, UnitId: 9);
    private static readonly PreviewSessionChoice RiversideRx = new(2, "Riverside Imaging · Acme RX-100 · 2026-11-20", new DateTime(2026, 11, 20), SiteId: 5, UnitId: 12);
    private static readonly PreviewSessionChoice NorthOld = new(3, "North Valley Hospital · CT 1 · 2026-01-02", new DateTime(2026, 1, 2), SiteId: 4, UnitId: 9);

    private static ReportPreviewSeams Seams() => new()
    {
        ListSessions = _ => new[] { NorthCt, RiversideRx, NorthOld },
        BuildContext = (_, _, _) => Task.FromResult(ReportTestContext.Sample()),
        Render = (_, _, _, _) => Task.FromResult(Encoding.ASCII.GetBytes("%PDF-fake")),
        PageTexts = _ => new[] { "page one" },
        CreateViewer = _ => null
    };

    [Fact]
    public void The_search_narrows_the_picker_by_site_unit_or_date_and_keeps_the_chosen_session()
    {
        using var vm = new ReportPreviewViewModel(new Host(), "CT", Seams());
        Assert.Equal(RiversideRx, vm.SelectedSession);   // newest first
        Assert.Equal("3 sessions", vm.SessionCountText);

        vm.SessionSearch = "north 2026-01";

        Assert.Equal(new[] { RiversideRx, NorthOld }, vm.Sessions);   // the chosen one stays listed, so the picker never loses it
        Assert.Equal(RiversideRx, vm.SelectedSession);
        Assert.Equal("2 of 3 sessions", vm.SessionCountText);

        vm.SessionSearch = string.Empty;
        Assert.Equal(3, vm.Sessions.Count);
    }

    [Fact]
    public void The_scope_chip_names_the_modality_or_all_modalities()
    {
        using var ct = new ReportPreviewViewModel(new Host(), "CT", Seams());
        using var any = new ReportPreviewViewModel(new Host(), "Any", Seams());

        Assert.Equal("CT", ct.ScopeText);
        Assert.Equal("All modalities", any.ScopeText);
        Assert.False(ct.IsLoadingSessions);
        Assert.True(ct.SessionsTask.IsCompleted);
    }

    [Fact]
    public void The_last_used_session_comes_first_and_is_chosen_before_the_first_preview()
    {
        using var vm = new ReportPreviewViewModel(new Host(), "CT", Seams());

        vm.LastUsedSessionId = NorthOld.SessionId;

        Assert.Equal(NorthOld, vm.Sessions[0]);
        Assert.Equal(NorthOld, vm.SelectedSession);
        Assert.Equal(NorthOld.Label, vm.SessionTitle);
    }

    [Fact]
    public async Task A_preview_remembers_its_session_and_an_edit_marks_it_out_of_date()
    {
        var host = new Host();
        using var vm = new ReportPreviewViewModel(host, "CT", Seams());
        vm.SelectedSession = NorthCt;
        Assert.False(vm.IsOutOfDate);

        await vm.RefreshAsync();
        Assert.Equal(NorthCt.SessionId, vm.LastUsedSessionId);
        Assert.Equal(NorthCt, vm.Sessions[0]);
        Assert.False(vm.IsOutOfDate);

        host.Edit();
        Assert.True(vm.IsOutOfDate);

        await vm.RefreshAsync();
        Assert.False(vm.IsOutOfDate);
    }

    [Fact]
    public void Open_in_Site_Workspace_names_the_test_on_its_sites_Tests_tab()
    {
        var request = ReportPreviewViewModel.HandOffFor(NorthCt);

        Assert.NotNull(request);
        Assert.Equal(SiteWorkspaceRequest.Test(4, 9, NorthCt.SessionId), request);
        Assert.Equal(WorkspaceTabKind.Tests, request!.Tab);
        Assert.Null(ReportPreviewViewModel.HandOffFor(NorthCt with { SiteId = null }));
        Assert.Null(ReportPreviewViewModel.HandOffFor(null));
    }

    [Fact]
    public void Open_in_Site_Workspace_hides_without_a_site_or_without_the_shell()
    {
        using var vm = new ReportPreviewViewModel(new Host(), "CT", Seams());
        vm.SelectedSession = NorthCt with { SiteId = null };
        Assert.False(vm.CanOpenInSiteWorkspace);
        vm.SelectedSession = NorthCt;
        Assert.Equal(SiteWorkspaceNavigator.IsAvailable, vm.CanOpenInSiteWorkspace);
    }

    [Theory]
    [InlineData(768.0, 100.0)]    // 720 sheet + 48 padding and scroll bar
    [InlineData(1128.0, 150.0)]
    [InlineData(200.0, SheetZoom.Min)]
    [InlineData(5000.0, SheetZoom.Max)]
    public void Fit_Width_on_the_canvas_fills_the_canvas_with_one_sheet(double canvasWidth, double zoom) =>
        Assert.Equal(zoom, SheetZoom.FitWidth(canvasWidth));

    [Theory]
    [InlineData(944.0, 100.0)]    // 880 page + 64 margins
    [InlineData(1384.0, 150.0)]
    [InlineData(100.0, DocumentViewerViewModel.MinZoom)]
    public void Fit_Width_in_the_viewer_toolbar_fills_the_page_area(double areaWidth, double zoom) =>
        Assert.Equal(zoom, DocumentViewerViewModel.FitWidthZoom(areaWidth));
}
