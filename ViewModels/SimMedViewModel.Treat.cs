using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.SimMed;
using Olympus_2.ViewModels.SimMed;
using Olympus_2.Views;

namespace Olympus_2.ViewModels;

/// <summary>The order bar and the Treat workspace: drugs, pumps, interventions, bleeding and valves, imaging, rhythm.</summary>
public sealed partial class SimMedViewModel
{
    // ---- order bar ----

    [ObservableProperty] private string _orderText = "";
    [ObservableProperty] private string _orderPreview = "Type an order: a drug and dose, a rhythm, \"bp 90/50 over 1 min\", \"intubate\", \"in 2 min vt\".";
    [ObservableProperty] private string? _orderWarning;

    partial void OnOrderTextChanged(string value)
    {
        var order = SimOrderParser.Parse(value, this);
        OrderPreview = order?.Label ?? "Type an order: a drug and dose, a rhythm, \"bp 90/50 over 1 min\", \"intubate\", \"in 2 min vt\".";
        OrderWarning = order?.Warning;
    }

    /// <summary>Runs the order in the order bar (Enter) and clears it; leaves it when not understood.</summary>
    [RelayCommand]
    private void RunOrder()
    {
        if (IsDisposed || SimOrderParser.Parse(OrderText, this) is not { IsUnderstood: true } order) return;
        order.Run!(this);
        OrderText = "";
        Tick();
    }

    // ---- drugs ----

    public IReadOnlyList<SimDrug> Drugs { get; private set; } = SimDrugs.Everything.Where(d => d.CanBolus).ToList();

    [ObservableProperty] private SimDrug _selectedDrug = SimDrugs.Ketamine;
    [ObservableProperty] private decimal? _doseAmount = (decimal)SimDrugs.Ketamine.ReferenceBolus;

    public string DoseUnitText => DoseUnits.Label(SelectedDrug.BolusUnit);

    /// <summary>"322 mg · 32.2 mL of 10 mg/mL"; and the dose as a multiple of the reference.</summary>
    public string DoseCalcText
    {
        get
        {
            if (DoseAmount is not { } a) return "";
            var d = SelectedDrug;
            var kg = Physiology.Patient.WeightKg;
            var parts = new List<string>();
            if (DoseUnits.IsPerKg(d.BolusUnit))
                parts.Add($"{Num(DoseMath.Total((double)a, d.BolusUnit, kg))} {DoseUnitText.Replace("/kg", "", StringComparison.Ordinal)} for {Num(kg)} kg");
            if (DoseMath.Millilitres(d, (double)a, d.BolusUnit, kg) is { } ml && d.Concentration.Unit != DoseUnit.Ml)
                parts.Add($"{Num(ml)} mL of {d.Concentration}");
            parts.Add($"{Num(DoseMath.OfReference(d, (double)a, d.BolusUnit, kg))}× reference");
            return string.Join(" · ", parts);
        }
    }

    public bool IsDoseHigh => DoseAmount is { } a && (double)a / SelectedDrug.ReferenceBolus >= 2.5;

    partial void OnSelectedDrugChanged(SimDrug value)
    {
        DoseAmount = (decimal)value.ReferenceBolus;
        OnPropertyChanged(nameof(DoseUnitText));
        OnPropertyChanged(nameof(DoseCalcText));
        OnPropertyChanged(nameof(SelectedDrugText));
        ShowSelectedInCart();
    }

    // ---- the drug cart: drawers by effect ----

    /// <summary>The drawers that hold a bolus drug, top to bottom; one is open at a time.</summary>
    public IReadOnlyList<DrugCartDrawer> CartDrawers { get; private set; } = [];

    /// <summary>"Ketamine, from drawer 3 (Intubation)" above the dose.</summary>
    public string SelectedDrugText
    {
        get
        {
            var drawer = DrugDrawers.Info(DrugDrawers.Of(SelectedDrug));
            return $"{SelectedDrug.Name}, from drawer {drawer.Number} ({drawer.Name})";
        }
    }

    /// <summary>Fills the drawers from <see cref="Drugs"/> (at start and when the library changes).</summary>
    private void BuildDrugCart()
    {
        CartDrawers = DrugDrawers.Sort(Drugs)
            .Select(d => new DrugCartDrawer(d.Drawer, d.Drugs.Select(x => new DrugCartItem(x, drug => SelectedDrug = drug)).ToList(), OpenDrawer))
            .ToList();
        OnPropertyChanged(nameof(CartDrawers));
        ShowSelectedInCart();
    }

