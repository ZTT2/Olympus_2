using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models.Compliance;

namespace Olympus_2.ViewModels.Compliance;

/// <summary>State forms (Q50): the saved maps of a state's PDF form, and the panel that maps a form (administrators) and fills one from a test (staff). No form is shipped; the list says so until one is added.</summary>
public sealed class FormsTabViewModel : ComplianceTabViewModel
{
    private StateFormPanelViewModel? _panel;
    private Dictionary<string, StateFormMap> _byName = [];

    public FormsTabViewModel() : base("State forms")
    {
    }

    public override string Lead => "Fill a state's PDF form from a test. An administrator opens the form once and chooses what each field takes. Then anyone on the staff picks the form and a test, checks the preview and saves the filled PDF. " +
                                   "Olympus never sends a form. A form made from a test that is not signed says so.";

    public override string EmptyText => "No state form is set up. Olympus ships none: an administrator opens the state's fillable PDF below and maps its fields.";

    public override bool CanAdd => false;

    public override StateFormPanelViewModel? FormPanel => _panel ??= new StateFormPanelViewModel(Reload);

    protected override IEnumerable<ComplianceRow> Read()
    {
        FormPanel!.SetSites(SiteNames(null, Sites));
        foreach (var map in StateFormMaps.All())
            yield return new ComplianceRow(map.Id, map.Name, $"{(string.IsNullOrWhiteSpace(map.State) ? "No state named" : map.State)}, {map.Fields.Count} field{(map.Fields.Count == 1 ? "" : "s")} mapped",
                map.IsEmpty ? "Not mapped yet" : "Ready", map.IsEmpty ? "Warn" : "Ok", NoEdit: true, NoDelete: GlobalConfig.currentUser is not { IsAdministrator: true });
    }

    protected override void Add() => throw new InvalidOperationException("Open a form below to add one.");

    protected override void Change(ComplianceRow row) => throw new InvalidOperationException("Open the form again to map it again.");

    protected override string? DeleteQuestion(ComplianceRow row) => $"Delete the map \"{row.Title}\"? The form file stays on this computer.";

    protected override void Remove(ComplianceRow row) => StateFormMaps.Delete(row.Id);

    protected override void Fill(ComplianceRow row) => throw new InvalidOperationException("Open the form again to map it again.");
}
