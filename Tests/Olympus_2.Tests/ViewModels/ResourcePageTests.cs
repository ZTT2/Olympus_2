using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using ShadUI;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.ViewModels;

public class ResourcePageTests
{
    private static void Seed()
    {
        var manager = new ReferenceDataManager();
        var ysio = new ReferenceModel { Modality = ModalityGroup.XRay, Make = "Siemens", Model = "Ysio Max", UnitType = Modalities.XRayRoom };
        ysio["maxKvp"] = "150";
        ysio["legacyField"] = "old value";
        manager.AddReferenceModel(ysio);
        manager.AddReferenceModel(new ReferenceModel { Modality = ModalityGroup.XRay, Make = "Carestream", Model = "DRX-Revolution" });
        manager.AddReferenceModel(new ReferenceModel { Modality = ModalityGroup.CT, Make = "GE", Model = "Revolution" });
        manager.AddResource(new ResourceItem { Modality = ModalityGroup.XRay, SubType = "NCRP Report", Title = "NCRP 147", Url = "https://ncrponline.org" });
        manager.AddResource(new ResourceItem { Modality = ModalityGroup.XRay, SubType = "AAPM Report", Title = "TG-150", Url = "https://aapm.org" });
    }

    [AvaloniaFact]
    public void One_tab_per_major_modality_each_with_its_own_entries()
    {
        using var db = TestDatabase.Create();
        Seed();
        var page = new ResourceViewModel();

        Assert.Equal(ModalityGroup.ResourceTabs.Select(g => g.Name), page.Tabs.Select(t => t.Name));
        Assert.Equal(ModalityGroup.General, page.Tabs[^1].Name);
        Assert.Same(page.Tabs[0], page.SelectedTab);

        var xray = page.Tabs.Single(t => t.Name == ModalityGroup.XRay);
        Assert.Equal(2, xray.ModelCount);
        Assert.Equal(2, xray.ResourceCount);
        var ct = page.Tabs.Single(t => t.Name == ModalityGroup.CT);
        Assert.Equal(1, ct.ModelCount);
        Assert.Equal(0, ct.ResourceCount);
        Assert.Equal(0, page.Tabs.Single(t => t.Name == ModalityGroup.MRI).ModelCount);
    }

    [AvaloniaFact]
    public void The_drop_down_switches_between_reference_models_and_resources()
    {
        using var db = TestDatabase.Create();
        Seed();
        var ct = new ResourceViewModel().Tabs.Single(t => t.Name == ModalityGroup.CT);

        Assert.Equal(new[] { ResourceViewModel.ModelsView, ResourceViewModel.ResourcesView }, ct.ViewOptions);
        Assert.True(ct.IsModelsView);
        Assert.False(ct.ShowEmptyList);
        Assert.True(ct.ShowNoSelection);
        Assert.Contains("reference model", ct.CreateTip);

        ct.SelectedView = ResourceViewModel.ResourcesView;
        Assert.True(ct.IsResourcesView);
        Assert.False(ct.IsModelsView);
        Assert.True(ct.ShowEmptyList);   // no CT resources
        Assert.Equal("No CT resources yet", ct.EmptyListText);
        Assert.True(ct.ShowNoSelection);   // the details panel explains itself rather than staying blank
        Assert.Contains("once you add one", ct.NoSelectionText);
        Assert.Equal("Add Resource", ct.CreateText);
        Assert.False(ct.CanEdit);
    }

    [AvaloniaFact]
    public void Filtering_narrows_the_lists()
    {
        using var db = TestDatabase.Create();
        Seed();
        var xray = new ResourceViewModel().Tabs.Single(t => t.Name == ModalityGroup.XRay);
        Assert.Equal(2, xray.ModelSource.Rows.Count);

        xray.FilterText = "ysio";
        Assert.Equal(1, xray.ModelSource.Rows.Count);
        xray.FilterText = "150"; // matches a field value
        Assert.Equal(1, xray.ModelSource.Rows.Count);
        xray.FilterText = "";
        Assert.Equal(2, xray.ModelSource.Rows.Count);

        xray.SelectedView = ResourceViewModel.ResourcesView;
        Assert.Equal(2, xray.ResourceSource.Rows.Count);
        xray.SubTypeFilter = "NCRP Report";
        Assert.Equal(1, xray.ResourceSource.Rows.Count);
        xray.SubTypeFilter = ModalityResourcesViewModel.AllTypes;
        xray.FilterText = "tg-";
        Assert.Equal(1, xray.ResourceSource.Rows.Count);
    }

