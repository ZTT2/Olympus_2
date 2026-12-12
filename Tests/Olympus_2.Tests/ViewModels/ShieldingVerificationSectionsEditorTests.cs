using Avalonia;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Olympus_2.Controls;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Shielding;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using ShadUI;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.ViewModels;

/// <summary>The verification editor's barrier sections (phase 8): inspection, void test with ✕ markers, notes and photos.</summary>
public class ShieldingVerificationSectionsEditorTests
{
    private sealed class Fixture : IDisposable
    {
        public required TestDatabase Db { get; init; }
        public required Sites Site { get; init; }
        public required Units Unit { get; init; }
        public required ShieldingDesign Design { get; init; }
        public required FloorplanWall Wall { get; init; }

        public ShieldingVerificationEditorViewModel Editor(ShieldingVerification? existing = null) =>
            new(new DialogManager(), Site, Unit, Design, existing);

        public void Dispose()
        {
            GlobalConfig.currentUser = null;
            Db.Dispose();
        }
    }

    // Another test or the image decoder may still hold a photo for a moment under parallel load: try again, then go on (each test
    // checks only the photos it adds).
    private static void ClearPhotoRoot()
    {
        for (var attempt = 0; attempt < 5 && Directory.Exists(VerificationPhotoStore.Root); attempt++)
        {
            try { Directory.Delete(VerificationPhotoStore.Root, recursive: true); }
            catch (IOException) { Thread.Sleep(100 * (attempt + 1)); }
            catch (UnauthorizedAccessException) { Thread.Sleep(100 * (attempt + 1)); }
        }
    }

    private static Fixture Create(string? method = null)
    {
        var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        var (site, unit) = db.AddSiteAndUnit();
        ClearPhotoRoot();

        var floorplan = new FloorplanModel();
        var wall = new FloorplanWall { Id = "w1", X1 = 0, Y1 = 0, X2 = 6, Y2 = 0, Name = "North" };
        floorplan.Walls.Add(wall);
        var id = ShieldingManager.AddDesign(new ShieldingDesign
        {
            UnitID = unit.id, Name = "Room", Status = "Approved", DesignType = ShieldingOptions.DesignTypes[0], CalculationMethod = method,
            FloorplanData = floorplan.ToJson(),
            Barriers =
            {
                new ShieldingBarrier { Name = "North", WallId = "w1", Material = "Lead", SpecifiedThickness = "1/16 in" },
                new ShieldingBarrier { Name = "Floor", Material = "Concrete", Thickness = "6 in" }
            }
        });
        var source = new TestInstrument
        {
            Name = "Cs-137 check source", Category = TestInstrument.CheckSourceCategory, SerialNumber = "CS-1", Nuclide = "Cs-137",
            Activity = 10, ActivityUnit = ActivityUnits.MicroCurie, ActivityReferenceDate = new DateTime(2020, 1, 1),
            CalibrationDue = DateTime.Today.AddYears(1)
        };
        InstrumentManager.Save(source);
        return new Fixture { Db = db, Site = site, Unit = unit, Design = ShieldingManager.GetDesign(id)!, Wall = wall };
    }

    private static string Png()
    {
        var path = Path.Combine(TestEnvironment.Root, $"{Guid.NewGuid():N}.png");
        using var bitmap = new RenderTargetBitmap(new PixelSize(16, 12));
        bitmap.Save(path, new PngBitmapEncoderOptions());
        return path;
    }

    private static VerificationPointViewModel PlacePoint(ShieldingVerificationEditorViewModel vm, Fixture f, double x, string open, string shielded)
    {
        vm.IsPlacingPoints = true;
        vm.PickCommand.Execute(new FloorplanPick(new Point(x, 0), f.Wall));
        var point = vm.SelectedPoint!;
        point.OpenReadingText = open;
        point.ShieldedReadingText = shielded;
        return point;
    }

