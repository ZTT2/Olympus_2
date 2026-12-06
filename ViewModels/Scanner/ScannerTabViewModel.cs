using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus.Simulation.Geometry.Scanner;
using Olympus_2.Models.Simulation;
using Olympus_2.Models.SimMed;
using Olympus_2.Services.SimRad;

namespace Olympus_2.ViewModels.Scanner;

/// <summary>
/// The Sim Rad page's Scanner tab (D258): a modality worklist like a department's, and Start exam, which opens the scanner console for
/// the chosen exam in its own window (full screen with F11). Practice patients, and with the Sim Med door open, Sim Med's CT orders
/// (D269). Child view model of the Simulation page (D52): no reference to it.
/// </summary>
public sealed partial class ScannerTabViewModel : ViewModelBase, IDisposable
{
    public const string Lead = "Position the patient, take the topogram and plan the scan, like at a real scanner.";

    private readonly SimRadScannerDoor _door;
    private readonly Action<Action> _onUi;

    /// <summary>
    /// A tab over <paramref name="door"/> (the app's door by default); <paramref name="onUi"/> runs a worklist change on the UI thread (the
    /// door raises its changes on Sim Med's thread).
    /// </summary>
    public ScannerTabViewModel(SimRadScannerDoor? door = null, Action<Action>? onUi = null)
    {
        _door = door ?? SimRadScannerDoor.App;
        _onUi = onUi ?? (a => { if (Avalonia.Threading.Dispatcher.UIThread.CheckAccess()) a(); else Avalonia.Threading.Dispatcher.UIThread.Post(a); });
        _takeSimMedOrders = _door.IsOpen;
        foreach (var e in Practice) Worklist.Add(e);
        SyncSimMedOrders();
        _door.OrdersChanged += OnOrdersChanged;
        SelectedExam = Worklist[0];
        RefreshVoiceStatus();
    }

    /// <summary>The practice patients: different sizes, each with a study.</summary>
    public static IReadOnlyList<ScannerExam> Practice { get; } = new[]
    {
        new ScannerExam("HOLT^DANIEL", "PR-1001", false, 45, 178, 82, "CT head without contrast", BodyRegion.Head, "Routine", "Practice"),
        new ScannerExam("REYES^MARIA", "PR-1002", true, 38, 165, 63, "CT chest", BodyRegion.Chest, "Routine", "Practice"),
        new ScannerExam("OKAFOR^SAMUEL", "PR-1003", false, 52, 175, 135, "CT abdomen and pelvis", BodyRegion.Abdomen, "Urgent", "Practice"),
        new ScannerExam("LINDQVIST^EDITH", "PR-1004", true, 71, 152, 46, "CT abdomen and pelvis", BodyRegion.Abdomen, "Routine", "Practice"),
        new ScannerExam("PATEL^ARJUN", "PR-1005", false, 10, 140, 34, "CT head without contrast", BodyRegion.Head, "STAT", "Practice"),
    };

