using System.IO.Compression;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.Integration;
using Olympus_2.ViewModels;
using Avalonia.Input;
using Olympus_2.Views;
using ShadUI;
using Window = Avalonia.Controls.Window;
using Olympus_2.Tests.TestSupport;

namespace Olympus_2.Tests.ViewModels;

public class PerformanceAveragesTests
{
    private static ResultPoint Point(int unit, int session, int year, string test, double? value, string status,
        double? min = -7, double? max = 7) =>
        new(unit, session, new DateTime(year, 6, 1), test, test == "waterHu" ? "CT number of water" : "Noise", "Image quality",
            TestMethods.Deviation, value, "HU", 1, status, min, max);

    [Fact]
    public void Averages_spread_and_pass_rates_are_worked_out_from_completed_results()
    {
        TestEnvironment.UseInvariantNumbers();
        var points = new List<ResultPoint>
        {
            Point(1, 1, 2025, "waterHu", 0, TestStatus.Pass), Point(1, 2, 2026, "waterHu", 2, TestStatus.Pass),
            Point(2, 3, 2026, "waterHu", 10, TestStatus.Fail),
            Point(1, 2, 2026, "noise", 5.0, TestStatus.Pass, null, null), Point(2, 3, 2026, "noise", 6.0, TestStatus.Pass, null, null),
            Point(2, 3, 2026, "skipped", null, TestStatus.NotPerformed)          // not counted
        };

        var s = PerformanceAverages.Summarize(ModalityGroup.CT, "GE", "Revolution", unitCount: 3, siteCount: 2, points);
        var water = s.Metrics.Single(m => m.TestId == "waterHu");
        Assert.Equal(4, water.Mean!.Value, 6);
        Assert.Equal(Math.Sqrt(28), water.StandardDeviation!.Value, 6);
        Assert.Equal(0.0, water.Min);
        Assert.Equal(10.0, water.Max);
        Assert.Equal(3, water.Results);
        Assert.Equal(2, water.Units);
        Assert.Equal(2.0 / 3, water.PassRate!.Value, 6);
        Assert.Equal("± 7.0 HU", water.LimitText);
        Assert.DoesNotContain(s.Metrics, m => m.TestId == "skipped");

        Assert.Equal(4.0 / 5, s.OverallPassRate!.Value, 6);
        Assert.Equal(3, s.SessionCount);
        Assert.Equal(2, s.UnitsWithResults);
        Assert.Equal(3, s.UnitCount);
        Assert.Equal("waterHu", s.Headline!.TestId);
        Assert.Equal(new[] { 2025, 2026 }, s.HeadlineTrend.Select(t => t.Year));
        Assert.Equal(6, s.HeadlineTrend[1].Mean, 6);           // (2 + 10) / 2, one value per unit
    }

    [Fact]
    public void Units_of_the_same_make_and_model_in_olympus_are_found_linked_or_not()
    {
        using var db = TestDatabase.Create();
        var (site, _) = db.AddSiteAndUnit();
        var modelId = ReferenceDataManager.AddReferenceModel(new ReferenceModel { Modality = ModalityGroup.CT, Make = "GE", Model = "Revolution" });
        using (var c = db.Open())
        {
            foreach (var (modality, make, model, serial, link) in new[]
                     {
                         (Modalities.CT, "GE", "Revolution", "CT-1", true),
                         (Modalities.CT, " ge ", "REVOLUTION", "CT-2", false),    // unlinked: spacing and case don't matter
                         (Modalities.XRayRoom, "GE", "Revolution", "XR-9", false), // another modality
                         (Modalities.CT, "GE", "Revolution EVO", "CT-3", false)    // another model
                     })
            {
                using var cmd = c.CreateCommand();
                cmd.CommandText = "INSERT INTO Units (SiteID, Modality, Make, Model, SerialNumber, ReferenceModelID) VALUES ($s, $m, $make, $model, $sn, $r)";
                cmd.Parameters.AddWithValue("$s", site.SiteID);
                cmd.Parameters.AddWithValue("$m", modality);
                cmd.Parameters.AddWithValue("$make", make);
                cmd.Parameters.AddWithValue("$model", model);
                cmd.Parameters.AddWithValue("$sn", serial);
                cmd.Parameters.AddWithValue("$r", link ? modelId : DBNull.Value);
                cmd.ExecuteNonQuery();
            }
        }

        Assert.Equal(2, PerformanceAverages.CountUnits(ModalityGroup.CT, "GE", "Revolution", modelId));
        Assert.Equal(1, PerformanceAverages.CountUnits(ModalityGroup.CT, "GE", "Revolution"));      // only the unlinked one
        Assert.Equal(0, PerformanceAverages.CountUnits(ModalityGroup.CT, "GE", ""));
        var summary = PerformanceAverages.Tabulate(ModalityGroup.CT, modelId, "GE", "Revolution");
        Assert.Equal(2, summary.UnitCount);
        Assert.Equal(1, summary.SiteCount);
        Assert.False(summary.HasMetrics);                                                             // nothing tested yet
    }

