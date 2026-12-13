using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Olympus_2.Models.Testing.Suites;

/// <summary>What installing a starter pack did.</summary>
/// <param name="SuiteName">The suite the draft belongs to; null for the test library.</param>
/// <param name="VersionId">The draft suite version written; null for the test library.</param>
/// <param name="Added">Tests added.</param>
/// <param name="Skipped">Requirements left out because a test already covers them (or a library entry has the name).</param>
/// <param name="CreatedSuite">True when the modality had no test suite and one was created.</param>
public sealed record StarterPackResult(string? SuiteName, int? VersionId, int Added, int Skipped, bool CreatedSuite)
{
    /// <summary>"Added 12 tests to the CT draft (3 already covered)." and the like.</summary>
    public string Message =>
        (SuiteName is null ? $"Added {Added.Plural("test")} to the test library" : $"Added {Added.Plural("test")} to the draft of {SuiteName}")
        + (Skipped > 0 ? $" ({Skipped} already there)." : ".") + (CreatedSuite ? " The test suite was created for this modality." : string.Empty)
        + " Review every test before publishing.";
}

/// <summary>
/// Starter packs from published reports (SUI.19): ready suite tests made from a requirement set of the built-in dataset, with the name,
/// group, frequency, tolerance and source filled in and each test mapped to its requirement (SUI.04). A pack never publishes: it goes into
/// the modality suite's draft (made when there is none) or into the test library, and an administrator reviews it, then publishes through
/// the Publish sheet, where second-admin approval (SUI.13) applies as for any draft.
/// </summary>
public static class StarterPacks
{
    /// <summary>The tests of a pack, one per requirement of the set, in dataset order, with ids unique among themselves.</summary>
    public static IReadOnlyList<SuiteTest> BuildTests(RequirementDataset dataset, RequirementSet set)
    {
        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        return dataset.In(set.Id).Select(r => BuildTest(dataset, r, ids)).ToList();
    }

    /// <summary>
    /// The suite test of one requirement. The shape follows the requirement's kind: a measured value with a maximum, a minimum or both; a
    /// deviation within ± the tolerance; a percent difference from a reference within ± the tolerance; a one-item checklist; or an
    /// informational test. <paramref name="takenIds"/> holds the ids already used; the new id is added to it.
    /// </summary>
    public static SuiteTest BuildTest(RequirementDataset dataset, AccreditationRequirement r, ISet<string> takenIds)
    {
        var test = new SuiteTest
        {
            Id = UniqueId(IdFrom(r.Name), takenIds),
            Name = r.Name.Length > 200 ? r.Name[..200] : r.Name,
            Section = r.Group,
            Reference = dataset.Citation(r),
            Criteria = r.Tolerance,
            ResultUnit = r.Unit,
            Decimals = 2,
            Requirements = [r.Id],
            Walkthrough = new TestWalkthrough
            {
                Purpose = $"Frequency: {r.Frequency}. Tolerance: {r.Tolerance}. Starter pack test: check the procedure, inputs and limits against the source before publishing.",
                Steps = { WalkthroughStep.From($"Do the test as {dataset.Citation(r)} describes, then enter the result.") }
            }
        };
        var unit = r.Unit;
        switch (r.Kind)
        {
            case RequirementKinds.Max:
            case RequirementKinds.Min:
            case RequirementKinds.Range:
                test.Inputs.Add(new SuiteInput { Id = "x", Label = "Measured value", Unit = unit });
                test.Formula = "{x}";
                test.Limits = new SuiteLimits { Min = r.Kind == RequirementKinds.Max ? null : Num(r.Min), Max = r.Kind == RequirementKinds.Min ? null : Num(r.Max) };
                break;
            case RequirementKinds.Absolute:
                test.Inputs.Add(new SuiteInput { Id = "x", Label = "Deviation from target", Unit = unit });
                test.Formula = "{x}";
                test.Limits = new SuiteLimits { Min = Num(-r.Max), Max = Num(r.Max) };
                break;
            case RequirementKinds.Percent:
                test.Inputs.Add(new SuiteInput { Id = "x", Label = "Measured value" });
                test.Inputs.Add(new SuiteInput { Id = "reference", Label = "Reference or baseline value" });
                test.Formula = "percenterror({x}, {reference})";
                test.ResultUnit = "%";
                test.Limits = new SuiteLimits { Min = Num(-r.Max), Max = Num(r.Max) };
                break;
            case RequirementKinds.Check:
                test.Kind = SuiteTest.Checklist;
                test.Inputs.Add(new SuiteInput { Id = "item1", Label = r.Tolerance.Length > 200 ? r.Tolerance[..200] : r.Tolerance });
                test.ResultUnit = null;
                break;
            default:
                test.Kind = SuiteTest.Informational;
                test.Inputs.Add(new SuiteInput { Id = "x", Label = "Measured value", Unit = unit, Readings = "n" });
                test.Formula = "{x.average}";
                break;
        }
        return test;
    }