    /// <summary>The worklist: Sim Med's orders first (newest last among them), then the practice patients.</summary>
    public ObservableCollection<ScannerExam> Worklist { get; } = [];

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(StartExamCommand))]
    private ScannerExam? _selectedExam;

    /// <summary>The Sim Med door (D269): true, Sim Med's CT orders come to this worklist when the patient is on the table.</summary>
    [ObservableProperty] private bool _takeSimMedOrders;

    partial void OnTakeSimMedOrdersChanged(bool value) => _door.IsOpen = value;

    /// <summary>The worklist entry for a Sim Med order.</summary>
    public static ScannerExam ExamFor(SimRadScannerOrder order)
    {
        ArgumentNullException.ThrowIfNull(order);
        var r = order.Request;
        var p = r.Patient;
        return new ScannerExam(string.IsNullOrWhiteSpace(p.Name) ? "SIM^MED^PATIENT" : p.Name, $"SM-{r.OrderId}", p.Sex == PatientSex.Female, p.AgeYears,
            p.HeightCm, p.WeightKg, r.Study.Name, RegionFor(r.Study.Region), "STAT", "Sim Med")
        {
            StudyKey = r.Study.Key,
            SimMedOrder = order,
        };
    }

    /// <summary>The body region a Sim Med study is planned on (a trauma series starts on the chest; drag the range over the rest).</summary>
    public static BodyRegion RegionFor(SimImagingRegion region) => region switch
    {
        SimImagingRegion.Head => BodyRegion.Head,
        SimImagingRegion.HeadAndNeck => BodyRegion.Neck,
        SimImagingRegion.AbdomenAndPelvis => BodyRegion.Abdomen,
        SimImagingRegion.Pelvis => BodyRegion.Pelvis,
        _ => BodyRegion.Chest,
    };

    private void OnOrdersChanged(object? sender, EventArgs e) => _onUi(SyncSimMedOrders);

    /// <summary>Adds the door's new orders to the top of the worklist and takes away the ones that left it.</summary>
    private void SyncSimMedOrders()
    {
        var waiting = _door.Waiting;
        foreach (var gone in Worklist.Where(x => x.SimMedOrder is { } o && !waiting.Contains(o)).ToList())
        {
            Worklist.Remove(gone);
            if (ReferenceEquals(SelectedExam, gone)) SelectedExam = Worklist.FirstOrDefault();
        }
        var index = Worklist.Count(x => x.IsSimMed);
        foreach (var order in waiting.Where(o => Worklist.All(x => x.SimMedOrder != o)))
            Worklist.Insert(index++, ExamFor(order));
    }

    /// <summary>
    /// Where a console's topogram gets its body (D260): the exam patient's whole-body phantom, the male one for a man (D261), downloaded
    /// with Sim Rad's real phantoms (starts the download and gives null while it is not here). Tests replace it.
    /// </summary>
    public Func<ScannerExam, System.Threading.CancellationToken, Olympus.Simulation.Phantoms.Voxel.CtVoxelVolume?> PhantomSource { get; set; } =
        (exam, _) => SimRadVoxelPhantoms.ForApp().LoadOrStartDownload(exam.Female ? SimRadVoxelPhantoms.Person : SimRadVoxelPhantoms.Man);

    /// <summary>Asks the view to show a console window for the exam (the view owns the windows, D37).</summary>
    public event EventHandler<ScannerConsoleViewModel>? ConsoleRequested;

    /// <summary>Asks the view to close every console window (the page is leaving).</summary>
    public event EventHandler? ConsolesCloseRequested;

    /// <summary>The practice's CT dose notification levels (D240, D242), read when a console shows a plan. Tests replace it.</summary>
    public Func<IReadOnlyList<double>> CtNotificationLevels { get; set; } =
        () => Olympus_2.Models.Dosimetry.DoseNotificationLevels.GetAll()[Olympus_2.Models.Dosimetry.DoseReport.Ct];

    /// <summary>Saves a scored scan to the score history (D270) and returns its row. Tests replace it.</summary>
    public Func<ScannerExam, ScanScore, double, ScanScoreRecord> SaveScore { get; set; } =
        (exam, score, dlp) => ScanScoreHistory.Add(score, exam.PatientName, exam.StudyName, exam.Source, dlp);

    /// <summary>Reads the scored scans the account may see (D270), newest first. Tests replace it.</summary>
    public Func<IReadOnlyList<ScanScoreRecord>> LoadScores { get; set; } = () => ScanScoreHistory.Visible();

    /// <summary>The score history (D270): read when Scores is first shown, then kept current as scans finish.</summary>
    public ObservableCollection<ScanScoreRecord> Scores { get; } = [];

    private bool _scoresLoaded;

    /// <summary>True: the tab shows the score history; false: the worklist.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowWorklist))]
    private bool _showScores;

    public bool ShowWorklist
    {
        get => !ShowScores;
        set => ShowScores = !value;
    }

    /// <summary>Why the score history could not be read or written, or null.</summary>
    [ObservableProperty] private string? _scoresMessage;

    public bool HasNoScores => _scoresLoaded && Scores.Count == 0 && ScoresMessage is null;

    partial void OnShowScoresChanged(bool value)
    {
        if (value && !_scoresLoaded) RefreshScores();
    }

    /// <summary>Reads the score history again.</summary>
    [RelayCommand]
    private void RefreshScores()
    {
        try
        {
            var rows = LoadScores();
            Scores.Clear();
            foreach (var r in rows) Scores.Add(r);
            ScoresMessage = null;
        }
        catch (Microsoft.Data.Sqlite.SqliteException e)
        {
            ScoresMessage = "The score history could not be read: " + e.Message;
        }
        catch (InvalidOperationException e)
        {
            ScoresMessage = "The score history could not be read: " + e.Message;
        }
        _scoresLoaded = true;
        OnPropertyChanged(nameof(HasNoScores));
    }

    /// <summary>Keeps a finished scan's score in the history (D270); a history that can't be written leaves a message, not a crash.</summary>
    private void KeepScore(ScannerExam exam, ScanScore score, double dlp)
    {
        try
        {
            var row = SaveScore(exam, score, dlp);
            if (_scoresLoaded) Scores.Insert(0, row);
            ScoresMessage = null;
        }
        catch (Microsoft.Data.Sqlite.SqliteException e)
        {
            ScoresMessage = "The last scan's score could not be saved: " + e.Message;
        }
        catch (InvalidOperationException e)
        {
            ScoresMessage = "The last scan's score could not be saved: " + e.Message;
        }
        OnPropertyChanged(nameof(HasNoScores));
    }

    /// <summary>Error drills (D271): true, each practice exam started gets one planted error to catch (Sim Med's orders never do).</summary>
    [ObservableProperty] private bool _errorDrills;

    /// <summary>Picks a number from 0 to n − 1 (which error a drill plants). Tests replace it.</summary>
    public Func<int, int> Pick { get; set; } = Random.Shared.Next;

    /// <summary>The exam with <paramref name="drill"/> planted in it: another patient's wristband, another study's protocol, or a cut-off range.</summary>
    public static ScannerExam WithDrill(ScannerExam exam, ScannerDrill drill)
    {
        ArgumentNullException.ThrowIfNull(exam);
        switch (drill)
        {
            case ScannerDrill.WrongPatient:
                var other = Practice.FirstOrDefault(p => p.PatientId != exam.PatientId && p.Female == exam.Female)
                            ?? Practice.First(p => p.PatientId != exam.PatientId);
                return exam with { Drill = drill, WristbandName = other.PatientName, WristbandId = other.PatientId, WristbandBirthDate = other.BirthDate };
            case ScannerDrill.WrongProtocol:
                var (region, study) = exam.Region == BodyRegion.Head ? (BodyRegion.Chest, "CT chest") : (BodyRegion.Head, "CT head without contrast");
                return exam with { Drill = drill, Region = region, StudyName = study, StudyKey = null, RequestedStudy = exam.StudyName };
            case ScannerDrill.RangeCutOff:
                return exam with { Drill = drill };
            default:
                return exam;
        }
    }

    private bool CanStartExam() => SelectedExam is not null;

    /// <summary>Opens the scanner console for the selected exam; a Sim Med order's scan goes back to Sim Med.</summary>
    [RelayCommand(CanExecute = nameof(CanStartExam))]
    private void StartExam()
    {
        if (SelectedExam is not { } exam) return;
        if (ErrorDrills && !exam.IsSimMed) exam = WithDrill(exam, (ScannerDrill)(Pick(3) + 1));
        var console = new ScannerConsoleViewModel(exam, phantom: ct => PhantomSource(exam, ct)) { CtNotificationLevels = CtNotificationLevels };
        console.Voice = RoomVoice;
        console.Protocols = ProtocolsFor(exam);
        console.Protocol = ChosenProtocol is { } chosen && chosen.Region == exam.Region ? chosen : console.Protocols[0];
        console.KeepScore = (c, score) => KeepScore(c.Exam, score, c.ExamDlpMGyCm);
        if (exam.SimMedOrder is { } order)
            console.Scan = (r, ct) => SimRadScannerScan.RunOrderAsync(order, _door, r, ct,
                note: console.PendingScore is { } s ? "Scan score " + s.Summary : null);
        ConsoleRequested?.Invoke(this, console);
    }

    public void Dispose()
    {
        CloseVoice();
        _door.OrdersChanged -= OnOrdersChanged;
        ConsolesCloseRequested?.Invoke(this, EventArgs.Empty);
    }
}
