using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Data.Sqlite;
using Olympus_2.Models.Imaging;
using Olympus_2.Models.Testing;
using Olympus_2.Services.Imaging;
using Olympus_2.Views;
using ShadUI;

namespace Olympus_2.ViewModels;

// The testing dialog's Images tab: image series linked to this test session and to its tests.
public partial class TestSessionEditorViewModel
{
    public const string SavedAsDraftMessage = "Saved as a draft so the images can be linked.";

    /// <summary>Dialogs opened over the testing dialog (*Add image series*, *Add from unit library*).</summary>
    public DialogManager InnerDialog { get; } = new();

    /// <summary>Image series linked to this test session, newest first.</summary>
    public BulkObservableCollection<ImageSeries> LinkedSeries { get; } = new();

    public bool HasLinkedSeries => LinkedSeries.Count > 0;

    /// <summary>Key images of the linked series, each with its <i>Show in report</i> tick.</summary>
    public BulkObservableCollection<KeyImageRow> KeyImages { get; } = new();

    public bool HasKeyImages => KeyImages.Count > 0;

    private void InitImages()
    {
        if (!IsReadOnly)
        {
            InnerDialog.Register<SaveSeriesView, SaveSeriesViewModel>();
            InnerDialog.Register<ImageSeriesLinkView, ImageSeriesLinkViewModel>();
        }
        RefreshImages();
    }

    /// <summary>Reloads the linked series and each test's image count.</summary>
    public void RefreshImages()
    {
        var linked = new List<ImageSeries>();
        var keyImages = new List<KeyImageRow>();
        var perTest = new Dictionary<string, List<ImageSeries>>(StringComparer.OrdinalIgnoreCase);
        if (_sessionId is { } id)
        {
            try
            {
                foreach (var s in ImageSeriesManager.ForSession(id))
                {
                    linked.Add(s);
                    foreach (var key in ImageSeriesManager.Annotations(s.Id).Where(a => a.IsKeyImage))
                        keyImages.Add(new KeyImageRow(this, s, key));
                    var tests = ImageSeriesManager.LinkedTests(s.Id);
                    foreach (var t in tests)
                    {
                        if (!perTest.TryGetValue(t, out var list)) perTest[t] = list = new List<ImageSeries>();
                        list.Add(s);
                    }
                }
            }
            catch (SqliteException e)
            {
                ValidationMessage = "Could not read the linked images: " + e.Message;
            }
        }
        LinkedSeries.ReplaceAll(linked);
        KeyImages.ReplaceAll(keyImages);
        foreach (var entry in Tests)
            entry.SetImages(perTest.TryGetValue(entry.Definition.Id, out var list) ? list : Array.Empty<ImageSeries>());
        OnPropertyChanged(nameof(HasLinkedSeries));
        OnPropertyChanged(nameof(HasKeyImages));
        RefreshTestPhotos();
        LookForPartChanges();
    }

    /// <summary>
    /// A new test has no id yet, so images can't be linked to it: it is saved as a draft first (once). False with a message
    /// when it can't be saved.
    /// </summary>
    public bool EnsureSessionSaved()
    {
        if (_sessionId is not null) return true;
        if (IsReadOnly || !Persist(TestSession.Draft)) return false;
        ValidationMessage = SavedAsDraftMessage;
        return true;
    }

    private string? ReasonForLinks => IsSigned ? AmendmentReason : null;

    /// <summary>Saves a key image's <i>Show in report</i> tick; false (with a message) when it can't be changed.</summary>
    internal bool SetShowInReport(KeyImageRow row, bool show)
    {
        if (IsReadOnly) return false;
        try
        {
            ImageSeriesManager.SetShowInReport(row.AnnotationId, show, ReasonForLinks);
        }
        catch (Exception e) when (e is InvalidOperationException or UnauthorizedAccessException or SqliteException)
        {
            ValidationMessage = e.Message;
            return false;
        }
        return true;
    }

    /// <summary>The unit's test series not linked to any test session (*Add from unit library…*).</summary>
    public List<ImageSeries> LibraryCandidates() =>
        Unit.id is { } unitId
            ? ImageSeriesManager.ForUnit(unitId).Where(s => s.Kind == SeriesKinds.Test && s.TestSessionId is null).ToList()
            : new List<ImageSeries>();

    /// <summary>Links a series from the unit's library to this test session and the given tests.</summary>
    public void LinkFromLibrary(int seriesId, IReadOnlyList<string> testIds)
    {
        if (IsReadOnly || !EnsureSessionSaved()) return;
        try
        {
            ImageSeriesManager.LinkSession(seriesId, _sessionId, testIds, ReasonForLinks);
        }
        catch (Exception e) when (e is InvalidOperationException or UnauthorizedAccessException or SqliteException)
        {
            ValidationMessage = e.Message;
            return;
        }
        RefreshImages();
    }

    /// <summary>*Add image series…*: <paramref name="source"/> "folder" picks a folder, anything else DICOM files or a ZIP.</summary>
    [RelayCommand]
    private Task AddImageSeries(string? source)
    {
        if (IsReadOnly || Unit.id is not { } unitId || !EnsureSessionSaved()) return Task.CompletedTask;
        return ImageSeriesPicker.AddAsync(InnerDialog, new SaveSeriesContext(unitId, _sessionId, SeriesKinds.Test), source == "folder",
            _ => RefreshImages(), (_, message, _) => ValidationMessage = message);
    }

