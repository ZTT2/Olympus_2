using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Olympus_2.Services;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Compliance;

namespace Olympus_2.ViewModels.Compliance;

/// <summary>Lead aprons, thyroid shields and gloves (Q42): each item with its yearly checks; a reject goes on the reject list.</summary>
public sealed class ApronsTabViewModel : ComplianceTabViewModel
{
    private readonly Func<DateTime> _today;
    private Dictionary<string, int> _sites = [];
    private readonly Dictionary<int, ApronItem> _items = [];

    public ApronsTabViewModel(Func<DateTime>? today = null) : base("Lead aprons")
    {
        _today = today ?? (() => DateTime.Today);
        Fields.Add(new ComplianceField("Site", FieldKind.Choice) { StartsEmpty = true });
        Fields.Add(new ComplianceField("Kind", FieldKind.Choice, LeadApron.Kinds.Select(k => k.Text).ToList()));
        Fields.Add(new ComplianceField("Item code", hint: "The number on the item."));
        Fields.Add(new ComplianceField("Description"));
        Fields.Add(new ComplianceField("Location"));
        Fields.Add(new ComplianceField("In service since", FieldKind.Date));
        Fields.Add(new ComplianceField("Notes"));
        foreach (var field in Fields) field.Clear();
        PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(Editing) && Editing is null) _defects?.SetItem(null, null);
        };
    }

    private ApronDefectPanelViewModel? _defects;

    /// <summary>The defect measurement under the item being changed (B5.30; physicists and administrators only).</summary>
    public override ApronDefectPanelViewModel? DefectPanel => HomeViewModel.CanOpenPhysicistApplications ? _defects ??= new ApronDefectPanelViewModel(_today, Reload) : null;

    public override string Lead => "Aprons, thyroid shields and gloves by site, with a visual and a fluoroscopic check each year. " +
                                   "A rejected item stays on the reject list until a later check passes or you retire it. Photos go on a check.";

    public override string EmptyText => "No lead items yet. Add the first apron below: choose the site and give it a code.";

    protected override IEnumerable<ComplianceRow> Read()
    {
        _sites = SiteNames(null, Sites);
        Field("Site").Choices = _sites.Keys.ToList();
        if (string.IsNullOrEmpty(Field("Site").Text) && _sites.Count == 1) Field("Site").Text = _sites.Keys.First();
        _items.Clear();
        var today = _today();
        foreach (var (name, siteId) in _sites)
            foreach (var line in LeadApron.ForSite(siteId, today))
            {
                _items[line.Item.Id] = line.Item;
                var tone = line.State switch { ApronState.Rejected => "Bad", ApronState.Due or ApronState.NeverChecked => "Warn", ApronState.Current => "Ok", _ => "Neutral" };
                var id = line.Item.Id;
                IReadOnlyList<ComplianceAction> actions = line.State == ApronState.Retired ? [] :
                [
                    Act("Visual Pass", () => LeadApron.AddCheck(id, LeadApron.Visual, LeadApron.Pass, today, null, GlobalConfig.currentUser?.DisplayName)),
                    Act("Fluoro Pass", () => LeadApron.AddCheck(id, LeadApron.Fluoroscopic, LeadApron.Pass, today, null, GlobalConfig.currentUser?.DisplayName)),
                    Act("Reject", () => LeadApron.AddCheck(id, LeadApron.Visual, LeadApron.Reject, today, "Rejected", GlobalConfig.currentUser?.DisplayName)),
                ];
                yield return new ComplianceRow(id, $"{line.Item.ItemCode}, {line.Item.KindText}", $"{name}" + (string.IsNullOrWhiteSpace(line.Item.Location) ? "" : $", {line.Item.Location}"),
                    line.StateText, tone, Actions: actions);
            }
    }

    protected override string Summarise(IReadOnlyList<ComplianceRow> rows) =>
        rows.Count == 0 ? "" : $"{rows.Count(r => r.Tone == "Bad")} on the reject list, {rows.Count(r => r.Tone == "Warn")} due";

    private int SiteId() => _sites.TryGetValue(Text("Site"), out var id) ? id : throw new ArgumentException("Choose the site.");

    private string KindKey() => LeadApron.Kinds.FirstOrDefault(k => k.Text == Text("Kind")).Key ?? "Apron";

    protected override void Add() => LeadApron.SaveItem(0, SiteId(), KindKey(), Text("Item code"), Text("Description"), Text("Location"), Date("In service since"), Text("Notes"));

    protected override void Change(ComplianceRow row) => LeadApron.SaveItem(row.Id, SiteId(), KindKey(), Text("Item code"), Text("Description"), Text("Location"), Date("In service since"), Text("Notes"));

    protected override void Remove(ComplianceRow row) => LeadApron.DeleteItem(row.Id);

    protected override void Fill(ComplianceRow row)
    {
        var i = _items[row.Id];
        Field("Site").Text = _sites.FirstOrDefault(s => s.Value == i.SiteId).Key;
        Field("Kind").Text = i.KindText;
        Field("Item code").Text = i.ItemCode;
        Field("Description").Text = i.Description;
        Field("Location").Text = i.Location;
        Field("In service since").Date = i.InService;
        Field("Notes").Text = i.Notes;
        DefectPanel?.SetItem(i.Id, $"{i.ItemCode}, {i.KindText}");
        _ = Photos!.ShowAsync(LeadApron.ChecksOf(i.Id).OrderByDescending(c => c.Date).ThenByDescending(c => c.Id).FirstOrDefault()?.Id);
    }

    /// <summary>Photos go on the item's newest check (Q42); an item with no check has nowhere to put one yet.</summary>
    public override RecordAttachmentListViewModel? Photos { get; } = new(LeadApron.CheckTable, () => HomeViewModel.CanOpenPhysicistApplications);

    public override string? ExportText => "Reject List as PDF";

    protected override async Task<string?> ExportAsync(Avalonia.Controls.Control? anchor)
    {
        var day = _today();
        var sites = SiteNames(null, Sites);
        var lines = await Task.Run(() => RejectListSheet.Lines(sites, day));
        return await ExportService.SaveAsync(anchor, "Save the reject list", RejectListSheet.FileName(day), ExportService.PdfFile,
            () => Task.Run(() => RejectListSheet.GeneratePdf(lines, day, PracticeBrandManager.LoadLetterhead())));
    }
}
