using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models.RadiationSafety;

namespace Olympus_2.ViewModels.Compliance;

/// <summary>
/// The practice's suggested wipe-test action levels (B3.16), under the NM Surveys list: one line per nuclide. Everyone on the staff reads them; an
/// administrator adds, changes and takes them off. A survey with no action level typed takes the nuclide's level from here.
/// </summary>
public sealed class NmActionLevelsTabViewModel : ComplianceTabViewModel
{
    public NmActionLevelsTabViewModel() : base("Suggested Wipe Action Levels")
    {
        Fields.Add(new ComplianceField("Nuclide", hint: "For example Tc-99m, as the radionuclide table names it."));
        Fields.Add(new ComplianceField("Restricted area (dpm/100 cm²)"));
        Fields.Add(new ComplianceField("Unrestricted area (dpm/100 cm²)"));
        foreach (var field in Fields) field.Clear();
    }

    public override string Lead => NmActionLevels.Note + " A wipe test with no action level typed takes its nuclide's level from this list.";

    public override string EmptyText => "No suggested levels. An administrator adds the licence's levels per nuclide below.";

    public override string? FormRefusal => GlobalConfig.currentUser?.IsAdministrator == true ? null : "Only an administrator changes the suggested levels.";

    protected override IEnumerable<ComplianceRow> Read() =>
        NmActionLevels.Current().Select((l, i) => new ComplianceRow(i + 1, l.Nuclide,
            $"{SafetyChoices.Show(l.Restricted, "#,0")} restricted, {SafetyChoices.Show(l.Unrestricted, "#,0")} unrestricted (dpm/100 cm²)", "Suggested", "Info",
            NoEdit: FormRefusal is not null, NoDelete: FormRefusal is not null));

    private void Save() => NmActionLevels.Set(new NmActionLevel(Text("Nuclide"),
        SafetyChoices.Number(Text("Restricted area (dpm/100 cm²)"), "The restricted-area level") ?? 0,
        SafetyChoices.Number(Text("Unrestricted area (dpm/100 cm²)"), "The unrestricted-area level") ?? 0));

    protected override void Add() => Save();

    protected override void Change(ComplianceRow row)
    {
        if (!string.Equals(row.Title, Text("Nuclide"), StringComparison.OrdinalIgnoreCase)) NmActionLevels.Remove(row.Title);
        Save();
    }

    protected override void Remove(ComplianceRow row) => NmActionLevels.Remove(row.Title);

    protected override void Fill(ComplianceRow row)
    {
        var level = NmActionLevels.Current().First(l => l.Nuclide == row.Title);
        Field("Nuclide").Text = level.Nuclide;
        Field("Restricted area (dpm/100 cm²)").Text = SafetyChoices.Show(level.Restricted, "0");
        Field("Unrestricted area (dpm/100 cm²)").Text = SafetyChoices.Show(level.Unrestricted, "0");
    }
}