    [Fact]
    public void A_client_account_compares_only_with_units_at_its_own_sites()
    {
        using var db = TestDatabase.Create();
        var (north, _) = db.AddSiteAndUnit("North Clinic", "SN-N");
        var (south, _) = db.AddSiteAndUnit("South Clinic", "SN-S");
        var modelId = ReferenceDataManager.AddReferenceModel(new ReferenceModel { Modality = ModalityGroup.CT, Make = "GE", Model = "Revolution" });
        using (var c = db.Open())
        {
            foreach (var (siteId, serial) in new[] { (north.SiteID, "CT-N"), (south.SiteID, "CT-S1"), (south.SiteID, "CT-S2") })
            {
                using var cmd = c.CreateCommand();
                cmd.CommandText = "INSERT INTO Units (SiteID, Modality, Make, Model, SerialNumber, ReferenceModelID) VALUES ($s, $m, 'GE', 'Revolution', $sn, $r)";
                cmd.Parameters.AddWithValue("$s", siteId);
                cmd.Parameters.AddWithValue("$m", Modalities.CT);
                cmd.Parameters.AddWithValue("$sn", serial);
                cmd.Parameters.AddWithValue("$r", modelId);
                cmd.ExecuteNonQuery();
            }
        }

        try
        {
            GlobalConfig.currentUser = null;
            Assert.Equal(3, PerformanceAverages.CountUnits(ModalityGroup.CT, "GE", "Revolution", modelId));   // nobody signed in: every site
            var clientId = UserManager.AddUser(new User { Username = "client", FirstName = "Clara", AccessLevel = AccessLevels.Client }, "client-pass");
            ClientAccess.SetSites(clientId, new[] { north.SiteID!.Value });

            GlobalConfig.currentUser = new User { UserId = 99, FirstName = "Test", LastName = "Physicist", AccessLevel = AccessLevels.Physicist };
            Assert.Equal(3, PerformanceAverages.CountUnits(ModalityGroup.CT, "GE", "Revolution", modelId));

            GlobalConfig.currentUser = UserManager.GetUser(clientId);
            var units = PerformanceAverages.FindUnits(ModalityGroup.CT, modelId, "GE", "Revolution");
            Assert.Single(units);
            Assert.All(units, u => Assert.Equal(north.SiteID, u.SiteId));
            Assert.Equal(1, PerformanceAverages.Tabulate(ModalityGroup.CT, modelId, "GE", "Revolution").SiteCount);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void The_tab_shows_tiles_a_table_and_two_charts_once_units_are_tested()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();                    // Siemens Ysio, X-ray room
        Assert.Contains("no completed tests", PerformanceAveragesViewModel.For(ModalityGroup.XRay, "Siemens", "Ysio").EmptyMessage);

        TestingTestData.CompleteSession(unit, new DateTime(2025, 5, 1));
        TestingTestData.CompleteSession(unit, new DateTime(2026, 5, 1));
        var vm = PerformanceAveragesViewModel.For(ModalityGroup.XRay, "Siemens", "Ysio");
        Assert.True(vm.HasSummary);
        Assert.Equal(4, vm.Tiles.Count);
        Assert.Equal("1", vm.Tiles[0].Value);
        Assert.Equal("2", vm.Tiles[2].Value);
        Assert.Contains("1 site", vm.SourceText);
        Assert.NotEmpty(vm.Metrics);
        Assert.NotEmpty(vm.TrendSeries);
        Assert.Single(vm.PassRateSeries);

        Assert.Contains("No units", PerformanceAveragesViewModel.For(ModalityGroup.MRI, "Siemens", "Vida").EmptyMessage);
        var empty = PerformanceAveragesViewModel.For(ModalityGroup.CT, "GE", " ");
        Assert.True(empty.IsEmpty);
        Assert.Contains("make and model", empty.EmptyMessage);

        Assert.Equal("CT number of water", PerformanceAveragesViewModel.ShortName("CT number of water"));
        Assert.Equal("Max air kerma rate, high level", PerformanceAveragesViewModel.ShortName("Max air kerma rate, high level (mGy/min)"));
        Assert.Equal("A very long test name that ke…", PerformanceAveragesViewModel.ShortName("A very long test name that keeps going on"));
        Assert.Equal("0.0", TestFormat.Number(-0.04, 1));
    }
}

public class CtProtocolTests
{
    [Fact]
    public void The_acr_protocols_carry_the_acr_ctdi_values()
    {
        Assert.Equal(new[] { "Adult Head", "Adult Abdomen", "Pediatric Head", "Pediatric Abdomen" }, CtProtocols.All.Select(p => p.Name));
        var head = CtProtocols.All[0];
        Assert.Equal((75.0, 80.0), (head.ReferenceCtdi, head.PassFailCtdi));
        Assert.Equal((25.0, 30.0), (CtProtocols.All[1].ReferenceCtdi, CtProtocols.All[1].PassFailCtdi));
        Assert.Equal((35.0, 40.0), (CtProtocols.All[2].ReferenceCtdi, CtProtocols.All[2].PassFailCtdi));
        var pedAbdomen = CtProtocols.All[3];
        Assert.Equal((15.0, 20.0, "16 cm"), pedAbdomen.LimitsFor(null));
        Assert.Equal((7.5, 10.0, "32 cm"), pedAbdomen.LimitsFor("32 cm"));
        Assert.Contains(CtProtocols.ParametersFor(pedAbdomen), p => p.Key == "phantom");
        Assert.DoesNotContain(CtProtocols.ParametersFor(head), p => p.Key == "phantom");
    }

