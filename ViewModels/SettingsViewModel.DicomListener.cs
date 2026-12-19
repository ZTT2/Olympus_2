using System;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Controls;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services.Dicom;

namespace Olympus_2.ViewModels;

/// <summary>
/// Settings › DICOM Listener (idea DCM.19; administrators and physicists, this computer): Receive images from scanners, the AE title,
/// the port and the import folder, saved to <c>dicom-listener.json</c> as soon as a valid value is entered; a change while the
/// listener is on restarts it. The status pill follows <see cref="DicomListener.StateChanged"/> while the page is open.
/// </summary>
public partial class SettingsViewModel
{
    private bool _loadingDicomListener, _followingDicomListener;
    private Dispatcher? _dicomListenerDispatcher;

    /// <summary>The section shows for administrators and physicists only.</summary>
    public bool CanUseDicomListener => AccessLevels.CanUsePhysicistApplications(GlobalConfig.currentUser?.AccessLevel);

    /// <summary>Receive images from scanners (the listener binds its port only while this is on).</summary>
    [ObservableProperty] private bool _dicomListenerEnabled;

    /// <summary>The called AE title scanners send to.</summary>
    [ObservableProperty] private string _dicomListenerAeTitle = DicomListenerSettings.DefaultAeTitle;

    /// <summary>The clinical AE title (phantomless QA, B4.06): images sent to it are measured for noise and dropped. Blank: off.</summary>
    [ObservableProperty] private string _dicomListenerClinicalAeTitle = string.Empty;

    /// <summary>The TCP port.</summary>
    [ObservableProperty] private decimal? _dicomListenerPort = DicomListenerSettings.DefaultPort;

    /// <summary>Where received images are written, one folder per series.</summary>
    [ObservableProperty] private string _dicomListenerFolder = string.Empty;

    /// <summary>"Listening on port 11112 as OLYMPUS", "Off" or why it could not listen.</summary>
    [ObservableProperty] private string _dicomListenerStatus = DicomListener.OffStatus;

    /// <summary>The status pill's tone: Ok while listening, Bad when it failed, Neutral when off.</summary>
    [ObservableProperty] private string _dicomListenerTone = StatusBadgeCell.Neutral;

    /// <summary>"No images received yet." or "12 images received, the last at 14:02."</summary>
    [ObservableProperty] private string _dicomListenerActivity = string.Empty;

    /// <summary>Why the values entered can't be used (nothing is saved until they can), or null.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasDicomListenerProblem))]
    private string? _dicomListenerProblem;

    public bool HasDicomListenerProblem => !string.IsNullOrEmpty(DicomListenerProblem);

    public int DicomListenerPortMinimum => 1;
    public int DicomListenerPortMaximum => 65535;

    /// <summary>The last start or stop the page asked for (tests await it).</summary>
    internal Task DicomListenerTask { get; private set; } = Task.CompletedTask;

    private void LoadDicomListener()
    {
        if (!CanUseDicomListener) return;
        if (!_followingDicomListener)
        {
            _dicomListenerDispatcher = Dispatcher.UIThread;
            DicomListener.Shared.StateChanged += OnDicomListenerChanged;
            _followingDicomListener = true;
        }
        var settings = DicomListenerSettings.Load();
        _loadingDicomListener = true;
        DicomListenerEnabled = settings.Enabled;
        DicomListenerAeTitle = settings.TrimmedAeTitle;
        DicomListenerClinicalAeTitle = settings.TrimmedClinicalAeTitle ?? string.Empty;
        DicomListenerPort = settings.Port;
        DicomListenerFolder = settings.ImportFolderPath;
        _loadingDicomListener = false;
        RefreshDicomListener();
    }

    private void StopFollowingDicomListener()
    {
        if (_followingDicomListener) DicomListener.Shared.StateChanged -= OnDicomListenerChanged;
        _followingDicomListener = false;
    }

    partial void OnDicomListenerEnabledChanged(bool value) => SaveDicomListener();

    partial void OnDicomListenerAeTitleChanged(string value) => SaveDicomListener();

    partial void OnDicomListenerClinicalAeTitleChanged(string value) => SaveDicomListener();

    partial void OnDicomListenerPortChanged(decimal? value) => SaveDicomListener();

    partial void OnDicomListenerFolderChanged(string value) => SaveDicomListener();

    /// <summary>Checks the values; valid ones are saved and applied (a running listener restarts, a turned-off one stops).</summary>
    private void SaveDicomListener()
    {
        if (_loadingDicomListener || !CanUseDicomListener) return;
        var port = DicomListenerPort is { } p && p == decimal.Truncate(p) && p is >= 1 and <= 65535 ? (int)p : 0;
        var folder = (DicomListenerFolder ?? string.Empty).Trim();
        var settings = new DicomListenerSettings(DicomListenerEnabled, DicomListenerAeTitle ?? string.Empty, port,
            folder.Length == 0 || string.Equals(folder, DicomListenerSettings.DefaultImportFolder, StringComparison.OrdinalIgnoreCase) ? null : folder)
        {
            ClinicalAeTitle = string.IsNullOrWhiteSpace(DicomListenerClinicalAeTitle) ? null : DicomListenerClinicalAeTitle,
        };
        DicomListenerProblem = settings.Problem;
        if (DicomListenerProblem is not null) return;
        if (!DicomListenerSettings.Save(settings))
            NotifyUser("Settings", "The DICOM listener settings could not be saved; they apply until Olympus closes.", success: false);
        var listener = DicomListener.Shared;
        if (settings.Enabled || listener.State != DicomListenerState.Off)
            DicomListenerTask = Task.Run(() => listener.Apply(settings));
    }

    /// <summary>Browse: chooses the import folder.</summary>
    [RelayCommand]
    private async Task BrowseDicomListenerFolder(Control? anchor)
    {
        if (anchor is null || TopLevel.GetTopLevel(anchor) is not { } top) return;
        var folders = await top.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = "Choose the folder for received images" });
        if (folders.Select(f => f.TryGetLocalPath()).OfType<string>().FirstOrDefault() is { } path) DicomListenerFolder = path;
    }

    /// <summary>The listener changed (on any thread): refresh on the page's dispatcher (as <see cref="OnComputeChanged"/>).</summary>
    private void OnDicomListenerChanged()
    {
        var dispatcher = _dicomListenerDispatcher ?? Dispatcher.UIThread;
        if (dispatcher.CheckAccess()) RefreshDicomListener();
        else dispatcher.Post(RefreshDicomListener);
    }

    private void RefreshDicomListener()
    {
        var listener = DicomListener.Shared;
        var state = listener.State;
        DicomListenerStatus = listener.StatusText;
        DicomListenerTone = state switch
        {
            DicomListenerState.Listening => StatusBadgeCell.Ok,
            DicomListenerState.Failed => StatusBadgeCell.Bad,
            _ => StatusBadgeCell.Neutral,
        };
        var count = listener.InstancesReceived;
        DicomListenerActivity = count == 0 || listener.LastReceivedAt is not { } last
            ? "No images received yet."
            : string.Create(CultureInfo.CurrentCulture, $"{count.Plural("image")} received, the last at {last:HH:mm}.");
    }
}