    [AvaloniaFact]
    public void Place_Voids_marks_a_cross_on_the_wall_and_fails_the_barrier()
    {
        using var f = Create();
        var vm = f.Editor();
        vm.SelectedCheckSource = vm.CheckSources.Single();
        PlacePoint(vm, f, 1, "100", "1");                                            // thickness passes
        Assert.Equal(VerificationResults.Pass, vm.Barriers[0].Result);

        vm.IsPlacingVoids = true;
        Assert.False(vm.IsPlacingPoints);                                            // one placing mode at a time
        Assert.Equal(ShieldingVerificationEditorViewModel.VoidTestTab, vm.BarrierTabIndex);
        vm.PickCommand.Execute(new FloorplanPick(new Point(4, 0), f.Wall));

        var gap = Assert.Single(vm.Barriers[0].VoidTest.Voids);
        Assert.Equal(4, gap.Void.X);
        Assert.Equal("V1", gap.DisplayName);
        Assert.Equal(VoidTestResults.Fail, vm.Barriers[0].VoidTest.ResultChoice);
        Assert.Equal(VerificationResults.Fail, vm.Barriers[0].Result);
        Assert.StartsWith("Void test:", vm.Barriers[0].ResultReason);
        var cross = Assert.Single(vm.Markers, m => m.State == FloorplanMarkerState.Void);
        Assert.Equal("V1", cross.Label);
        Assert.True(vm.IsDirty);

        vm.SelectedMarkerTag = null;
        vm.BarrierTabIndex = ShieldingVerificationEditorViewModel.ThicknessTab;
        vm.SelectedMarkerTag = gap;                                                   // clicking the ✕ selects the void
        Assert.Same(gap, vm.Barriers[0].VoidTest.SelectedVoid);
        Assert.Equal(ShieldingVerificationEditorViewModel.VoidTestTab, vm.BarrierTabIndex);

        vm.RemoveVoidCommand.Execute(null);
        Assert.Empty(vm.Barriers[0].VoidTest.Voids);
        Assert.DoesNotContain(vm.Markers, m => m.State == FloorplanMarkerState.Void);
    }

    [AvaloniaFact]
    public void Points_over_the_threshold_are_suggested_and_can_be_recorded_as_voids()
    {
        using var f = Create();
        var vm = f.Editor();                                                          // no check source: the baseline rule alone
        PlacePoint(vm, f, 1, "100", "1");
        PlacePoint(vm, f, 2, "100", "1");
        var hot = PlacePoint(vm, f, 3, "100", "40");                                 // far above 2 × baseline
        var voidTest = vm.Barriers[0].VoidTest;
        Assert.Equal("2 µSv/h", voidTest.ThresholdText);
        Assert.Contains("from points", voidTest.BaselinePlaceholder);
        var suggestion = Assert.Single(voidTest.Suggestions);
        Assert.Contains(hot.DisplayName, suggestion.Text);

        suggestion.Record.Execute(null);
        var gap = Assert.Single(voidTest.Voids);
        Assert.Equal(40, gap.Void.Reading);
        Assert.Equal(3, gap.Void.X);
        Assert.Empty(voidTest.Suggestions);                                          // already recorded

        voidTest.ThresholdFactorText = "0.5";
        Assert.False(vm.Save(VerificationStatuses.Draft));
        Assert.Contains("threshold factor", vm.ValidationMessage);
    }

    [AvaloniaFact]
    public void The_inspection_checklist_sets_the_inspection_result_and_saves()
    {
        using var f = Create();
        var vm = f.Editor();
        var inspection = vm.Barriers[0].Inspection;
        Assert.Equal(6, inspection.Items.Count);
        Assert.False(inspection.FullHeight);
        Assert.Equal("2.1", inspection.HeightText);
        Assert.Contains("2.1 m", inspection.Items.Single(i => i.Definition.Code == InspectionItems.Height).Hint);

        inspection.StageChoice = InspectionStages.BeforeDrywall;
        foreach (var item in inspection.Items) item.ResultChoice = InspectionItemResults.Pass;
        Assert.Equal(VerificationResults.Pass, inspection.Result);
        Assert.Equal(VerificationResults.Pass, vm.Barriers[0].Result);               // inspected only
        inspection.Items[1].ResultChoice = InspectionItemResults.Fail;
        inspection.Items[1].Notes = "Joint not lapped at 1.2 m";
        Assert.Equal(VerificationResults.Fail, vm.Barriers[0].Result);
        Assert.True(vm.IsDirty);

        vm.Barriers[0].Notes = "Lead-lined gypsum, 1/16 in";
        Assert.True(vm.Save(VerificationStatuses.Draft));
        var reloaded = f.Editor(ShieldingVerificationManager.Get(vm.Verification.Id!.Value));
        var again = reloaded.Barriers[0].Inspection;
        Assert.Equal(InspectionStages.BeforeDrywall, again.StageChoice);
        Assert.Equal(InspectionItemResults.Fail, again.Items[1].ResultChoice);
        Assert.Equal("Joint not lapped at 1.2 m", again.Items[1].Notes);
        Assert.Equal("Lead-lined gypsum, 1/16 in", reloaded.Barriers[0].Notes);
        Assert.False(reloaded.IsDirty);

        again.FullHeight = false;
        again.HeightText = "tall";
        Assert.False(reloaded.Save(VerificationStatuses.Draft));
        Assert.Contains("inspection height", reloaded.ValidationMessage);
    }