    [Fact]
    public void Ctdivol_is_checked_against_the_reference_and_pass_fail_values()
    {
        TestEnvironment.UseInvariantNumbers();
        var head = CtProtocols.All[0];
        Assert.Equal(CtdiStatus.NotEntered, CtProtocols.Evaluate(head, null, null));
        Assert.Equal(CtdiStatus.NotEntered, CtProtocols.Evaluate(head, "n/a", null));
        Assert.Equal(CtdiStatus.BelowReference, CtProtocols.Evaluate(head, "75", null));
        Assert.Equal(CtdiStatus.AboveReference, CtProtocols.Evaluate(head, "78.5", null));
        Assert.Equal(CtdiStatus.AboveReference, CtProtocols.Evaluate(head, "80", null));
        Assert.Equal(CtdiStatus.ExceedsPassFail, CtProtocols.Evaluate(head, "80.1", null));

        var pedAbdomen = CtProtocols.All[3];
        Assert.Equal(CtdiStatus.BelowReference, CtProtocols.Evaluate(pedAbdomen, "8", "16 cm"));
        Assert.Equal(CtdiStatus.AboveReference, CtProtocols.Evaluate(pedAbdomen, "8", "32 cm"));
        Assert.Equal(CtdiStatus.ExceedsPassFail, CtProtocols.Evaluate(pedAbdomen, "12", "32 cm"));
    }

    [AvaloniaFact]
    public void The_ct_editor_records_protocols_with_the_model()
    {
        TestEnvironment.UseInvariantNumbers();
        var editor = new ReferenceModelEditorViewModel(new DialogManager(), ModalityGroup.CT, null) { Make = "GE", Model = "Revolution" };
        Assert.True(editor.IsCt);
        var protocols = Assert.IsType<CtProtocolsViewModel>(editor.Protocols);
        Assert.Equal(4, protocols.Protocols.Count);

        var head = protocols.Protocols[0];
        Assert.True(head.IsNotEntered);
        Field(head, "kvp").Value = "120";
        Field(head, "scanMode").SelectedOption = "Axial";
        Field(head, "ctdivol").Value = "78";
        Assert.True(head.IsAboveReference);                     // updates as you type
        Field(head, "ctdivol").Value = "52";
        Assert.True(head.IsBelowReference);

        var pedAbdomen = protocols.Protocols[3];
        Field(pedAbdomen, "ctdivol").Value = "9";
        Assert.True(pedAbdomen.IsBelowReference);
        Field(pedAbdomen, "phantom").SelectedOption = "32 cm";
        Assert.True(pedAbdomen.IsAboveReference);
        Assert.Equal("7.5 mGy", pedAbdomen.ReferenceText);

        Field(head, "pitch").Value = "fast";
        Assert.Null(editor.BuildModel());
        Assert.Contains("Adult Head", editor.ValidationMessage);
        Assert.Equal(ReferenceModelEditorViewModel.ProtocolsTab, editor.SelectedTabIndex);   // shows where the problem is

        Field(head, "pitch").Value = "0.531";
        var model = editor.BuildModel()!;
        Assert.Equal("120", model["ctp.adultHead.kvp"]);
        Assert.Equal("Axial", model["ctp.adultHead.scanMode"]);
        Assert.Equal("32 cm", model["ctp.pedAbdomen.phantom"]);
        Assert.Null(model["ctp.adultAbdomen.kvp"]);
        Assert.Equal(2, CtProtocols.RecordedCount(model));
        Assert.Equal($"0/{ReferenceModelSchema.FieldsFor(ModalityGroup.CT).Count(f => f.IsCore)}", model.Completeness);   // basic Core fields only

        // Protocol values don't show up as "Other" basic details, and read back into a read-only view.
        Assert.DoesNotContain(ModalityResourcesViewModel.BuildSections(model), s => s.Name == "Other");
        var readOnly = new CtProtocolsViewModel(model, editable: false);
        Assert.Empty(readOnly.Protocols[0].Fields);
        Assert.Contains(readOnly.Protocols[0].Rows, r => r.Label == "Tube potential (kV)" && r.Value == "120");
        Assert.True(readOnly.Protocols[0].IsBelowReference);

        Assert.Null(new ReferenceModelEditorViewModel(new DialogManager(), ModalityGroup.MRI, null).Protocols);
    }