    [AvaloniaFact]
    public void Selecting_a_model_shows_its_details_by_section()
    {
        using var db = TestDatabase.Create();
        Seed();
        var xray = new ResourceViewModel().Tabs.Single(t => t.Name == ModalityGroup.XRay);
        var index = Enumerable.Range(0, xray.ModelSource.Rows.Count)
            .First(i => ((ReferenceModel)xray.ModelSource.Rows[i].Model!).Make == "Siemens");
        xray.ModelSource.RowSelection!.SelectedIndex = new IndexPath(index);

        Assert.Equal("Siemens", xray.SelectedModel?.Make);
        Assert.True(xray.CanEdit);
        Assert.False(xray.ShowNoSelection);
        var sections = xray.ModelSections;
        Assert.Equal("Unit", sections[0].Name);
        Assert.Contains(sections, s => s.Name == "Generator" &&
                                       s.Rows.Any(r => r.Label == "Max tube potential (kV)" && r.Value == "150"));
        Assert.Contains(sections, s => s.Rows.Any(r => r.IsEmpty && r.Value == "—"));
        Assert.Equal("Other", sections[^1].Name);   // keys no longer in the schema are kept
        Assert.Equal("old value", sections[^1].Rows.Single().Value);
        Assert.Equal("GENERATOR", sections.Single(s => s.Name == "Generator").Header);
    }

    [Fact]
    public void Delete_confirmation_describes_what_happens_to_the_file()
    {
        Assert.Equal("The resource will be permanently removed.",
            ModalityResourcesViewModel.DeleteMessage(new ResourceItem { Url = "https://acr.org" }));
        Assert.Contains("resources folder",
            ModalityResourcesViewModel.DeleteMessage(new ResourceItem { FilePath = "Resources/CT/a.pdf" }));
        Assert.Contains("not deleted",
            ModalityResourcesViewModel.DeleteMessage(new ResourceItem { FilePath = @"C:\Docs\a.pdf" }));
    }

    [AvaloniaFact]
    public void Saved_items_replace_the_edited_one_or_are_added()
    {
        var list = new System.Collections.ObjectModel.ObservableCollection<ResourceItem>();
        var a = new ResourceItem { Title = "A" };
        ModalityResourcesViewModel.ReplaceOrAdd(list, null, a);
        var a2 = new ResourceItem { Title = "A2" };
        ModalityResourcesViewModel.ReplaceOrAdd(list, a, a2);
        Assert.Equal(new[] { "A2" }, list.Select(x => x.Title));
    }

    [AvaloniaFact]
    public void The_page_renders_for_every_tab()
    {
        using var db = TestDatabase.Create();
        Seed();
        var vm = new ResourceViewModel();
        var view = new ResourceView { DataContext = vm };
        var window = new Window { Width = 1800, Height = 1100, Content = view };
        window.Show();
        foreach (var tab in vm.Tabs)
        {
            vm.SelectedTab = tab;
            tab.SelectedView = ResourceViewModel.ResourcesView;
            Dispatcher.UIThread.RunJobs();
            tab.SelectedView = ResourceViewModel.ModelsView;
            Dispatcher.UIThread.RunJobs();
            Assert.NotNull(window.CaptureRenderedFrame());
        }

        Assert.NotEmpty(view.GetVisualDescendants().OfType<TreeDataGrid>());
        window.Close();
    }
}

public class ReferenceEditorTests
{
    [AvaloniaFact]
    public void The_model_editor_builds_its_form_from_the_modality()
    {
        var editor = new ReferenceModelEditorViewModel(new DialogManager(), ModalityGroup.MRI, null);
        Assert.True(editor.IsNew);
        Assert.Equal(Modalities.MRI, editor.UnitType);       // only one unit type: preselected
        Assert.False(editor.HasUnitTypeChoice);
        var keys = editor.Sections.SelectMany(s => s.Fields).Select(f => f.Field.Key).ToList();
        Assert.Contains("fieldStrength", keys);
        Assert.Equal(ReferenceModelSchema.FieldsFor(ModalityGroup.MRI).Count, keys.Count);
        Assert.Contains("MRI", editor.Title);

        var fluoro = new ReferenceModelEditorViewModel(new DialogManager(), ModalityGroup.Fluoroscopy, null);
        Assert.True(fluoro.HasUnitTypeChoice);
        Assert.Null(fluoro.UnitType);
    }