    private void OpenDrawer(DrugCartDrawer drawer)
    {
        foreach (var d in CartDrawers) d.IsOpen = d == drawer;
    }

    /// <summary>Marks the chosen drug and opens its drawer.</summary>
    private void ShowSelectedInCart()
    {
        DrugCartDrawer? holding = null;
        foreach (var d in CartDrawers)
        foreach (var item in d.Items)
        {
            item.IsSelected = item.Drug.Key == SelectedDrug.Key;
            if (item.IsSelected) holding = d;
        }
        if (holding is { IsOpen: false }) OpenDrawer(holding);
    }

    partial void OnDoseAmountChanged(decimal? value)
    {
        OnPropertyChanged(nameof(DoseCalcText));
        OnPropertyChanged(nameof(IsDoseHigh));
    }

    [RelayCommand]
    private void GiveDose()
    {
        if (IsDisposed || DoseAmount is not { } a) return;
        Physiology.GiveBolus(SelectedDrug, (double)a);
        Tick();
    }

    [RelayCommand]
    private void GiveDrugByKey(string key)
    {
        if (IsDisposed || SimDrugs.Find(key) is not { } d) return;
        Physiology.GiveBolus(d, d.ReferenceBolus);
        Tick();
    }

    // ---- pumps, interventions, bleeding, imaging, rhythm ----

    public IReadOnlyList<PumpRow> Pumps { get; private set; } = [];
    public IReadOnlyList<InterventionGroup> InterventionGroups { get; private set; } = [];
    public BulkObservableCollection<BleedRow> Bleeds { get; } = [];
    public IReadOnlyList<BleedSite> BleedSiteChoices { get; } = BleedSites.Startable;
    [ObservableProperty] private BleedSite _newBleedSite = BleedSite.LeftThigh;
    [ObservableProperty] private decimal? _newBleedRate = 150;
    [ObservableProperty] private string _bloodLossText = "0 mL";
    [ObservableProperty] private bool _hasBleeds;
    [ObservableProperty] private string _bloodLossClassText = "Class I";
    public string ValveControllerText => $"Blood rig: {Physiology.ValveControllerName} ({Physiology.ValveCount} valves) · IV rig: {Physiology.InfusionDeviceName}";

    public IReadOnlyList<ImagingStudy> Studies => ImagingStudies.All;
    [ObservableProperty] private ImagingStudy _selectedStudy = ImagingStudies.All[0];
    public BulkObservableCollection<ImagingOrderRow> ImagingOrderRows { get; } = [];

    public IReadOnlyList<RhythmInfo> Rhythms => CardiacRhythms.All;
    [ObservableProperty] private RhythmInfo _selectedRhythm = CardiacRhythms.Info(CardiacRhythm.Sinus);
    [ObservableProperty] private string _rhythmText = "Sinus";
    [ObservableProperty] private string _ecgFindingsText = "Normal ECG";

    /// <summary>Interventions shown as quick buttons in Run and in the bay.</summary>
    public IReadOnlyList<InterventionRow> QuickInterventions { get; private set; } = [];
    public IReadOnlyList<InterventionRow> AirwayInterventions { get; private set; } = [];
    public IReadOnlyList<InterventionRow> TemperatureInterventions { get; private set; } = [];

    private void BuildTreat()
    {
        BuildDrugCart();
        Pumps = InfusionPump.Channels.Select(c => new PumpRow(c,
            (ch, d, r) => { Physiology.SetInfusion(ch, d, r); Tick(); },
            ch => { Physiology.StopInfusion(ch); Tick(); })).ToList();
        var defaults = new[] { "norepinephrine", "ketamine", "saline", "propofol" };
        for (var i = 0; i < Pumps.Count; i++) Pumps[i].Drug = SimDrugs.Find(defaults[i]);

        var rows = Interventions.All.ToDictionary(i => i.Kind,
            i => new InterventionRow(i, new RelayCommand(() => { Physiology.Perform(i.Kind); Tick(); })));
        InterventionGroups = Enum.GetValues<AbcdeLetter>()
            .Select(l => new InterventionGroup(l.ToString(), rows.Values.Where(r => r.Info.Letter == l).ToList())).ToList();
        QuickInterventions = new[] { InterventionKind.Oxygen, InterventionKind.BagValveMask, InterventionKind.Intubation,
                InterventionKind.IvAccess, InterventionKind.Cpr, InterventionKind.Defibrillation, InterventionKind.WarmBlankets, InterventionKind.IcePacks }
            .Select(k => rows[k]).ToList();
        AirwayInterventions = rows.Values.Where(r => r.Info.Letter == AbcdeLetter.A || r.Info.Kind == InterventionKind.Oxygen).ToList();
        TemperatureInterventions = new[] { InterventionKind.WarmBlankets, InterventionKind.ForcedAirWarmer, InterventionKind.IcePacks,
            InterventionKind.EvaporativeCooling }.Select(k => rows[k]).ToList();
        _interventionRows = rows.Values.ToList();
    }