    private static ReferenceFieldEditor Field(CtProtocolCard card, string key) => card.Fields.Single(f => f.Field.Key == key);
}

public class ReferenceTabsTests
{
    [AvaloniaFact]
    public void Performance_averages_are_worked_out_when_their_tab_opens_and_follow_the_make_and_model()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();                    // Siemens Ysio
        TestingTestData.CompleteSession(unit, new DateTime(2026, 3, 1));
        var editor = new ReferenceModelEditorViewModel(new DialogManager(), ModalityGroup.XRay, null) { Make = "Siemens" };
        Assert.Null(editor.Performance);

        editor.SelectedTabIndex = ReferenceModelEditorViewModel.PerformanceTab;
        Assert.True(editor.Performance!.IsEmpty);              // no model yet
        editor.Model = "Ysio";
        Assert.True(editor.Performance!.HasSummary);
        Assert.Equal("Siemens Ysio", editor.Performance.Title);

        editor.SelectedTabIndex = ReferenceModelEditorViewModel.BasicDetailsTab;
        editor.Model = "Multix";
        Assert.Null(editor.Performance);                       // worked out again next time the tab opens
        editor.SelectedTabIndex = ReferenceModelEditorViewModel.PerformanceTab;
        Assert.True(editor.Performance!.IsEmpty);              // no Multix units

        editor.Make = "";
        Assert.Null(editor.BuildModel());
        Assert.Equal(ReferenceModelEditorViewModel.BasicDetailsTab, editor.SelectedTabIndex);
    }

    [AvaloniaFact]
    public void The_details_panel_has_the_same_tabs_read_only()
    {
        using var db = TestDatabase.Create();
        var model = new ReferenceModel { Modality = ModalityGroup.CT, Make = "GE", Model = "Revolution" };
        model["ctp.adultAbdomen.ctdivol"] = "33";
        ReferenceDataManager.AddReferenceModel(model);
        ReferenceDataManager.AddReferenceModel(new ReferenceModel { Modality = ModalityGroup.MRI, Make = "Siemens", Model = "Vida" });

        var page = new ResourceViewModel();
        var ct = page.Tabs.Single(t => t.Name == ModalityGroup.CT);
        Assert.True(ct.IsCt);
        ct.ModelSource.RowSelection!.SelectedIndex = new IndexPath(0);
        Assert.NotNull(ct.SelectedModelProtocols);
        Assert.False(ct.SelectedModelProtocols!.IsEditable);
        Assert.True(ct.SelectedModelProtocols.Protocols[1].ExceedsPassFail);
        Assert.Null(ct.SelectedModelPerformance);

        ct.DetailsTabIndex = ModalityResourcesViewModel.PerformanceTab;
        Assert.True(ct.SelectedModelPerformance!.IsEmpty);      // no GE Revolution units yet

        var mri = page.Tabs.Single(t => t.Name == ModalityGroup.MRI);
        mri.ModelSource.RowSelection!.SelectedIndex = new IndexPath(0);
        Assert.False(mri.IsCt);
        Assert.Null(mri.SelectedModelProtocols);
    }

    [AvaloniaFact]
    public void The_tabbed_editor_and_details_render_in_both_themes()
    {
        using var db = TestDatabase.Create();
        var model = new ReferenceModel { Modality = ModalityGroup.CT, Make = "GE", Model = "Revolution" };
        model["ctp.adultHead.ctdivol"] = "57";
        ReferenceDataManager.AddReferenceModel(model);
        var original = Avalonia.Application.Current!.RequestedThemeVariant;
        try
        {
            foreach (var theme in new[] { Avalonia.Styling.ThemeVariant.Dark, Avalonia.Styling.ThemeVariant.Light })
            {
                Avalonia.Application.Current.RequestedThemeVariant = theme;
                var editor = new ReferenceModelEditorViewModel(new DialogManager(), ModalityGroup.CT, model);
                var window = new Window { Width = 1000, Height = 700, Content = new ReferenceModelEditorView { DataContext = editor } };
                window.Show();
                foreach (var tab in new[] { 0, 1, 2 })
                {
                    editor.SelectedTabIndex = tab;
                    Dispatcher.UIThread.RunJobs();
                    Assert.NotNull(window.CaptureRenderedFrame());
                    if (tab == ReferenceModelEditorViewModel.PerformanceTab)
                        Assert.NotEmpty(window.GetVisualDescendants().OfType<PerformanceAveragesView>());
                    if (tab == ReferenceModelEditorViewModel.ProtocolsTab)
                        Assert.NotEmpty(window.GetVisualDescendants().OfType<CtProtocolsView>());
                }

                window.Close();

                var page = new ResourceViewModel { SelectedTab = null, IsSimpleView = true };
                var pageWindow = new Window { Width = 1200, Height = 800, Content = new ResourceView { DataContext = page } };
                pageWindow.Show();
                page.SelectedTab = page.Tabs.Single(t => t.IsCt);
                page.SelectedTab.ModelSource.RowSelection!.SelectedIndex = new IndexPath(0);
                foreach (var tab in new[] { 0, 1, 2 })
                {
                    page.SelectedTab.DetailsTabIndex = tab;
                    Dispatcher.UIThread.RunJobs();
                    Assert.NotNull(pageWindow.CaptureRenderedFrame());
                }

                pageWindow.Close();
            }
        }
        finally
        {
            Avalonia.Application.Current.RequestedThemeVariant = original;
        }
    }
}

