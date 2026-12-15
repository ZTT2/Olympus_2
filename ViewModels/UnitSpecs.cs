using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;

namespace Olympus_2.ViewModels;

/// <summary>A titled group of label/value lines (Unit details: "This unit", then the reference model's Generator, X-ray tube…).</summary>
public sealed record WorkspaceSpecSection(string Title, IReadOnlyList<WorkspaceFact> Facts, string? Note = null)
{
    public bool HasNote => !string.IsNullOrWhiteSpace(Note);

    /// <summary>How many of the section's values are set, e.g. "3 of 5 set" (the Site Workspace's Reference Model section cards).</summary>
    public string FilledText => $"{Facts.Count(f => !f.IsEmpty)} of {Facts.Count} set";
}

/// <summary>
/// What a unit is, in one place (Zack, 2026-12-06: "the purpose of the reference model is to avoid having to keep adding the same
/// info for units of the same make/model"): the unit's own facts, then every value its reference model holds, by section, so the
/// kV settings, focal spots and the rest show on the unit without opening the Resources page.
/// </summary>
public static class UnitSpecs
{
    /// <summary>
    /// The unit's own facts (its record in the Units table and its due state: from <paramref name="due"/>, or else the texts a page
    /// has already worked out). With <paramref name="siteUnits"/>, a retired unit adds its retirement and the unit that replaced it,
    /// and a replacement the unit it replaces.
    /// </summary>
    public static WorkspaceSpecSection UnitSection(Units unit, DueItem? due, string? nextDueText = null, string? intervalText = null,
        IReadOnlyCollection<Units>? siteUnits = null) => new("This unit", UnitFacts(unit, due, nextDueText, intervalText)
        .Concat(RetirementFacts(unit, siteUnits ?? Array.Empty<Units>())).ToList());

    /// <summary>Retired (date and reason), Replaced by, Replaces: only those that apply.</summary>
    internal static IEnumerable<WorkspaceFact> RetirementFacts(Units unit, IReadOnlyCollection<Units> siteUnits)
    {
        if (unit.IsRetired)
        {
            var when = unit.RetiredDate?.ToIsoDay();
            var text = string.Join(" · ", new[] { when, unit.RetiredReason }.Where(t => !string.IsNullOrWhiteSpace(t)));
            yield return new WorkspaceFact("Retired", text.Length > 0 ? text : "Yes");
            if (unit.ReplacedByUnitID is { } by && siteUnits.FirstOrDefault(u => u.id == by) is { } successor)
                yield return new WorkspaceFact("Replaced by", Units.LabelWithSerial(successor));
        }

        if (unit.id is { } id)
            foreach (var old in siteUnits.Where(u => u.ReplacedByUnitID == id && u.IsRetired))
                yield return new WorkspaceFact("Replaces", Units.LabelWithSerial(old));
    }

    private static WorkspaceFact[] UnitFacts(Units unit, DueItem? due, string? nextDueText, string? intervalText) => new[]
    {
        new WorkspaceFact("Make and model", Units.MakeModelLabel(unit)),
        new WorkspaceFact("Serial number", unit.SerialNumber),
        new WorkspaceFact("Service status", UnitServiceStatus.Normalize(unit.ServiceStatus), !unit.IsInService),
        new WorkspaceFact("Room", unit.Room),
        new WorkspaceFact("Location", unit.Location),
        new WorkspaceFact("Department", unit.Department),
        new WorkspaceFact("Local ID", unit.LocalID),
        new WorkspaceFact("Model number", unit.ModelNumber),
        new WorkspaceFact("Software version", unit.SoftwareVersion),
        new WorkspaceFact("Detector serial", unit.DetectorSerial),
        new WorkspaceFact("X-ray tube serial", unit.TubeSerial),
        new WorkspaceFact("Features", ClientAccess.IsClient(GlobalConfig.currentUser) ? null : UnitFeatures.Text(unit.Features, unit.Modality)),   // Q11, staff only
        new WorkspaceFact("Primary physicist", unit.Owner),
        new WorkspaceFact("Last tested", unit.LastTested?.ToIsoDay()),
        new WorkspaceFact("Next due", due is null ? nextDueText : due.NextDue?.ToIsoDay(), due?.IsOverdue == true),
        new WorkspaceFact("Test interval", due is null ? intervalText : due.IntervalText),
        new WorkspaceFact("Manufactured", unit.ManufactureDate?.ToIsoDay()),
        new WorkspaceFact("Installed", unit.InstallDate?.ToIsoDay()),
        new WorkspaceFact("Acceptance test", unit.AcceptanceTestDate?.ToIsoDay()),
        new WorkspaceFact("Service contact", unit.ServiceContact),
        new WorkspaceFact("Service contract", unit.ServiceContract)
    };