    private List<InterventionRow> _interventionRows = [];

    [RelayCommand]
    private void StartBleed()
    {
        if (IsDisposed || NewBleedRate is not { } r) return;
        Physiology.StartBleed(NewBleedSite, (double)r);
        Tick();
    }

    [RelayCommand]
    private void Transfuse()
    {
        Physiology.Perform(InterventionKind.Transfusion);
        Tick();
    }

    [RelayCommand]
    private void OrderStudy()
    {
        if (IsDisposed) return;
        BeforeImagingOrder(SelectedStudy);   // SMD.10, SMD.11: screening answers and the ALARA prompt
        Physiology.OrderImaging(SelectedStudy);
        Tick();
    }

    [RelayCommand]
    private void SetRhythm()
    {
        if (IsDisposed) return;
        Physiology.SetRhythm(SelectedRhythm.Rhythm);
        Tick();
    }

    /// <summary>The pump rows (Treat and the bay's IV pole).</summary>
    private void RefreshPumps()
    {
        var p = Physiology;
        for (var i = 0; i < Pumps.Count; i++) Pumps[i].Refresh(p.Pumps[i], p.Patient.WeightKg);
    }

    private void RefreshTreat(bool pumps = true)
    {
        var p = Physiology;
        if (pumps) RefreshPumps();
        foreach (var r in _interventionRows) r.IsRunning = p.RunningInterventions.ContainsKey(r.Info.Kind);

        if (Bleeds.Count != p.Bleeds.Count)
            Bleeds.ReplaceAll(p.Bleeds.Select(b => Bleeds.FirstOrDefault(x => x.Id == b.Id)
                ?? new BleedRow(b, (id, rate) => p.SetBleedRate(id, rate), (id, c) => { p.ControlBleed(id, c); Tick(); })));
        var full = 250.0;
        foreach (var row in Bleeds)
            if (p.Bleeds.FirstOrDefault(b => b.Id == row.Id) is { } b) row.Refresh(b, p.EffectiveRate(b), full);

        HasBleeds = Bleeds.Count > 0;
        BloodLossText = $"{p.BloodLossMl.ToString("0", CultureInfo.CurrentCulture)} mL";
        BloodLossClassText = BloodLoss.ClassName(BloodLoss.Class(p.BloodLossFraction)) + " haemorrhage";
        if (ImagingOrderRows.Count != p.ImagingOrders.Count || ImagingOrderRows.Zip(p.ImagingOrders).Any(x => x.First.Status != Status(x.Second.Status)))
        {
            ImagingOrderRows.ReplaceAll(p.ImagingOrders.Select(OrderRow));
            OnPropertyChanged(nameof(HasImagingOrders));
        }
        RhythmText = p.RhythmInfo.Name;
        var ecg = p.Morphology.Findings();
        EcgFindingsText = ecg.Count == 0 ? "No ST or T changes" : string.Join("; ", ecg);
    }

    /// <summary>The console row of <paramref name="o"/>: Open images (to the Imaging workspace, D184) only while its series folder is there (D162).</summary>
    private ImagingOrderRow OrderRow(ImagingOrder o)
    {
        string? folder = o.Status == ImagingOrderStatus.ImagesReady && o.ImagesReference is { } f && Directory.Exists(f) ? f : null;
        return new ImagingOrderRow(o.Study.Name, Status(o.Status), o.Findings,
            folder is null ? null : new AsyncRelayCommand(() => ShowOrderImagesAsync(o.Study.Name, folder)));
    }

    private static string Status(ImagingOrderStatus s) => s switch
    {
        ImagingOrderStatus.Ordered => "Ordered",
        ImagingOrderStatus.OnTable => "On the table",
        ImagingOrderStatus.ImagesReady => "Images ready",
        _ => "Scanned: no simulated images yet",
    };

    private static string Num(double x) => x.ToString("0.##", CultureInfo.CurrentCulture);
}
