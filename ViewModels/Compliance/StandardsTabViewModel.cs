using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Models;
using Olympus_2.Models.Compliance;

namespace Olympus_2.ViewModels.Compliance;

/// <summary>Standard revisions (Q95): mark a cited standard as revised; the suites, limits, report blocks, QC procedures and CBT texts that cite it are flagged for review. Nothing is changed for you.</summary>
public sealed class StandardsTabViewModel : ComplianceTabViewModel
{
    private Dictionary<string, ResourceItem> _documents = new(StringComparer.CurrentCultureIgnoreCase);

    public StandardsTabViewModel() : base("Standards")
    {
        Fields.Add(new ComplianceField("Document", FieldKind.Choice) { EmptyChoices = "No document to choose yet. Add one under Resources first." });
        Fields.Add(new ComplianceField("Revision", hint: "For example \"2026 edition\"."));
        Fields.Add(new ComplianceField("Note"));
        foreach (var field in Fields) field.Clear();
    }

    public override string Lead => "When a standard is revised, mark it here. Every test, limit, report block, QC procedure and CBT text that cites it is listed for review. " +
                                   "Olympus never changes a limit or a signed record: you review each place and mark it.";

    public override string EmptyText => "No revisions marked. Choose a document below and the revision. Documents come from Resources.";

    protected override IEnumerable<ComplianceRow> Read()
    {
        var all = ReferenceDataManager.GetResources();
        _documents = new Dictionary<string, ResourceItem>(StringComparer.CurrentCultureIgnoreCase);
        foreach (var d in all.Where(d => d.Id is not null && !string.IsNullOrWhiteSpace(d.Title))) _documents[_documents.ContainsKey(d.Title!) ? $"{d.Title} ({d.Id})" : d.Title!] = d;
        Field("Document").Choices = _documents.Keys.OrderBy(k => k, StringComparer.CurrentCultureIgnoreCase).ToList();
        foreach (var s in StandardRevisions.Suggestions(all))
            yield return new ComplianceRow(-s.ResourceId, s.Title, $"Replaced by {s.ReplacedBy}. It is cited in {s.Uses} place{(s.Uses == 1 ? "" : "s")}.", "Mark it revised", "Info", NoEdit: true, NoDelete: true);
        foreach (var v in StandardRevisions.All())
        {
            var id = v.Id;
            yield return new ComplianceRow(id, $"{v.Title}, {v.Revision}", $"Marked {v.MarkedDate:d MMM yyyy}" + (string.IsNullOrWhiteSpace(v.MarkedBy) ? "" : $" by {v.MarkedBy}") + (string.IsNullOrWhiteSpace(v.Note) ? "" : $". {v.Note}"),
                v.IsDone ? "All reviewed" : $"{v.Open} of {v.Total} to review", v.IsDone ? "Ok" : "Warn", NoEdit: true);
            foreach (var item in StandardRevisions.Items(id))
            {
                var itemId = item.Id;
                IReadOnlyList<ComplianceAction> actions = item.IsOpen
                    ? [Act("Changed", () => StandardRevisions.SetState(itemId, StandardRevisions.Reviewed, null)), Act("No Change", () => StandardRevisions.SetState(itemId, StandardRevisions.NoChange, null))]
                    : [Act("Reopen", () => StandardRevisions.SetState(itemId, StandardRevisions.Open, null))];
                yield return new ComplianceRow(-1000000 - itemId, item.OwnerLabel, $"{item.KindText}" + (item.PageText.Length > 0 ? $", {item.PageText}" : ""), item.StateText, item.IsOpen ? "Warn" : "Ok", true, actions, true, true);
            }
        }
    }

    protected override void Add()
    {
        var document = _documents.TryGetValue(Text("Document"), out var d) ? d : throw new ArgumentException("Choose the document.");
        StandardRevisions.Mark(document, Text("Revision"), Text("Note"));
    }

    protected override void Change(ComplianceRow row) => throw new InvalidOperationException("Mark the place as reviewed instead.");

    protected override void Remove(ComplianceRow row) => StandardRevisions.Delete(row.Id);

    protected override void Fill(ComplianceRow row) => throw new InvalidOperationException("Mark the place as reviewed instead.");
}