public class DocumentViewerTests
{
    // A 2 × 2 PNG.
    private static readonly byte[] Png = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAIAAAACCAIAAAD91JpzAAAAEklEQVR4nGP4z8DAwPCfAUIBABvyA/3MQfc+AAAAAElFTkSuQmCC");

    private static string TempFile(string extension, byte[] content)
    {
        var path = Path.Combine(TestEnvironment.Root, $"viewer {Guid.NewGuid():N}{extension}");
        File.WriteAllBytes(path, content);
        return path;
    }

    /// <summary>A small but valid PDF: one black square per page on a 200 × 100 pt page.</summary>
    internal static byte[] Pdf(int pages)
    {
        var objects = new List<string>
        {
            "<< /Type /Catalog /Pages 2 0 R >>",
            $"<< /Type /Pages /Kids [{string.Join(" ", Enumerable.Range(0, pages).Select(i => $"{3 + i * 2} 0 R"))}] /Count {pages} >>"
        };
        for (var i = 0; i < pages; i++)
        {
            const string content = "0 0 0 rg 20 20 60 60 re f";
            objects.Add($"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 100] /Contents {4 + i * 2} 0 R >>");
            objects.Add($"<< /Length {content.Length} >>\nstream\n{content}\nendstream");
        }

        var pdf = new StringBuilder("%PDF-1.4\n");
        var offsets = new List<int>();
        for (var i = 0; i < objects.Count; i++)
        {
            offsets.Add(Encoding.ASCII.GetByteCount(pdf.ToString()));
            pdf.Append($"{i + 1} 0 obj\n{objects[i]}\nendobj\n");
        }

        var xref = Encoding.ASCII.GetByteCount(pdf.ToString());
        pdf.Append($"xref\n0 {objects.Count + 1}\n0000000000 65535 f \n");
        foreach (var o in offsets) pdf.Append($"{o:D10} 00000 n \n");
        pdf.Append($"trailer\n<< /Size {objects.Count + 1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        return Encoding.ASCII.GetBytes(pdf.ToString());
    }

    /// <summary>A Word document with a title, heading, formatted text, a numbered list, a table and a picture.</summary>
    internal static byte[] Docx()
    {
        const string w = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
        var document = $"""
            <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
            <w:document xmlns:w="{w}"
                        xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships"
                        xmlns:a="http://schemas.openxmlformats.org/drawingml/2006/main">
              <w:body>
                <w:p><w:pPr><w:pStyle w:val="Title"/></w:pPr><w:r><w:t>ACR CT Manual</w:t></w:r></w:p>
                <w:p><w:pPr><w:pStyle w:val="Heading1"/></w:pPr><w:r><w:t>Dosimetry</w:t></w:r></w:p>
                <w:p><w:pPr><w:jc w:val="center"/></w:pPr>
                  <w:r><w:t xml:space="preserve">Plain then </w:t></w:r>
                  <w:r><w:rPr><w:b/></w:rPr><w:t>bold</w:t></w:r>
                  <w:r><w:rPr><w:b/></w:rPr><w:t xml:space="preserve"> joined </w:t></w:r>
                  <w:r><w:rPr><w:i/><w:b w:val="0"/><w:color w:val="C00000"/><w:sz w:val="28"/></w:rPr><w:t>red italic</w:t></w:r>
                  <w:del><w:r><w:t>deleted</w:t></w:r></w:del>
                  <w:hyperlink r:id="rIdLink"><w:r><w:t xml:space="preserve"> link</w:t></w:r></w:hyperlink>
                </w:p>
                <w:p><w:pPr><w:numPr><w:ilvl w:val="0"/><w:numId w:val="1"/></w:numPr></w:pPr><w:r><w:t>First</w:t></w:r></w:p>
                <w:p><w:pPr><w:numPr><w:ilvl w:val="1"/><w:numId w:val="1"/></w:numPr></w:pPr><w:r><w:t>Sub</w:t></w:r></w:p>
                <w:p><w:pPr><w:numPr><w:ilvl w:val="0"/><w:numId w:val="1"/></w:numPr></w:pPr><w:r><w:t>Second</w:t></w:r></w:p>
                <w:p><w:pPr><w:numPr><w:ilvl w:val="0"/><w:numId w:val="2"/></w:numPr></w:pPr><w:r><w:t>Bullet</w:t></w:r></w:p>
                <w:tbl>
                  <w:tr><w:tc><w:p><w:r><w:t>Protocol</w:t></w:r></w:p></w:tc><w:tc><w:p><w:r><w:t>CTDIvol</w:t></w:r></w:p></w:tc></w:tr>
                  <w:tr><w:tc><w:p><w:r><w:t>Adult head</w:t></w:r></w:p></w:tc><w:tc><w:p><w:r><w:t>80</w:t></w:r></w:p></w:tc></w:tr>
                </w:tbl>
                <w:p><w:r><w:drawing><a:graphic><a:graphicData><a:blip r:embed="rIdImg"/></a:graphicData></a:graphic></w:drawing></w:r></w:p>
                <w:sectPr/>
              </w:body>
            </w:document>
            """;
        var numbering = $"""
            <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
            <w:numbering xmlns:w="{w}">
              <w:abstractNum w:abstractNumId="10">
                <w:lvl w:ilvl="0"><w:start w:val="1"/><w:numFmt w:val="decimal"/><w:lvlText w:val="%1."/></w:lvl>
                <w:lvl w:ilvl="1"><w:start w:val="1"/><w:numFmt w:val="lowerLetter"/><w:lvlText w:val="%2)"/></w:lvl>
              </w:abstractNum>
              <w:abstractNum w:abstractNumId="20">
                <w:lvl w:ilvl="0"><w:numFmt w:val="bullet"/><w:lvlText w:val=""/></w:lvl>
              </w:abstractNum>
              <w:num w:numId="1"><w:abstractNumId w:val="10"/></w:num>
              <w:num w:numId="2"><w:abstractNumId w:val="20"/></w:num>
            </w:numbering>
            """;
        var styles = $"""
            <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
            <w:styles xmlns:w="{w}">
              <w:style w:styleId="Title"><w:name w:val="Title"/></w:style>
              <w:style w:styleId="Heading1"><w:name w:val="heading 1"/></w:style>
            </w:styles>
            """;
        const string rels = """
            <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
            <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
              <Relationship Id="rIdImg" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/image" Target="media/image1.png"/>
              <Relationship Id="rIdLink" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/hyperlink" Target="https://www.acr.org" TargetMode="External"/>
            </Relationships>
            """;
        const string packageRels = """
            <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
            <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
              <Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="word/document.xml"/>
            </Relationships>
            """;

        using var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            void Add(string name, string text)
            {
                using var writer = new StreamWriter(zip.CreateEntry(name).Open(), new UTF8Encoding(false));
                writer.Write(text.TrimStart());
            }

            Add("_rels/.rels", packageRels);
            Add("word/document.xml", document);
            Add("word/numbering.xml", numbering);
            Add("word/styles.xml", styles);
            Add("word/_rels/document.xml.rels", rels);
            using var image = zip.CreateEntry("word/media/image1.png").Open();
            image.Write(Png);
        }

        return stream.ToArray();
    }

