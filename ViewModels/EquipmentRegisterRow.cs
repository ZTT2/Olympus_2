using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using Avalonia.Controls;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;

namespace Olympus_2.ViewModels;

/// <summary>
/// One unit of the Equipment Manager's unit register (EQM-01): the unit with its site, due state as a status word (S5) and its
/// open follow-ups. Immutable; the register builds new rows on each load.
/// </summary>
public sealed record EquipmentRegisterRow(Units Unit, int SiteId, string SiteName, DueItem? Due, int? OpenFollowUps)
{
    /// <summary>The Primary physicist filter's value for a unit without one.</summary>
    public const string NoPhysicist = "No primary physicist";

    public int UnitId => Unit.id ?? 0;

    /// <summary>Make and model ("Siemens Somatom").</summary>
    public string UnitText => Units.MakeModelLabel(Unit);

    /// <summary>The modality in its standard spelling.</summary>
    public string Modality => Modalities.Normalize(Unit.Modality) ?? string.Empty;

    public string? Serial => Unit.SerialNumber;

    public string? Room => Unit.Room;

    public string PrimaryPhysicist => string.IsNullOrWhiteSpace(Unit.Owner) ? NoPhysicist : Unit.Owner.Trim();

    /// <summary>The signed-in account's name when it covers for the unit's primary physicist today (Q16): the unit passes that name's filter too.</summary>
    public string? CoveredBy { get; init; }

    /// <summary>"Dana Reyes", or "Dana Reyes (you cover)" while the account covers for them.</summary>
    public string PhysicistText => CoveredBy is null ? PrimaryPhysicist : $"{PrimaryPhysicist} (you cover)";

    /// <summary>In service, Out of service or Retired.</summary>
    public string ServiceStatus => UnitServiceStatus.Normalize(Unit.ServiceStatus);

    public DateTime? LastTested => Unit.LastTested;

    public DateTime? NextDue => Due?.NextDue;

    public string LastTestedText => LastTested?.ToString("d", CultureInfo.CurrentCulture) ?? "-";

    public string NextDueText => Due?.NextDueDisplay ?? string.Empty;

    /// <summary>The status word (Overdue, Current, ...); null until the test intervals are read.</summary>
    public string? StatusWord => Due is null ? null : UnitStatusWord.Of(Unit, Due).Word;

    /// <summary>The status pill's tone (Ok, Warn, Bad or Neutral).</summary>
    public string StatusTone => Due is null ? UnitStatusWord.Tone.Neutral : UnitStatusWord.Of(Unit, Due).Tone;

    /// <summary>The unit's down mark while it waits for an answer (Q76).</summary>
    public UnitDownStatus? Down { get; init; }

    /// <summary>The exact due text for the pill's tooltip ("12 days overdue"), and the site's down mark.</summary>
    public string? StatusTip => Down is null ? Due?.StateText : Due is null ? Down.Mark.Text : Due.StateText + Environment.NewLine + Down.Mark.Text;

    /// <summary>The second pill of the Status column: "Reported down", "Reported back".</summary>
    public string? DownText => Down?.State switch { UnitDownState.ReportedDown => "Reported down", UnitDownState.ReportedBack => "Reported back", UnitDownState.StillOutOfService => "Needs an answer", _ => null };

    /// <summary>Overdue or never tested, in service and not retired.</summary>
    public bool IsOverdue => StatusWord is UnitStatusWord.Overdue or UnitStatusWord.NeverTested;

    public string FollowUpsText => OpenFollowUps is > 0 and var n ? n.ToString(CultureInfo.CurrentCulture) : string.Empty;

    /// <summary>The Status column sorts by urgency (Overdue first).</summary>
    public string StatusSortKey => UnitStatusWord.Rank(StatusWord).ToString("D2", CultureInfo.InvariantCulture);

    /// <summary>A date column sorts by the date itself.</summary>
    internal static string DateKey(DateTime? date) => date?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "9999";