    /// <summary>
    /// The reference model's values, one section per field section of its list (Generator, X-ray tube, Detector…): every field
    /// that has a value, and the Core fields that have none ("Not set", so the gap is visible). <paramref name="linkName"/> names
    /// the record a link field's stored Uid points at (a detector, a transducer); it may read the database.
    /// </summary>
    public static IReadOnlyList<WorkspaceSpecSection> ModelSections(ReferenceModel model, Func<ReferenceField, string, string?> linkName)
    {
        var fields = ReferenceModelSchema.FieldsFor(model.Modality, model.UnitType);
        var sections = fields
            .Where(f => f.IsCore || !string.IsNullOrWhiteSpace(model[f.Key]))
            .GroupBy(f => f.Section)
            .Select(g => new WorkspaceSpecSection(g.Key, g.Select(f => new WorkspaceFact(f.Label, Format(f, model[f.Key], linkName))).ToList()))
            .ToList();
        if (!string.IsNullOrWhiteSpace(model.Notes))
            sections.Add(new WorkspaceSpecSection("Model notes", new[] { new WorkspaceFact("Notes", model.Notes) }));
        return sections;
    }

    /// <summary>"4 of 9 core fields filled" (or "No core fields" for a list with none).</summary>
    public static string Completeness(ReferenceModel model)
    {
        var core = ReferenceModelSchema.FieldsFor(model.Modality, model.UnitType).Count(f => f.IsCore);
        return core == 0 ? "No core fields" : $"{model.FilledCount} of {core} core fields filled";
    }

    /// <summary>A stored value as read: list items joined by commas, the unit after numbers and lists, link Uids as names.</summary>
    public static string? Format(ReferenceField field, string? raw, Func<ReferenceField, string, string?> linkName)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        string text;
        switch (field.Kind)
        {
            case ReferenceFieldKind.List:
                text = string.Join(", ", ReferenceModelSchema.SplitList(raw, field.NumericItems));
                break;
            case ReferenceFieldKind.Link:
                text = string.Join(", ", ReferenceModelSchema.SplitList(raw).Select(uid => linkName(field, uid) ?? uid));
                return text;
            default:
                text = raw.Trim();
                break;
        }

        return field.Unit is { } unit && field.Kind is ReferenceFieldKind.Number or ReferenceFieldKind.List or ReferenceFieldKind.Text
            ? $"{text} {unit}"
            : text;
    }

    /// <summary>The name of the record a link field's Uid points at: a component catalogue entry, or a hybrid's reference model.</summary>
    public static string? DatabaseLinkName(ReferenceField field, string uid)
    {
        try
        {
            if (field.LinkTarget == ReferenceLinkTarget.Hybrid)
                return ReferenceDataManager.GetReferenceModels().FirstOrDefault(m => string.Equals(m.Uid, uid, StringComparison.Ordinal))?.DisplayName;
            return ReferenceComponentLinks.NameOf(field.LinkTarget, uid);
        }
        catch (Microsoft.Data.Sqlite.SqliteException e)
        {
            Services.LogService.Warn($"Could not name the linked record {uid}", e);
            return null;
        }
    }
}