    [AvaloniaFact]
    public void Barrier_notes_mark_the_editor_changed()
    {
        using var f = Create();
        var vm = f.Editor();
        Assert.False(vm.IsDirty);
        vm.Barriers[1].Notes = "Slab on grade";
        Assert.True(vm.IsDirty);
    }

    [AvaloniaFact]
    public void Nuclear_medicine_rooms_are_inspected_to_full_height()
    {
        using var f = Create(ShieldingOptions.MethodNuclearMedicine);
        var vm = f.Editor();
        Assert.All(vm.Barriers, b => Assert.True(b.Inspection.FullHeight));
        Assert.False(vm.Barriers[0].Inspection.ShowHeight);
        Assert.Contains("full height", vm.Barriers[0].Inspection.Items.Single(i => i.Definition.Code == InspectionItems.Height).Hint);
    }

    [AvaloniaFact]
    public async Task Photos_are_staged_until_the_first_save_and_follow_their_point()
    {
        using var f = Create();
        var vm = f.Editor();
        vm.SelectedCheckSource = vm.CheckSources.Single();
        var point = PlacePoint(vm, f, 1, "100", "1");

        Assert.Equal(1, point.Photos.AddFiles(new[] { Png() }));
        Assert.Equal(1, vm.VerificationPhotos!.AddFiles(new[] { Png() }));
        Assert.Equal(0, vm.VerificationPhotos.AddFiles(new[] { Path.Combine(TestEnvironment.Root, "missing.png") }));
        Assert.NotNull(vm.VerificationPhotos.Message);
        Assert.Contains("_staging", point.Photos.Items[0].Photo.FilePath);
        var item = point.Photos.Items[0];
        var changed = new List<string?>();
        item.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        PhotoLoader.Clear();
        var decoded = new System.Collections.Concurrent.ConcurrentBag<string>();
        PhotoLoader.DecodeObserver = decoded.Add;
        try
        {
            Assert.Null(item.Thumbnail);                     // the placeholder until the decode is done
            await item.EnsureThumbnailAsync();
        }
        finally { PhotoLoader.DecodeObserver = null; }
        Assert.Contains(item.FullPath!, decoded);            // decoded by PhotoLoader (off the UI thread)
        Assert.NotNull(item.Thumbnail);
        Assert.Contains(nameof(PhotoItemViewModel.Thumbnail), changed);   // the card is told when the bitmap arrives

        Assert.True(vm.Save(VerificationStatuses.Draft));
        var id = vm.Verification.Id!.Value;
        Assert.Equal(2, Directory.GetFiles(VerificationPhotoStore.FolderFor(id)).Length);
        var savedPoint = vm.Barriers[0].Points.Single();
        Assert.Single(savedPoint.Photos.Items);                                     // reloaded with the point's key
        Assert.StartsWith($"Shielding/Verifications/{id}/", savedPoint.Photos.Items[0].Photo.FilePath);

        vm.SelectedPoint = savedPoint;
        vm.RemovePointCommand.Execute(null);                                        // its photos go with it
        Assert.True(vm.Save(VerificationStatuses.Draft));
        Assert.Single(ShieldingVerificationManager.Get(id)!.Photos);
        Assert.Single(Directory.GetFiles(VerificationPhotoStore.FolderFor(id)));
    }

    [AvaloniaFact]
    public void Discarding_the_editor_deletes_photos_added_since_the_last_save()
    {
        using var f = Create();
        var vm = f.Editor();
        Assert.True(vm.Save(VerificationStatuses.Draft));
        var id = vm.Verification.Id!.Value;
        vm.VerificationPhotos!.AddFiles(new[] { Png() });
        Assert.Single(Directory.GetFiles(VerificationPhotoStore.FolderFor(id)));

        vm.DiscardUnsavedPhotos();
        Assert.Empty(Directory.GetFiles(VerificationPhotoStore.FolderFor(id)));
        Assert.Empty(ShieldingVerificationManager.Get(id)!.Photos);
    }