    [RelayCommand]
    private void AddFromUnitLibrary()
    {
        if (IsReadOnly || !EnsureSessionSaved()) return;
        if (IsSigned && string.IsNullOrWhiteSpace(AmendmentReason))
        {
            ValidationMessage = ImageSeriesManager.SignedLinkMessage;
            return;
        }
        var candidates = LibraryCandidates();
        if (candidates.Count == 0)
        {
            ValidationMessage = "This unit has no test series that aren't linked to a test yet.";
            return;
        }
        var picker = new ImageSeriesLinkViewModel(InnerDialog, candidates, Tests.Select(t => (t.Definition.Id, t.Name)).ToList());
        InnerDialog.CreateDialog(picker)
            .WithSuccessCallback(_ =>
            {
                if (picker.Selected is { } s) LinkFromLibrary(s.Id, picker.SelectedTestIds);
            })
            .Dismissible()
            .Show();
    }

    [RelayCommand]
    private void Unlink(ImageSeries? series)
    {
        if (IsReadOnly || series is null) return;
        try
        {
            ImageSeriesManager.LinkSession(series.Id, null, Array.Empty<string>(), ReasonForLinks);
        }
        catch (Exception e) when (e is InvalidOperationException or UnauthorizedAccessException or SqliteException)
        {
            ValidationMessage = e.Message;
            return;
        }
        ValidationMessage = null;
        RefreshImages();
    }

    [RelayCommand]
    private Task OpenSeries(ImageSeries? series) => series is null ? Task.CompletedTask
        : DicomViewerWindow.OpenAsync(series, fillTestReadings: CanFillFromPhantomAnalysis && PhantomAnalysisRunner.AnalyzerFor(series.Modality) is not null
            ? s => FillFromPhantomAnalysisAsync([s]) : null);
}

public partial class TestEntryViewModel
{
    private IReadOnlyList<ImageSeries> _images = Array.Empty<ImageSeries>();

    /// <summary>How many image series are linked to this test.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasImages), nameof(ImageChipText))]
    private int _imageCount;

    public bool HasImages => ImageCount > 0;

    /// <summary>The chip beside the test name, e.g. "🖼 2".</summary>
    public string ImageChipText => $"🖼 {ImageCount}";

    internal void SetImages(IReadOnlyList<ImageSeries> images)
    {
        _images = images;
        ImageCount = images.Count;
    }

    /// <summary>Opens the first image series linked to this test.</summary>
    [RelayCommand]
    private Task OpenImages() => _images.Count == 0 ? Task.CompletedTask : DicomViewerWindow.OpenAsync(_images[0]);
}

/// <summary>One key image on the testing dialog's Images tab: its caption, <i>Show in report</i> tick and <i>Open</i>.</summary>
public sealed partial class KeyImageRow : ObservableObject
{
    private readonly TestSessionEditorViewModel _owner;
    private readonly ImageSeries _series;
    private readonly int _slice;
    private bool _reverting;

    public KeyImageRow(TestSessionEditorViewModel owner, ImageSeries series, SavedAnnotation key)
    {
        _owner = owner;
        _series = series;
        _slice = key.SliceIndex;
        AnnotationId = key.Id;
        _showInReport = key.ShowInReport;
        Caption = $"{series.ScanSetting} · slice {key.SliceIndex + 1}";
    }

    public int AnnotationId { get; }
    public string Caption { get; }
    public bool CanEdit => _owner.CanEdit;

    /// <summary>Whether this key image is printed in the test report's Images section.</summary>
    [ObservableProperty] private bool _showInReport;

    partial void OnShowInReportChanged(bool value)
    {
        if (_reverting || _owner.SetShowInReport(this, value)) return;
        _reverting = true;
        ShowInReport = !value;
        _reverting = false;
    }

    [RelayCommand]
    private Task Open() => DicomViewerWindow.OpenAsync(_series, _slice);
}

/// <summary>*Add from unit library…*: choose one of the unit's unlinked test series and the tests it belongs to.</summary>
public sealed partial class ImageSeriesLinkViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;

    public ImageSeriesLinkViewModel(DialogManager dialog, IReadOnlyList<ImageSeries> candidates, IReadOnlyList<(string Id, string Name)> tests)
    {
        _dialog = dialog;
        Candidates = candidates;
        Tests = tests.Select(t => new SelectableTest(t.Id, t.Name)).ToList();
        _selected = candidates.FirstOrDefault();
    }

    public IReadOnlyList<ImageSeries> Candidates { get; }
    public bool HasNoCandidates => Candidates.Count == 0;
    public IReadOnlyList<SelectableTest> Tests { get; }

    [ObservableProperty] private ImageSeries? _selected;

    public IReadOnlyList<string> SelectedTestIds => Tests.Where(t => t.IsSelected).Select(t => t.Id).ToList();

    [RelayCommand]
    private void Link()
    {
        if (Selected is null) return;
        _dialog.Close(this, new CloseDialogOptions { Success = true });
    }

    [RelayCommand]
    private void Cancel() => _dialog.Close(this, new CloseDialogOptions { Success = false });
}
