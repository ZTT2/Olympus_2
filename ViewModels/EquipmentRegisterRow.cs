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

    /// <summary>The exact due text for the pill's tooltip ("12 days overdue").</summary>
    public string? StatusTip => Due?.StateText;

    /// <summary>Overdue or never tested, in service and not retired.</summary>
    public bool IsOverdue => StatusWord is UnitStatusWord.Overdue or UnitStatusWord.NeverTested;

    public string FollowUpsText => OpenFollowUps is > 0 and var n ? n.ToString(CultureInfo.CurrentCulture) : string.Empty;

    /// <summary>The Status column sorts by urgency (Overdue first).</summary>
    public string StatusSortKey => UnitStatusWord.Rank(StatusWord).ToString("D2", CultureInfo.InvariantCulture);

    /// <summary>A date column sorts by the date itself.</summary>
    internal static string DateKey(DateTime? date) => date?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "9999";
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

    void RetireUnit(EquipmentRegisterRow row);

    void ReturnToService(EquipmentRegisterRow row);

    void DeleteUnit(EquipmentRegisterRow row);

    void AddSite();

    Task ImportSitesAndUnits(Control? anchor);

    Task ExportUnits(Control? anchor, IReadOnlyList<Units> units);

    /// <summary>Runs one bulk change off the UI thread, says how many units changed (toast) and reloads.</summary>
    void BulkChange(string title, string done, Func<int> change);

    void Reload();
}