    [Fact]
    public void Files_are_shown_according_to_their_type()
    {
        Assert.Equal(DocumentKind.Pdf, DocumentTypes.KindOf("a/b/Report.PDF"));
        Assert.Equal(DocumentKind.Word, DocumentTypes.KindOf("Manual.docx"));
        Assert.Equal(DocumentKind.Image, DocumentTypes.KindOf("photo.jpeg"));
        Assert.Equal(DocumentKind.Text, DocumentTypes.KindOf("notes.txt"));
        Assert.Equal(DocumentKind.Unsupported, DocumentTypes.KindOf("old.doc"));
        Assert.Equal(DocumentKind.Unsupported, DocumentTypes.KindOf("sheet.xlsx"));
        Assert.Contains(".doc", DocumentTypes.UnsupportedReason("old.doc"));
        Assert.Contains(".docx", DocumentTypes.UnsupportedReason("old.doc"));
    }

    [Fact]
    public void Word_documents_are_read_with_headings_lists_tables_and_pictures()
    {
        using var stream = new MemoryStream(Docx());
        var doc = DocxReader.Read(stream);
        var paragraphs = doc.Paragraphs.ToList();

        Assert.True(paragraphs[0].IsTitle);
        Assert.Equal("ACR CT Manual", paragraphs[0].Text);
        Assert.Equal(1, paragraphs[1].HeadingLevel);

        var formatted = paragraphs[2];
        Assert.Equal(DocAlignment.Center, formatted.Alignment);
        Assert.Equal("Plain then bold joined red italic link", formatted.Text);   // deleted text left out
        Assert.Equal("bold joined ", formatted.Runs[1].Text);                       // same-format runs merged
        Assert.True(formatted.Runs[1].Bold);
        var red = formatted.Runs[2];
        Assert.True(red.Italic);
        Assert.False(red.Bold);                                                    // w:val="0" turns it off
        Assert.Equal("#C00000", red.Color);
        Assert.Equal((double?)14, red.SizePt);

        Assert.Equal(new[] { "1.", "a)", "2.", "•" }, paragraphs.Where(p => p.ListMarker is not null).Select(p => p.ListMarker));
        Assert.Equal(1, paragraphs.Single(p => p.Text == "Sub").ListLevel);

        Assert.Equal(1, doc.TableCount);
        var table = doc.Blocks.OfType<DocTable>().Single();
        Assert.Equal(2, table.Rows.Count);
        Assert.Equal("80", Assert.IsType<DocParagraph>(table.Rows[1][1][0]).Text);
        Assert.Equal(1, doc.ImageCount);
        Assert.Equal(Png, doc.Blocks.OfType<DocImage>().Single().Data);
        Assert.Contains("Adult head", doc.PlainText);

        Assert.Throws<InvalidDataException>(() => DocxReader.Read(new MemoryStream(Encoding.UTF8.GetBytes("not a zip"))));
        Assert.Equal("word/media/a.png", DocxReader.ResolvePart("word/document.xml", "media/a.png"));
        Assert.Equal("media/a.png", DocxReader.ResolvePart("word/document.xml", "../media/a.png"));
    }

