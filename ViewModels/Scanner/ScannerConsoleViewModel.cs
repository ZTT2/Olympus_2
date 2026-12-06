using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus.Simulation.Geometry.Scanner;

namespace Olympus_2.ViewModels.Scanner;

/// <summary>One exam on the worklist: who is scanned, their size, and the study.</summary>
public sealed record ScannerExam(string PatientName, string PatientId, bool Female, int AgeYears, double HeightCm, double WeightKg,
    string StudyName, BodyRegion Region, string Priority, string Source)
{
    /// <summary>The Sim Rad study the exam scans as (a Sim Med order's own); null: the practice study for the region.</summary>
    public string? StudyKey { get; init; }

    /// <summary>The Sim Med order this exam is (D269), or null for a practice patient.</summary>
    public Olympus_2.Services.SimRad.SimRadScannerOrder? SimMedOrder { get; init; }

    public bool IsSimMed => SimMedOrder is not null;

    /// <summary>The error planted in this exam for the trainee to catch (D271); None for a normal exam.</summary>
    public ScannerDrill Drill { get; init; }

    /// <summary>What the patient's wristband says (D271): the exam's patient unless a wrong-patient drill swapped it.</summary>
    public string? WristbandName { get; init; }
    public string? WristbandId { get; init; }

    /// <summary>The study the referrer asked for (D271): the exam's study unless a wrong-protocol drill loaded another.</summary>
    public string? RequestedStudy { get; init; }

    public string WristbandText => $"{WristbandName ?? PatientName} · {WristbandId ?? PatientId}";
    /// <summary>The wristband's name as a wristband prints it ("FAMILY, Given names" from the DICOM name), so it wraps between words.</summary>
    public string WristbandNameText => PrintedName(WristbandName ?? PatientName);

    private static string PrintedName(string dicomName)
    {
        var parts = dicomName.Split('^', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return parts.Length <= 1 ? dicomName : parts[0] + ", " + string.Join(' ', parts[1..]);
    }
    public string WristbandIdText => WristbandId ?? PatientId;
    public string RequestText => RequestedStudy ?? StudyName;

    /// <summary>The patient's date of birth (made up from the ID and age, the same every time; D280).</summary>
    public DateOnly BirthDate => BirthDateFor(PatientId, AgeYears, DateOnly.FromDateTime(DateTime.Today));

    /// <summary>The date of birth on the wristband (D280): the exam's patient's unless a wrong-patient drill swapped it.</summary>
    public DateOnly? WristbandBirthDate { get; init; }

    public string WristbandBirthText => "DOB " + (WristbandBirthDate ?? BirthDate).ToString("d MMM yyyy", CultureInfo.InvariantCulture);

    /// <summary>A date of birth for someone <paramref name="ageYears"/> old today: 1 to 365 days before that birthday, from the ID.</summary>
    public static DateOnly BirthDateFor(string patientId, int ageYears, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(patientId);
        var seed = 17;
        foreach (var ch in patientId) seed = unchecked(seed * 31 + ch);
        return today.AddYears(-ageYears).AddDays(-(1 + (int)((uint)seed % 365)));
    }

    /// <summary>The name as the patient says it: "Maria Reyes" from REYES^MARIA.</summary>
    public string SpokenName
    {
        get
        {
            var parts = PatientName.Split('^', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(p => CultureInfo.InvariantCulture.TextInfo.ToTitleCase(p.ToLowerInvariant())).ToArray();
            return parts.Length <= 1 ? string.Join(' ', parts) : string.Join(' ', parts[1..]) + " " + parts[0];
        }
    }

    public string SexText => Female ? "F" : "M";
    public string SizeText => $"{HeightCm.ToString("0", CultureInfo.CurrentCulture)} cm · {WeightKg.ToString("0", CultureInfo.CurrentCulture)} kg";
}

/// <summary>An error planted in a practice exam for the trainee to catch before the scan (D271).</summary>
public enum ScannerDrill
{
    None,
    /// <summary>The patient on the table is not the patient of the exam: the wristband says someone else.</summary>
    WrongPatient,
    /// <summary>The protocol loaded is for another study than the one the referrer asked for.</summary>
    WrongProtocol,
    /// <summary>Snap to study plants a range that stops short of the anatomy.</summary>
    RangeCutOff,
}

/// <summary>A patient position as the gantry panel offers it: its DICOM code and value.</summary>
public sealed record ScannerPositionOption(string Code, ScannerPatientPosition Position);

/// <summary>Which picture of the room the console shows.</summary>
public enum ScannerRoomMode
{
    /// <summary>The isometric room: gantry, table, patient and lasers.</summary>
    Room,
    /// <summary>Looking down the bore from the foot of the table, at the scan plane.</summary>
    Bore,
    /// <summary>The side (sagittal) alignment view.</summary>
    Side,
    /// <summary>The top (coronal) alignment view.</summary>
    Top,
    /// <summary>The topogram, with the scan range to plan on it (D260).</summary>
    Topogram,
}

/// <summary>How well the patient's centre sits on the isocentre.</summary>
public enum CentringGrade { Good, Fair, Poor }

/// <summary>
/// The scanner console (D258): the CT room for one exam, the gantry panel (table moves with their limits, lasers, Zero, Move to scan
/// plane, auto-centre, Home, the patient position at the gantry) and the readouts. Presentation state over the pure
/// <see cref="CtTable"/> model; no reference to the page that opened it (D52).
/// </summary>
public sealed partial class ScannerConsoleViewModel : ObservableObject
{
    /// <summary>Where the patient's vertex lies from the table's head end, mm.</summary>
    public const double VertexFromTableEndMm = 150;

    /// <summary>A move step while a button is held, mm (it grows the longer it is held).</summary>
    public const double StepMm = 4;

    private int _held;
    private DateTime _lastMove = DateTime.MinValue;

    public ScannerConsoleViewModel(ScannerExam exam, CtTableSpec? spec = null,
        Func<System.Threading.CancellationToken, Olympus.Simulation.Phantoms.Voxel.CtVoxelVolume?>? phantom = null)
    {
        Exam = exam;
        _phantom = phantom;
        Spec = spec ?? CtTableSpec.Generic;
        Profile = new PatientBodyProfile(exam.HeightCm, exam.WeightKg, exam.Female);
        _state = CtTableState.Home(Spec);
        Message = "Raise the table, move the patient in until the external laser is on the landmark, then press Zero.";
        Protocols = [ScannerProtocol.SimRad(exam.Region)];
        Protocol = Protocols[0];
        Refresh();
        InitContrast();
    }

    public ScannerExam Exam { get; }
    public CtTableSpec Spec { get; }
    public PatientBodyProfile Profile { get; }

    /// <summary>The window title.</summary>
    public string Title => $"Scanner · {Exam.PatientName} · {Exam.StudyName}";

    [ObservableProperty] private CtTableState _state;

    /// <summary>How the patient lies on the table (set at the gantry).</summary>
    [ObservableProperty] private ScannerPatientPosition _gantryPosition = ScannerPatientPosition.Hfs;

    /// <summary>The position the exam was registered with on the console.</summary>
    [ObservableProperty] private ScannerPatientPosition _consolePosition = ScannerPatientPosition.Hfs;

    [ObservableProperty] private ScannerRoomMode _roomMode = ScannerRoomMode.Room;
    [ObservableProperty] private string _message;
    [ObservableProperty] private bool _isMessageWarning;

    [ObservableProperty] private string _heightText = string.Empty;
    [ObservableProperty] private string _landmarkText = string.Empty;
    [ObservableProperty] private string _centringText = string.Empty;
    [ObservableProperty] private CentringGrade _centring;
    [ObservableProperty] private string _laserOnText = string.Empty;
    [ObservableProperty] private string _scanPlaneOnText = string.Empty;
    [ObservableProperty] private string _gantryDisplay = "----";
    [ObservableProperty] private string? _positionWarning;

    /// <summary>The positions the gantry panel offers, with their DICOM codes.</summary>
    public IReadOnlyList<ScannerPositionOption> Positions { get; } =
        ScannerPatientPositions.All.Select(p => new ScannerPositionOption(ScannerPatientPositions.DicomCode(p), p)).ToList();

    /// <summary>The gantry and console positions as DICOM codes.</summary>
    public string GantryPositionCode => ScannerPatientPositions.DicomCode(GantryPosition);
    public string ConsolePositionCode => ScannerPatientPositions.DicomCode(ConsolePosition);

    public bool IsRoomMode => RoomMode == ScannerRoomMode.Room;
    public bool IsBoreMode => RoomMode == ScannerRoomMode.Bore;
    public bool IsSideMode => RoomMode == ScannerRoomMode.Side;
    public bool IsTopMode => RoomMode == ScannerRoomMode.Top;
    public bool IsTopogramMode => RoomMode == ScannerRoomMode.Topogram;
    public bool IsRoomPicture => RoomMode != ScannerRoomMode.Topogram;

    partial void OnRoomModeChanged(ScannerRoomMode value)
    {
        OnPropertyChanged(nameof(IsRoomMode)); OnPropertyChanged(nameof(IsBoreMode));
        OnPropertyChanged(nameof(IsSideMode)); OnPropertyChanged(nameof(IsTopMode));
        OnPropertyChanged(nameof(IsTopogramMode)); OnPropertyChanged(nameof(IsRoomPicture));
    }

    public IReadOnlyList<ScannerRoomMode> RoomModes { get; } = Enum.GetValues<ScannerRoomMode>();

    /// <summary>Room z of a point <paramref name="fromVertexMm"/> along the patient (head-first or feet-first on the table).</summary>
    public double ZOf(double fromVertexMm)
    {
        var vertex = State.HeadMm - VertexFromTableEndMm;
        return ScannerPatientPositions.IsHeadFirst(GantryPosition)
            ? vertex - fromVertexMm
            : vertex - (Profile.HeightMm - fromVertexMm);
    }

    /// <summary>The distance from the vertex of the body point lying in room plane <paramref name="z"/>.</summary>
    public double FromVertexAt(double z)
    {
        var vertex = State.HeadMm - VertexFromTableEndMm;
        return ScannerPatientPositions.IsHeadFirst(GantryPosition) ? vertex - z : Profile.HeightMm - (vertex - z);
    }

    /// <summary>The patient as the table sees them: centred on the anatomy at the scan plane once in the gantry, else at the laser.</summary>
    public CtTablePatient TablePatient
    {
        get
        {
            var z = CtTable.IsInGantry(Spec, State.HeadMm) ? 0 : -Spec.ExternalLaserOffsetMm;
            var at = Profile.TablePatientAt(Math.Clamp(FromVertexAt(z), 0, Profile.HeightMm));
            return at with { ThicknessMm = Math.Max(at.ThicknessMm, Profile.MaxThicknessMm) };
        }
    }

    private CtTablePatient CentringPatient
    {
        get
        {
            var z = CtTable.IsInGantry(Spec, State.HeadMm) ? 0 : -Spec.ExternalLaserOffsetMm;
            return Profile.TablePatientAt(Math.Clamp(FromVertexAt(z), 0, Profile.HeightMm));
        }
    }

    /// <summary>Moves the table (+ up, + into the gantry); held buttons call it repeatedly and it speeds up.</summary>
    [RelayCommand]
    private void Nudge(string direction)
    {
        var now = DateTime.UtcNow;
        _held = (now - _lastMove).TotalMilliseconds < 250 ? _held + 1 : 0;
        _lastMove = now;
        var step = StepMm * (_held < 6 ? 1 : _held < 20 ? 3 : 8);
        var (dh, dz) = direction switch
        {
            "Up" => (step, 0.0),
            "Down" => (-step, 0.0),
            "In" => (0.0, step * 2),
            "Out" => (0.0, -step * 2),
            _ => (0.0, 0.0),
        };
        Apply(CtTable.Move(Spec, TablePatient, State, dh, dz));
    }

    [RelayCommand]
    private void ToggleLasers() => State = CtTable.SetLasers(State, !State.LasersOn);

    [RelayCommand]
    private void Zero()
    {
        State = CtTable.Zero(State);
        var region = Profile.RegionAt(FromVertexAt(-Spec.ExternalLaserOffsetMm));
        Say(region is null
            ? "Zero set, but the external laser is not on the patient."
            : $"Zero set on the {RegionName(region.Value)}. Now press Move to scan plane.", region is null);
    }

    [RelayCommand]
    private void MoveToScanPlane() => Apply(CtTable.MoveToScanPlane(Spec, TablePatient, State),
        "The landmark is in the scan plane. Check the centring, then take the topogram.");

    [RelayCommand]
    private void AutoCentre()
    {
        var target = CtTable.AutoCentreHeightMm(Spec, CentringPatient);
        Apply(CtTable.Move(Spec, TablePatient, State, target - State.HeightMm, 0), "Auto-centre: the table height puts the patient's centre at the isocentre.");
    }

    [RelayCommand]
    private void Home()
    {
        var out1 = CtTable.Move(Spec, TablePatient, State, 0, Spec.HomeMm - State.HeadMm);
        var down = CtTable.Move(Spec, TablePatient, out1.State, Spec.MinHeightMm - out1.State.HeightMm, 0);
        State = down.State with { ZeroHeadMm = null };
        Say("Home: the table is out and down for transfer.", false);
    }

    [RelayCommand]
    private void SetGantryPosition(ScannerPatientPosition p) => GantryPosition = p;

    [RelayCommand]
    private void SetRoomMode(ScannerRoomMode m) => RoomMode = m;

    private void Apply(CtTableMove move, string? done = null)
    {
        State = move.State;
        switch (move.Stop)
        {
            case CtTableStop.None: if (done is not null) Say(done, false); break;
            case CtTableStop.BelowEntryHeight: Say($"Raise the table to {Spec.MinEntryHeightMm:0} mm before it goes into the gantry.", true); break;
            case CtTableStop.BoreClearance: Say("Stopped: the patient would come too close to the bore.", true); break;
            case CtTableStop.TravelLimit: Say("The table is at the end of its travel.", true); break;
            case CtTableStop.Overload: Say($"The patient is over the table's {Spec.MaxLoadKg:0} kg limit; it will not move.", true); break;
            case CtTableStop.NoZero: Say("Press Zero at the external laser first.", true); break;
        }
    }

    private void Say(string text, bool warning)
    {
        Message = text;
        IsMessageWarning = warning;
    }

    partial void OnStateChanged(CtTableState value) => Refresh();
    partial void OnGantryPositionChanged(ScannerPatientPosition value) { OnPropertyChanged(nameof(GantryPositionCode)); Refresh(); }
    partial void OnConsolePositionChanged(ScannerPatientPosition value) { OnPropertyChanged(nameof(ConsolePositionCode)); Refresh(); }

    private void Refresh()
    {
        var c = CultureInfo.CurrentCulture;
        HeightText = State.HeightMm.ToString("0", c) + " mm";
        var landmark = CtTable.LandmarkToScanPlaneMm(Spec, State);
        LandmarkText = landmark is { } l ? (l > 0 ? "+" : "") + l.ToString("0", c) + " mm" : "no zero";
        GantryDisplay = landmark is { } g ? g.ToString("0", c).PadLeft(5) : "----";
        var error = CtTable.CentringErrorMm(Spec, CentringPatient, State);
        CentringText = (error > 0 ? "+" : "") + error.ToString("0", c) + " mm";
        Centring = Math.Abs(error) <= 10 ? CentringGrade.Good : Math.Abs(error) <= 30 ? CentringGrade.Fair : CentringGrade.Poor;
        LaserOnText = RegionText(FromVertexAt(-Spec.ExternalLaserOffsetMm));
        ScanPlaneOnText = RegionText(FromVertexAt(0));
        PositionWarning = ScannerPatientPositions.MismatchWarning(ConsolePosition, GantryPosition);
        RefreshPlan();
    }

    private string RegionText(double fromVertexMm) => Profile.RegionAt(fromVertexMm) is { } r ? RegionName(r) : "off the patient";

    /// <summary>A region's name in running text.</summary>
    public static string RegionName(BodyRegion r) => r switch
    {
        BodyRegion.Head => "head",
        BodyRegion.Neck => "neck",
        BodyRegion.Chest => "chest",
        BodyRegion.Abdomen => "abdomen",
        BodyRegion.Pelvis => "pelvis",
        _ => "legs",
    };
}