    /// <summary>
    /// Adds the pack's tests to <paramref name="definition"/> (in place), leaving out a requirement that a test already covers; new ids do not
    /// clash with the definition's. Returns (added, skipped).
    /// </summary>
    public static (int Added, int Skipped) AddTo(SuiteDefinition definition, RequirementDataset dataset, RequirementSet set)
    {
        var taken = new HashSet<string>(definition.Tests.Select(t => t.Id), StringComparer.OrdinalIgnoreCase);
        foreach (var t in definition.Tests)
            if (t.PreviousIds is { } previous) taken.UnionWith(previous);
        int added = 0, skipped = 0;
        foreach (var r in dataset.In(set.Id))
        {
            if (definition.Tests.Any(t => SuiteCoverage.Maps(t, r.Id))) { skipped++; continue; }
            definition.Tests.Add(BuildTest(dataset, r, taken));
            added++;
        }
        return (added, skipped);
    }

    /// <summary>
    /// Writes the pack into the draft of its modality's test suite (administrators only): the suite is created when the modality has none, and
    /// the draft is made from the newest published version when the suite has no draft. Refused for a set with no Olympus modality.
    /// The caller flushes an open editor of that draft first and reloads it after.
    /// </summary>
    public static StarterPackResult InstallAsDraft(RequirementDataset dataset, string setId)
    {
        ClientAccess.EnsureAdministrator("Only an administrator can install a starter pack.");
        var set = dataset.Set(setId) ?? throw new SuiteLifecycleException("That requirement set does not exist.");
        if (set.Modality is null) throw new SuiteLifecycleException("Olympus has no modality for this set: add it to the test library instead.");
        var created = false;
        var suite = SuiteManager.GetSuiteByModality(set.Modality);
        if (suite is null)
        {
            suite = SuiteManager.CreateSuite(set.Modality, set.Modality, $"Started from the starter pack {set.Name}.");
            created = true;
        }
        var draft = SuiteManager.GetDraft(suite.Id) ?? SuiteManager.CreateDraft(suite.Id, SuiteManager.GetLatestPublished(suite.Id)?.Id);
        var definition = SuiteDefinition.FromJson(draft.Definition);
        var (added, skipped) = AddTo(definition, dataset, set);
        if (added > 0) SuiteManager.SaveDraft(draft.Id, definition);
        return new StarterPackResult(suite.Name, draft.Id, added, skipped, created);
    }

    /// <summary>
    /// Saves the pack's tests in the test library (administrators only), named "Set name: test name", for the set's modality (or any modality);
    /// a name the library already has is left out.
    /// </summary>
    public static StarterPackResult InstallInLibrary(RequirementDataset dataset, string setId)
    {
        ClientAccess.EnsureAdministrator("Only an administrator can install a starter pack.");
        var set = dataset.Set(setId) ?? throw new SuiteLifecycleException("That requirement set does not exist.");
        var names = new HashSet<string>(TestLibrary.List().Select(e => e.Name), StringComparer.CurrentCultureIgnoreCase);
        int added = 0, skipped = 0;
        foreach (var test in BuildTests(dataset, set))
        {
            var name = $"{set.Name}: {test.Name}";
            if (!names.Add(name)) { skipped++; continue; }
            TestLibrary.Save(name, set.Modality, test);
            added++;
        }
        return new StarterPackResult(null, null, added, skipped, false);
    }

    /// <summary>A lowerCamelCase test id from a name (letters and digits, a letter first, at most 40 characters).</summary>
    public static string IdFrom(string name)
    {
        var words = System.Text.RegularExpressions.Regex.Matches(name, "[A-Za-z0-9]+").Select(m => m.Value).ToList();
        if (words.Count == 0) return "test";
        var id = words[0].ToLowerInvariant() + string.Concat(words.Skip(1).Select(w => char.ToUpperInvariant(w[0]) + w[1..].ToLowerInvariant()));
        if (!char.IsAsciiLetter(id[0])) id = "t" + id;
        return id.Length > 40 ? id[..40] : id;
    }

    private static string UniqueId(string id, ISet<string> taken)
    {
        var candidate = id;
        for (var n = 2; !taken.Add(candidate); n++)
        {
            var suffix = n.ToString(CultureInfo.InvariantCulture);
            candidate = (id.Length + suffix.Length > 40 ? id[..(40 - suffix.Length)] : id) + suffix;
        }
        return candidate;
    }

    private static string? Num(double? value) => value?.ToString("0.########", CultureInfo.InvariantCulture);
}