    [Fact]
    public void Pdf_pages_render_on_white_one_at_a_time()
    {
        var path = TempFile(".pdf", Pdf(2));
        using var pdf = new PdfRenderer(path);
        Assert.Equal(2, pdf.PageCount);

        var page = pdf.RenderPage(1);
        Assert.True(page.Width > page.Height);                 // landscape page
        Assert.Equal(page.Width * page.Height * 4, page.Bgra.Length);
        int Pixel(int x, int y) => page.Bgra[(y * page.Width + x) * 4];
        Assert.Equal(255, page.Bgra[3]);                        // opaque
        Assert.Equal(255, Pixel(2, 2));                         // white paper
        Assert.True(Pixel(page.Width / 4, page.Height / 2) < 40);   // inside the black square
        Assert.Throws<ArgumentOutOfRangeException>(() => pdf.RenderPage(2));
    }

    [Fact]
    public void Transparent_pixels_are_flattened_onto_white()
    {
        var pixels = new byte[] { 0, 0, 0, 0, 10, 20, 30, 255, 0, 0, 0, 128 };
        PdfRenderer.FlattenOntoWhite(pixels);
        Assert.Equal(new byte[] { 255, 255, 255, 255, 10, 20, 30, 255, 127, 127, 127, 255 }, pixels);
    }

    [AvaloniaFact]
    public async Task The_mouse_wheel_turns_the_page_only_past_the_edge_of_a_page()
    {
        using var pdf = new DocumentViewerViewModel(new DialogManager(), "Three pages", TempFile(".pdf", Pdf(3)));
        await pdf.LoadAsync();
        const double down = -1, up = 1, extent = 1500, viewport = 1000, bottom = 500;

        // First page: only forward, and only from its bottom.
        Assert.Equal(0, pdf.PageStepForWheel(down, 200, extent, viewport));
        Assert.Equal(1, pdf.PageStepForWheel(down, bottom, extent, viewport));
        Assert.Equal(0, pdf.PageStepForWheel(up, 0, extent, viewport));

        // A middle page: back from its top, and scrolling up from further down stays on the page.
        await pdf.GoToPage(2);
        Assert.Equal(-1, pdf.PageStepForWheel(up, 0, extent, viewport));
        Assert.Equal(0, pdf.PageStepForWheel(up, 200, extent, viewport));

        // A page that fits has no scrolling to do first.
        Assert.Equal(1, pdf.PageStepForWheel(down, 0, viewport, viewport));

        await pdf.GoToPage(3);
        Assert.Equal(0, pdf.PageStepForWheel(down, bottom, extent, viewport));
    }