    // ------------------------------------------------------------------ optional columns (EQM.01, EQM.02, EQM.08, EQM.13)

    private static string DayText(DateTime? date) => date?.ToString("d", CultureInfo.CurrentCulture) ?? string.Empty;

    public string? Department => Unit.Department;

    public string? SoftwareVersion => Unit.SoftwareVersion;

    public string InstalledText => DayText(Unit.InstallDate);

    /// <summary>The year the unit was installed (the Installed filter); null when not known.</summary>
    public int? InstalledYear => Unit.InstallDate?.Year;

    /// <summary>Linked or Not linked to a reference model (the Reference model column; unlinked units cannot be compared).</summary>
    public string ReferenceModelText => Unit.ReferenceModelID is null ? "Not linked" : "Linked";

    /// <summary>The interval that applies ("Every 12 months", "(this unit)" for its own); empty until the intervals are read.</summary>
    public string TestIntervalText => Due?.IntervalText ?? string.Empty;

    /// <summary>Days until the next test: negative when overdue; null when never tested, not scheduled or not read yet.</summary>
    public int? DaysUntilDue => Unit.IsInService ? Due?.DaysUntilDue : null;

    /// <summary>The Due in column: "12 days overdue", "Due in 30 days", "Now" for a unit never tested.</summary>
    public string DueInText => !Unit.IsInService || Due is null ? string.Empty
        : Due.State == DueState.NeverTested ? "Now"
        : DaysUntilDue is { } d ? d < 0 ? $"{(-d).Plural("day")} overdue" : d == 0 ? "Due today" : $"in {d.Plural("day")}"
        : string.Empty;

    /// <summary>The Due in column sorts by the number of days (most overdue first; never tested before everything).</summary>
    public string DueInSortKey => (!Unit.IsInService || Due is null ? 999_999
        : Due.State == DueState.NeverTested ? 0
        : DaysUntilDue is { } d ? 100_000 + d : 999_998).ToString("D6", CultureInfo.InvariantCulture);

    /// <summary>
    /// How deep the heat shading on Next due is (EQM.02): 0 none, 1 due within 30 days, 2 overdue up to 30 days, 3 up to 90 days,
    /// 4 longer or never tested. Units out of service or retired are never shaded.
    /// </summary>
    public int Heat => !Unit.IsInService || Due is null ? 0
        : Due.State == DueState.NeverTested ? 4
        : DaysUntilDue is not { } d ? 0
        : d < -90 ? 4 : d < -30 ? 3 : d < 0 ? 2 : d <= 30 ? 1 : 0;

    /// <summary>The unit's age in whole years from its install date (else its manufacture date); null when neither is known.</summary>
    public int? AgeYears => AgeOn(DateTime.Today);

    internal int? AgeOn(DateTime today)
    {
        if ((Unit.InstallDate ?? Unit.ManufactureDate) is not { } start || start > today) return null;
        var years = today.Year - start.Year;
        return start.Date.AddYears(years) > today.Date ? years - 1 : years;
    }

    public string AgeText => AgeYears is { } y ? y.Plural("year") : string.Empty;

    public string AgeSortKey => (AgeYears ?? 999).ToString("D3", CultureInfo.InvariantCulture);

    public string WarrantyText => DayText(Unit.WarrantyEndDate);

    public string ContractEndText => DayText(Unit.ServiceContractEndDate);

    /// <summary>Who services the unit (company, engineer).</summary>
    public string? ServiceContact => Unit.ServiceContact;

    /// <summary>The unit's tags and its site's (Q70).</summary>
    public string TagsText { get; set; } = string.Empty;

    /// <summary>The health system its site belongs to (Q31).</summary>
    public string HealthSystem { get; set; } = string.Empty;
}

/// <summary>A choice in a bulk action's menu ("Set primary physicist" → a name).</summary>
public sealed record RegisterChoice(string Label, IRelayCommand Command);