    [AvaloniaFact]
    public void The_model_editor_validates_and_builds_the_model()
    {
        TestEnvironment.UseInvariantNumbers();
        var editor = new ReferenceModelEditorViewModel(new DialogManager(), ModalityGroup.XRay, null);
        Assert.Null(editor.BuildModel());
        Assert.Contains("make and model", editor.ValidationMessage);

        editor.Make = " Siemens ";
        editor.Model = "Ysio Max";
        var kvp = editor.Sections.SelectMany(s => s.Fields).Single(f => f.Field.Key == "maxKvp");
        kvp.Value = "lots";
        Assert.Null(editor.BuildModel());
        Assert.Contains("must be a number", editor.ValidationMessage);

        kvp.Value = "150";
        var detector = editor.Sections.SelectMany(s => s.Fields).Single(f => f.Field.Key == "detectorType");
        Assert.True(detector.IsChoice);
        Assert.Equal(ReferenceFieldEditor.NotSpecified, detector.SelectedOption);
        detector.SelectedOption = "CR";

        var model = editor.BuildModel()!;
        Assert.Equal("Siemens", model.Make);
        Assert.Equal("150", model["maxKvp"]);
        Assert.Equal("CR", model["detectorType"]);
        Assert.Null(model["dapMeter"]);   // "—" stays unset

        detector.SelectedOption = ReferenceFieldEditor.NotSpecified;
        Assert.Null(editor.BuildModel()!["detectorType"]);
    }

    [AvaloniaFact]
    public void Editing_starts_from_the_saved_values_and_saves_to_the_database()
    {
        using var db = TestDatabase.Create();
        var manager = new ReferenceDataManager();
        var existing = new ReferenceModel { Modality = ModalityGroup.CT, Make = "GE", Model = "Revolution", Notes = "n" };
        existing["detectorRows"] = "256";
        manager.AddReferenceModel(existing);

        var editor = new ReferenceModelEditorViewModel(new DialogManager(), ModalityGroup.CT, existing);
        Assert.False(editor.IsNew);
        Assert.Equal("256", editor.Sections.SelectMany(s => s.Fields).Single(f => f.Field.Key == "detectorRows").Value);
        Assert.Equal("n", editor.Notes);

        editor.Model = "Revolution Apex";
        try { editor.SaveCommand.Execute(null); } catch (Exception) { /* the dialog was never shown */ }

        Assert.Null(editor.ValidationMessage);
        Assert.Equal("Revolution Apex", manager.GetReferenceModel(existing.Id)!.Model);
        Assert.Equal("Revolution", existing.Model);   // the original is untouched until the list is refreshed
        Assert.Equal("Revolution Apex", editor.Result?.Model);
    }

    [AvaloniaFact]
    public void Duplicate_models_are_reported_in_the_editor()
    {
        using var db = TestDatabase.Create();
        new ReferenceDataManager().AddReferenceModel(new ReferenceModel { Modality = ModalityGroup.CT, Make = "GE", Model = "Revolution" });
        var editor = new ReferenceModelEditorViewModel(new DialogManager(), ModalityGroup.CT, null)
        {
            Make = "ge", Model = "REVOLUTION"
        };
        try { editor.SaveCommand.Execute(null); } catch (Exception) { /* not shown */ }
        Assert.Contains("already", editor.ValidationMessage);
        Assert.Null(editor.Result);
    }

    [AvaloniaFact]
    public void The_resource_editor_copies_a_chosen_file_and_saves()
    {
        using var db = TestDatabase.Create();
        var source = Path.Combine(TestEnvironment.Root, $"ACR CT Manual {Guid.NewGuid():N}.pdf");
        File.WriteAllText(source, "%PDF-1.4");

        var editor = new ResourceEditorViewModel(new DialogManager(), ModalityGroup.CT, null);
        try { editor.SaveCommand.Execute(null); } catch (Exception) { }
        Assert.Equal("Enter a title.", editor.ValidationMessage);

        editor.UseFile(source);
        Assert.StartsWith("ACR CT Manual", editor.Title);   // title defaults to the file name
        Assert.True(editor.HasNewFile);
        Assert.True(editor.CopyIntoLibrary);
        editor.Url = "not a link";
        try { editor.SaveCommand.Execute(null); } catch (Exception) { }
        Assert.Contains("web address", editor.ValidationMessage);

        editor.Url = "www.acr.org";
        editor.SubType = "ACR Manual";
        try { editor.SaveCommand.Execute(null); } catch (Exception) { }

        var saved = Assert.Single(new ReferenceDataManager().GetResources(ModalityGroup.CT));
        Assert.Equal("ACR Manual", saved.SubType);
        Assert.StartsWith("Resources/CT/", saved.FilePath);
        Assert.NotNull(saved.ResolvedFile);
        Assert.Equal("www.acr.org", saved.Url);
    }