    [AvaloniaFact]
    public async Task The_mouse_wheel_turns_the_page_inside_the_dialog()
    {
        // In the app the viewer is shown by a DialogHost, which can claim wheel events before they reach it.
        var dialogs = new DialogManager();
        dialogs.Register<DocumentViewerView, DocumentViewerViewModel>();
        var viewer = new DocumentViewerViewModel(dialogs, "Three pages", TempFile(".pdf", Pdf(3)));
        var window = new Window { Width = 2000, Height = 1400, Content = new Grid { Children = { new DialogHost { Manager = dialogs } } } };
        window.Show();
        try
        {
            dialogs.CreateDialog(viewer).Show();
            Dispatcher.UIThread.RunJobs();
            await viewer.LoadAsync();
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();

            var document = window.GetVisualDescendants().OfType<ScrollViewer>().Single(s => s.Name == "DocumentScroll");
            var centre = document.TranslatePoint(new Point(document.Bounds.Width / 2, document.Bounds.Height / 2), window)!.Value;
            window.MouseMove(centre);
            document.Offset = new Vector(0, Math.Max(0, document.Extent.Height - document.Viewport.Height));
            window.UpdateLayout();

            window.MouseWheel(centre, new Vector(0, -1));
            Assert.Equal(2, viewer.PageNumber);

            // The viewer takes the room the window has, and Ctrl with the wheel zooms instead of turning the page.
            var view = window.GetVisualDescendants().OfType<DocumentViewerView>().Single();
            Assert.True(document.Bounds.Height >= 900, $"document area height {document.Bounds.Height} in a 1400 high window");
            Assert.True(view.Bounds.Width <= window.ClientSize.Width);
            var zoom = viewer.Zoom;
            Assert.True(zoom is >= 100 and <= 150, $"opening zoom {zoom}");
            Assert.False(view.ZoomByWheel(-1, KeyModifiers.None));
            Assert.True(view.ZoomByWheel(1, KeyModifiers.Control));
            Assert.Equal(zoom + 25, viewer.Zoom);
            Assert.True(view.ZoomByWheel(-1, KeyModifiers.Control));
            Assert.Equal(zoom, viewer.Zoom);
            Assert.Equal(2, viewer.PageNumber);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task The_viewer_shows_pdf_word_images_and_text()
    {
        var pdf = new DocumentViewerViewModel(new DialogManager(), "Two pages", TempFile(".pdf", Pdf(2)));
        await pdf.LoadAsync();
        Assert.Null(pdf.Message);
        Assert.True(pdf.HasPages);
        Assert.Equal("Page 1 of 2", pdf.PageText);
        Assert.NotNull(pdf.Picture);
        Assert.False(pdf.PreviousPageCommand.CanExecute(null));
        await pdf.GoToPage(2);
        Assert.Equal("Page 2 of 2", pdf.PageText);
        Assert.False(pdf.NextPageCommand.CanExecute(null));
        pdf.ZoomInCommand.Execute(null);
        Assert.Equal("125 %", pdf.ZoomText);
        for (var i = 0; i < 20; i++) pdf.ZoomInCommand.Execute(null);
        Assert.Equal(DocumentViewerViewModel.MaxZoom, pdf.Zoom);
        pdf.ResetZoomCommand.Execute(null);
        Assert.Equal(100, pdf.Zoom);

        var word = new DocumentViewerViewModel(new DialogManager(), "Manual", TempFile(".docx", Docx()));
        await word.LoadAsync();
        Assert.Null(word.Message);
        Assert.NotNull(word.WordDocument);

        var image = new DocumentViewerViewModel(new DialogManager(), "Photo", TempFile(".png", Png));
        await image.LoadAsync();
        Assert.Null(image.Message);
        Assert.Equal(2, image.Picture!.PixelSize.Width);

        var text = new DocumentViewerViewModel(new DialogManager(), "Notes", TempFile(".txt", Encoding.UTF8.GetBytes("kVp 80\nmAs 10")));
        await text.LoadAsync();
        Assert.Equal("kVp 80\nmAs 10", text.Text);
        Assert.False(text.TextTruncated);

        foreach (var vm in new[] { pdf, word, image, text })
        {
            var window = TestWindows.Show(new DocumentViewerView { DataContext = vm }, 1400, 1000);
            Assert.NotNull(window.CaptureRenderedFrame());
            if (vm == word)
                Assert.NotNull(window.GetVisualDescendants().OfType<ContentControl>().Single(c => c.Name == "WordHost").Content);
            window.Content = null;                              // removing the view (closing the dialog) releases the document
            window.Close();
        }

        Assert.Null(pdf.Picture);
    }

    [AvaloniaFact]
    public async Task Files_that_cant_be_shown_explain_why()
    {
        var sheet = new DocumentViewerViewModel(new DialogManager(), "Sheet", TempFile(".xlsx", new byte[] { 1, 2, 3 }));
        await sheet.LoadAsync();
        Assert.True(sheet.HasMessage);
        Assert.False(sheet.ShowContent);
        Assert.Contains(".xlsx files can't be shown here", sheet.Message);

        var missing = new DocumentViewerViewModel(new DialogManager(), "Gone", Path.Combine(TestEnvironment.Root, "missing.pdf"));
        await missing.LoadAsync();
        Assert.Contains("could not be found", missing.Message);

        var broken = new DocumentViewerViewModel(new DialogManager(), "Broken", TempFile(".pdf", Encoding.ASCII.GetBytes("%PDF-1.4 not really")));
        await broken.LoadAsync();
        Assert.True(broken.HasMessage);
        Assert.False(broken.IsLoading);

        var badWord = new DocumentViewerViewModel(new DialogManager(), "Bad", TempFile(".docx", Encoding.ASCII.GetBytes("nope")));
        await badWord.LoadAsync();
        Assert.Contains("isn't a valid Word", badWord.Message);
    }

    [AvaloniaFact]
    public void Resources_with_a_file_on_this_computer_can_be_viewed()
    {
        using var db = TestDatabase.Create();
        var file = TempFile(".pdf", Pdf(1));
        ReferenceDataManager.AddResource(new ResourceItem { Modality = ModalityGroup.CT, Title = "Here", FilePath = file });
        ReferenceDataManager.AddResource(new ResourceItem { Modality = ModalityGroup.CT, Title = "Web only", Url = "https://www.acr.org" });

        var ct = new ResourceViewModel().Tabs.Single(t => t.IsCt);
        ct.SelectedView = ResourceViewModel.ResourcesView;
        var rows = Enumerable.Range(0, ct.ResourceSource.Rows.Count)
            .Select(i => (ResourceItem)ct.ResourceSource.Rows[i].Model!).ToList();
        ct.ResourceSource.RowSelection!.SelectedIndex = new IndexPath(rows.FindIndex(r => r.Title == "Here"));
        Assert.True(ct.CanView);
        ct.ResourceSource.RowSelection!.SelectedIndex = new IndexPath(rows.FindIndex(r => r.Title == "Web only"));
        Assert.False(ct.CanView);
    }
}
