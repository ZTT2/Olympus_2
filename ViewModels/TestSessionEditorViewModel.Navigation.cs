using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Models.Testing.Suites.Formulas;
using Olympus_2.Services;
using Olympus_2.Services.Imaging;
using Olympus_2.Services.Reporting;
using ShadUI;

namespace Olympus_2.ViewModels;

// Moving around the testing dialog: Enter from reading to reading, the walkthrough's step images, scrolling to a test, closing.
public partial class TestSessionEditorViewModel
{
    // ------------------------------------------------------------------ keyboard entry

    /// <summary>Every reading box in the order they are shown, skipping tests marked Not performed.</summary>
    private List<ReadingViewModel> ActiveReadings() =>
        Tests.Where(t => t.Status != TestStatus.NotPerformed).SelectMany(t => t.Inputs).SelectMany(i => i.Readings).ToList();

    /// <summary>
    /// The reading box after this one, in the order they are shown: the next reading of the same input, then the first
    /// reading of the next input, skipping tests marked Not performed. Null after the last one. Enter in a reading moves here.
    /// </summary>
    public ReadingViewModel? NextReading(ReadingViewModel current)
    {
        var all = ActiveReadings();
        var index = all.IndexOf(current);
        return index >= 0 && index + 1 < all.Count ? all[index + 1] : null;
    }

    // ------------------------------------------------------------------ walkthrough step images

    /// <summary>The Assets subfolder that holds step images.</summary>
    internal const string StepImageFolder = "TestSuites/images";

    private bool _walkthroughImagesRequested;

    /// <summary>
    /// Where the walkthrough's step images are read from. Tests point it at a store in a throw-away folder; it is read each time
    /// pictures are loaded.
    /// </summary>
    internal ContentImageStore StepImageStore { get; set; } = new(StepImageFolder);

    /// <summary>The load that the first showing of the Testing Walkthrough tab started (completed when none has started).</summary>
    internal Task WalkthroughImagesLoad { get; private set; } = Task.CompletedTask;

    /// <summary>Lets a step image open full size in the document viewer, over this dialog.</summary>
    private void RegisterDocumentViewer()
    {
        InnerDialog.Register<Olympus_2.Views.DocumentViewerView, DocumentViewerViewModel>();
    }

    /// <summary>The first time the Testing Walkthrough tab is shown, its step images are loaded (later showings reuse them).</summary>
    partial void OnSelectedTabIndexChanged(int value)
    {
        if (value != WalkthroughTab || _walkthroughImagesRequested) return;
        _walkthroughImagesRequested = true;
        WalkthroughImagesLoad = LoadWalkthroughImagesAsync();
    }

    /// <summary>Loads the step images of every test's walkthrough (a missing picture shows "Image missing"); a second call replaces one still running.</summary>
    public Task LoadWalkthroughImagesAsync() => Task.WhenAll(Walkthrough.Select(entry => entry.LoadImagesAsync()));

    /// <summary>Lets go of every loaded step image (the dialog has closed).</summary>
    private void ReleaseWalkthroughImages()
    {
        foreach (var entry in Walkthrough) entry.ReleaseImages();
    }

    /// <summary>What every way of closing the dialog does first: stops the page and autosave timers, unregisters the crash saver, marks it closed, lets go of the step images and the report preview's pages.</summary>
    private void FinishClosing()
    {
        Closing?.Invoke();
        ChangedBanner.Dispose();
        ReleaseLive();   // B4.20
        StopPageTimer();
        StopAutosave();
        CrashHandler.UnregisterDraftSaver(this);
        IsClosed = true;
        FocusedReadings.Clear(this);
        ClosePhone();
        CloseVoice();
        CloseTimer();
        CloseOpenTest();
        ReleaseWalkthroughImages();
        CloseReportPreview();
        CloseFocusSteps();
    }

    /// <summary>Raised as the dialog closes (every way of closing), before it leaves the screen.</summary>
    public event Action? Closing;

    /// <summary>Opens a step image full size in the document viewer, over the testing dialog.</summary>
    internal void OpenStepImage(string title, string file)
    {
        var viewer = new DocumentViewerViewModel(InnerDialog, title, file);
        InnerDialog.CreateDialog(viewer).Dismissible().Show();
        _ = viewer.LoadAsync();
    }

    // ------------------------------------------------------------------ navigation

    /// <summary>Raised to ask the view to scroll a tab to an entry (the tab and the entry's index).</summary>
    public event Action<int, int>? ScrollRequested;

    internal void ShowWalkthrough(int index)
    {
        SelectedTabIndex = WalkthroughTab;
        ScrollRequested?.Invoke(WalkthroughTab, index);
    }

    /// <summary>Shows a test card on the Tests tab: selects its group tab, then scrolls to it (the index is in <see cref="Tests"/>).</summary>
    internal void ShowTest(int index)
    {
        SelectedTabIndex = TestsTab;
        if (index < 0 || index >= Tests.Count) return;
        var entry = Tests[index];
        SelectGroupOf(entry);   // also leaves the Data Entry tab
        var shown = VisibleTests.ToList().IndexOf(entry);
        if (shown >= 0) ScrollRequested?.Invoke(TestsTab, shown);
    }

    /// <summary>Shows the test with this id on the Tests tab (Go to test in the check before signing); nothing when it isn't listed.</summary>
    internal void ShowTest(string testId)
    {
        var index = Tests.ToList().FindIndex(t => string.Equals(t.Definition.Id, testId, StringComparison.OrdinalIgnoreCase));
        if (index >= 0) ShowTest(index);
    }
}