    [AvaloniaFact]
    public void The_resource_editor_can_link_a_file_where_it_is_or_use_only_a_link()
    {
        using var db = TestDatabase.Create();
        var source = Path.Combine(TestEnvironment.Root, $"linked {Guid.NewGuid():N}.pdf");
        File.WriteAllText(source, "%PDF-1.4");

        var editor = new ResourceEditorViewModel(new DialogManager(), ModalityGroup.MRI, null) { Title = "Linked" };
        editor.UseFile(source);
        editor.CopyIntoLibrary = false;
        try { editor.SaveCommand.Execute(null); } catch (Exception) { }
        Assert.Equal(source, new ReferenceDataManager().GetResources(ModalityGroup.MRI).Single().FilePath);

        var linkOnly = new ResourceEditorViewModel(new DialogManager(), ModalityGroup.MRI, null) { Title = "Web" };
        try { linkOnly.SaveCommand.Execute(null); } catch (Exception) { }
        Assert.Equal("Choose a file or enter a web address.", linkOnly.ValidationMessage);
        linkOnly.Url = "https://www.acr.org/mri";
        try { linkOnly.SaveCommand.Execute(null); } catch (Exception) { }
        Assert.Equal(2, new ReferenceDataManager().GetResources(ModalityGroup.MRI).Count);

        linkOnly.ClearFileCommand.Execute(null);
        Assert.False(linkOnly.HasFile);
    }

    [AvaloniaFact]
    public void Editor_dialogs_render()
    {
        foreach (Control view in new Control[]
                 {
                     new ReferenceModelEditorView { DataContext = new ReferenceModelEditorViewModel(new DialogManager(), ModalityGroup.Mammography, null) },
                     new ResourceEditorView { DataContext = new ResourceEditorViewModel(new DialogManager(), ModalityGroup.CT, null) }
                 })
        {
            var window = new Window { Width = 1400, Height = 1000, Content = view };
            window.Show();
            Dispatcher.UIThread.RunJobs();
            Assert.NotNull(window.CaptureRenderedFrame());
            window.Close();
        }
    }
}

public class ShieldingPhotoAndBrandingTests
{
    private static string SavePhoto(string folder)
    {
        var bmp = new RenderTargetBitmap(new PixelSize(40, 30));
        return ImageService.SavePng(bmp, folder, $"photo_{Guid.NewGuid():N}")!;
    }

    [AvaloniaFact]
    public void The_shielding_header_shows_the_site_and_unit_photos()
    {
        using var db = TestDatabase.Create();
        var equipment = new EquipmentManager();
        var (site, unit) = db.AddSiteAndUnit("Photo Site", "SN-P");
        site.PhotoPath = SavePhoto(GlobalConfig.assetPath_Sites);
        equipment.EditSite(site);

        var vm = new ShieldingViewModel();
        Assert.False(vm.SiteImageExists);
        Assert.False(vm.UnitImageExists);

        vm.Source.RowSelection!.SelectedIndex = new IndexPath(0);
        Assert.True(vm.SiteImageExists);
        Assert.NotNull(vm.SitePhoto);
        Assert.False(vm.UnitImageExists);   // no unit selected yet: placeholder

        vm.SourceUnit.RowSelection!.SelectedIndex = new IndexPath(0);
        Assert.True(vm.UnitSelected);
        Assert.False(vm.UnitImageExists);   // the unit has no photo: placeholder

        vm.Source.RowSelection!.Clear();
        Assert.False(vm.SiteImageExists);   // back to the placeholder
    }

    [AvaloniaFact]
    public void The_logo_and_icon_are_packaged()
    {
        foreach (var asset in new[]
                 {
                     "avares://Olympus_2/Assets/Logos/Olympus Logo-on-dark.png",
                     "avares://Olympus_2/Assets/Logos/Olympus Logo-on-light.png",
                     "avares://Olympus_2/Assets/Icons/Olympus Icon.png"
                 })
        {
            using var stream = AssetLoader.Open(new Uri(asset));
            using var bmp = new Bitmap(stream);
            Assert.True(bmp.PixelSize.Width >= 64, asset);
        }
    }
}