    [AvaloniaFact]
    public void Signed_verifications_lock_the_sections()
    {
        using var f = Create();
        var vm = f.Editor();
        vm.SelectedCheckSource = vm.CheckSources.Single();
        PlacePoint(vm, f, 1, "100", "1");
        Assert.True(vm.Save(VerificationStatuses.Complete));
        ShieldingVerificationManager.Sign(vm.Verification.Id!.Value, "T. Physicist", null, DateTime.Today);
        vm.Signed();

        Assert.True(vm.IsReadOnly);
        Assert.False(vm.CanAddVoid);
        Assert.True(vm.Barriers[0].Inspection.IsReadOnly);
        Assert.True(vm.Barriers[0].VoidTest.IsReadOnly);
        Assert.False(vm.VerificationPhotos!.CanAdd);
        Assert.Equal(0, vm.VerificationPhotos.AddFiles(new[] { Png() }));

        vm.AmendCommand.Execute(null);
        Assert.True(vm.VerificationPhotos.CanAdd);
        Assert.True(vm.CanAddVoid);
    }

    [AvaloniaFact]
    public void The_barrier_section_tabs_render_with_voids_and_photos()
    {
        using var f = Create();
        var vm = f.Editor();
        vm.SelectedCheckSource = vm.CheckSources.Single();
        var point = PlacePoint(vm, f, 1, "100", "1");
        point.Photos.AddFiles(new[] { Png() });
        vm.IsPlacingVoids = true;
        vm.PickCommand.Execute(new FloorplanPick(new Point(4, 0), f.Wall));
        vm.Barriers[0].VoidTest.SelectedVoid!.Photos.AddFiles(new[] { Png() });
        vm.Barriers[0].Inspection.Items[0].Photos.AddFiles(new[] { Png() });
        vm.VerificationPhotos!.AddFiles(new[] { Png() });

        var view = new ShieldingVerificationEditorView { DataContext = vm };
        var window = new Window { Width = 1200, Height = 800, Content = view };
        window.Show();
        try
        {
            vm.SelectedTabIndex = 0;
            Dispatcher.UIThread.RunJobs();
            Assert.NotNull(window.CaptureRenderedFrame());
            vm.SelectedTabIndex = 1;
            foreach (var tab in new[] { 0, 1, 2, 3 })
            {
                vm.BarrierTabIndex = tab;
                Dispatcher.UIThread.RunJobs();
                Assert.NotNull(window.CaptureRenderedFrame());
            }

            vm.SelectedTabIndex = 2;
            Dispatcher.UIThread.RunJobs();
            Assert.NotNull(window.CaptureRenderedFrame());
        }
        finally
        {
            window.Close();
            vm.DiscardUnsavedPhotos();
        }
    }

    /// <summary>Three staged photos; two thumbnail decodes hold the decode slots, the third waits, is removed, and must never be decoded.</summary>
    private static async Task A_waiting_thumbnail_is_never_decoded_after(Action<PhotoListViewModel, PhotoItemViewModel> remove)
    {
        using var f = Create();
        var vm = f.Editor();
        var list = vm.VerificationPhotos!;
        Assert.Equal(3, list.AddFiles(new[] { Png(), Png(), Png() }));
        var items = list.Items.ToList();
        var all = new HashSet<string>(items.Select(i => i.FullPath!), StringComparer.OrdinalIgnoreCase);
        var release = new ManualResetEventSlim();
        var started = new System.Collections.Concurrent.ConcurrentQueue<string>();
        PhotoLoader.Clear();
        PhotoLoader.DecodeObserver = p =>
        {
            if (!all.Contains(p)) return;
            started.Enqueue(p);
            release.Wait(TimeSpan.FromSeconds(10));   // holds its decode slot
        };
        try
        {
            foreach (var item in items) _ = item.Thumbnail;
            for (var i = 0; i < 200 && started.Count < 2; i++) await Task.Delay(25);
            await Task.Delay(100);
            Assert.Equal(2, started.Count);
            var waiting = items.Single(i => !started.Contains(i.FullPath!));
            remove(list, waiting);
            release.Set();
            for (var i = 0; i < 200 && PhotoLoader.InFlight > 0; i++) await Task.Delay(25);
            Assert.Equal(0, PhotoLoader.InFlight);
            Assert.DoesNotContain(waiting.FullPath!, started);
        }
        finally { PhotoLoader.DecodeObserver = null; release.Set(); }
    }

    [AvaloniaFact]
    public Task Removing_a_photo_cancels_its_waiting_thumbnail_decode() =>
        A_waiting_thumbnail_is_never_decoded_after((list, item) => list.Remove(item));

    [AvaloniaFact]
    public Task Removing_all_photos_cancels_their_waiting_thumbnail_decodes() =>
        A_waiting_thumbnail_is_never_decoded_after((list, _) => list.RemoveAll());
}