/// <summary>What the unit register asks of its page (the Equipment Manager): its dialogs, the hub hand-off and the unit actions.</summary>
public interface IEquipmentRegisterHost
{
    /// <summary>False for a read-only page (a trainee): nothing can be added, changed or deleted.</summary>
    bool CanEdit { get; }

    /// <summary>
    /// False for a supervised trainee, who has no Site Workspace: a row opens the unit's tests on the page instead (EQM-04).
    /// </summary>
    bool OpensInSiteWorkspace { get; }

    /// <summary>Opens the unit (or, with <paramref name="siteOnly"/>, its site) in the Site Workspace (a trainee: the unit's tests).</summary>
    void OpenInSiteWorkspace(EquipmentRegisterRow row, bool siteOnly);

    /// <summary>Add Unit at the site (null: the page says which site to choose).</summary>
    void AddUnit(int? siteId);

    void EditUnit(EquipmentRegisterRow row);

    void DuplicateUnit(EquipmentRegisterRow row);

    /// <summary>Retire Unit…; with <paramref name="addReplacement"/> "Add replacement unit now…" starts ticked (Replace Unit…, EQM.11).</summary>
    void RetireUnit(EquipmentRegisterRow row, bool addReplacement);

    /// <summary>Move to Site… (EQM.11): the unit and its history to another site and room.</summary>
    void MoveUnit(EquipmentRegisterRow row);

    /// <summary>Merge Duplicate Unit… (Q72), also where an earlier merge into the unit is undone.</summary>
    void MergeUnit(EquipmentRegisterRow row);

    /// <summary>Assign Sites to Group with these sites ticked (Q31).</summary>
    void AssignSites(IReadOnlyCollection<int> siteIds) { }

    /// <summary>Remind Me… (Q8) on a unit: the shared dialog.</summary>
    void RemindMe(EquipmentRegisterRow row);

    /// <summary>Contract Specifications… (B5.27) on a unit: the contract's promises, the acceptance comparison and the punch list.</summary>
    void ContractSpecs(EquipmentRegisterRow row) { }

    void ReturnToService(EquipmentRegisterRow row);

    void DeleteUnit(EquipmentRegisterRow row);

    void AddSite();

    Task ImportSitesAndUnits(Control? anchor);

    /// <summary>Import Past Results of many units from a spreadsheet (Q37).</summary>
    Task ImportPastResults(Control? anchor) => Task.CompletedTask;

    /// <summary>Import Provider Report: the units of the PDF report of the company that tested them before (Q38).</summary>
    void ImportProviderReport() { }

    /// <summary>The list of every import of past results.</summary>
    void ShowPastResultImports() { }

    Task ExportUnits(Control? anchor, IReadOnlyList<Units> units);

    /// <summary>Export Inventory (EQM.12): a client equipment inventory PDF of the units, a section per site.</summary>
    Task ExportInventory(Control? anchor, IReadOnlyList<EquipmentRegisterRow> rows);

    /// <summary>
    /// Runs one bulk change off the UI thread, says how many units changed (toast, with an Undo button when <paramref name="undo"/>
    /// is given and a unit changed, EQM.04, recorded in the undo journal) and reloads.
    /// </summary>
    void BulkChange(string title, string done, Func<int> change, Olympus_2.Services.BulkEdit<int>? undo);

    /// <summary>Compare Units (EQM.16): the units side by side with their latest tests.</summary>
    void CompareUnits(IReadOnlyList<EquipmentRegisterRow> rows);

    /// <summary>The Map view's tiles (EQM.17): the app's tile cache.</summary>
    Olympus_2.Services.Maps.IMapTileSource MapTiles { get; }

    /// <summary>The Map view's floor maps of a site (EQM.17): the Site Workspace's floor maps, view only.</summary>
    FloorMapsViewModel FloorMapsFor(int siteId, string siteName, IReadOnlyList<Olympus_2.Models.FloorMaps.MapUnit> units, Action<int> openUnit);

    void Reload();
}
