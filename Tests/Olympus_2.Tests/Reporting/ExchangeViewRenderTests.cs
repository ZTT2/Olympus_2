using System.Text.Json.Nodes;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Reporting;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using Olympus_2.Views.Designer;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.Reporting;

/// <summary>
/// The two views the exchange step changed, loaded from their real XAML in a window: the Templates pane with its Import button and the
/// Releases pane with Export Release, Import Release and the release bundle panel. Opening the view model alone does not prove a view draws.
/// </summary>
public sealed class ExchangeViewRenderTests : IDisposable
{
    private readonly TestDatabase _db;

    public ExchangeViewRenderTests()
    {
        _db = TestDatabase.Create(includeSuites: true);
        _db.SkipAdminPasswordChange();
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
    }

    public void Dispose()
    {
        GlobalConfig.currentUser = null;
        _db.Dispose();
    }

    private static Window Show(Control content, double width = 1100, double height = 700)
    {
        var window = new Window { Width = width, Height = height, Content = content };
        window.Show();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        return window;
    }

    private static T Named<T>(Visual root, string name) where T : Control =>
        root.GetVisualDescendants().OfType<T>().Single(c => c.Name == name);

    [AvaloniaFact]
    public void The_page_ribbon_draws_an_Import_button_that_runs_the_import_command()
    {
        using var page = new ReportTemplatesViewModel(new ReportTemplateManager(), new ReleaseManager());
        var view = new ReportTemplatesView { DataContext = page };

        var window = Show(view, 1600, 900);

        var import = Named<Button>(view, "ImportTemplateButton");
        Assert.Contains(import.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "Import…");
        Assert.True(import.IsEffectivelyVisible && import.Bounds.Width > 0 && import.Bounds.Height > 0, $"import button bounds {import.Bounds}");
        Assert.Same(page.List.ImportCommand, import.Command);
        Assert.True(import.IsEffectivelyEnabled);
        Assert.True(view.Bounds.Width > 0 && view.Bounds.Height > 0);
        window.Close();
    }

    [AvaloniaFact]
    public void The_Releases_pane_draws_its_export_and_import_buttons_and_hides_the_bundle_panel_until_a_bundle_is_open()
    {
        var vm = new ReleasesViewModel();
        var pane = new ReleasesPane { DataContext = vm };

        var window = Show(pane);

        var export = Named<Button>(pane, "ExportReleaseButton");
        var import = Named<Button>(pane, "ImportReleaseButton");
        Assert.Contains(export.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "Export…");
        Assert.Contains(import.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "Import…");
        Assert.True(export.Bounds.Width > 0 && import.Bounds.Width > 0, $"buttons {export.Bounds} {import.Bounds}");
        Assert.Same(vm.ImportReleaseCommand, import.Command);
        Assert.Same(vm.ExportReleaseCommand, export.Command);
        Assert.Equal(vm.SelectedRelease is not null, export.IsEffectivelyEnabled);
        Assert.False(Named<Border>(pane, "BundlePanel").IsVisible);
        window.Close();
    }

    [AvaloniaFact]
    public async Task The_Releases_pane_lists_the_open_bundle_and_enables_Create_Release_From_Bundle_when_every_item_is_published()
    {
        // A release with the CT item on a published template, exported and then opened again as a bundle.
        var templates = new ReportTemplateManager();
        var layout = new ReportLayout();
        layout.Body.Add(new ReportBlock { Type = "text", Id = "b1", Props = new JsonObject { ["text"] = "Hello" } });
        var template = templates.CreateTemplate("Rendered", "Any", null);
        var draft = templates.CreateDraft(template.Id, null);
        templates.SaveDraft(draft.Id, layout);
        Assert.True(templates.Publish(draft.Id, "Setup").Published);
        var suites = new SuiteManager();
        var releases = new ReleaseManager();
        var release = releases.CreateDraftRelease("Rendered release", null, null);
        releases.SaveDraftRelease(release.Id, "Rendered release", null, Release.StandardTemplate, new[]
        {
            new ReleaseItem { Modality = Modalities.CT, SuiteVersionId = suites.GetLatestPublished(suites.GetSuiteByModality(Modalities.CT)!.Id)!.Id, TemplateVersionID = draft.Id }
        });
        var path = Path.Combine(Path.GetDirectoryName(_db.Path)!, Guid.NewGuid().ToString("N") + ".olympus-release.zip");
        await File.WriteAllBytesAsync(path, new ReleaseBundle().Export(release.Id, out _), TestContext.Current.CancellationToken);

        var vm = new ReleasesViewModel { PickOpenPath = () => Task.FromResult<string?>(path) };
        var pane = new ReleasesPane { DataContext = vm };
        var window = Show(pane);
        await vm.ImportReleaseCommand.ExecuteAsync(null);
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();

        var panel = Named<Border>(pane, "BundlePanel");
        Assert.True(panel.IsEffectivelyVisible && panel.Bounds.Height > 0, $"bundle panel bounds {panel.Bounds}");
        Assert.True(vm.CanCreateFromBundle, vm.StatusMessage);
        var create = Named<Button>(pane, "CreateFromBundleButton");
        Assert.Equal("Create Release From Bundle", create.Content);
        Assert.True(create.IsEffectivelyEnabled);
        Assert.True(create.Bounds.Width > 0 && create.Bounds.Height > 0);
        Assert.Equal("Check Again", Named<Button>(pane, "CheckBundleButton").Content);
        Assert.Contains(panel.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "RELEASE BUNDLE: Rendered release");
        Assert.Contains(panel.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == Modalities.CT);
        window.Close();
        File.Delete(path);
    }
}
