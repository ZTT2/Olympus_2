using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Models;

namespace Olympus_2.ViewModels;

/// <summary>The reference models of a tab's overview, filed like the tree: manufacturer, then product line.</summary>
public sealed partial class ResourceLibraryViewModel
{
    /// <summary>Said in the overview when the filters hide every reference model of the tab.</summary>
    public const string NoModelsMatch = "No reference models match the filters.";

    /// <summary>
    /// The overview's reference models that pass the filters: a section per manufacturer; in it a product line of two or more
    /// models under its own heading, its models without the line's name, and a lone model by its name without the make.
    /// </summary>
    private LibraryOverviewGroup? ModelOverview(ModalityResourcesViewModel tab, Func<object, string, int, int, LibraryOverviewEntry> entry)
    {
        const string heading = "Reference models";
        LibraryOverviewEntry EntryOf(ReferenceModel m, string name)
        {
            var total = ResourceArticleViewModel.CoreTotal(m);
            var e = entry(m, $"{(string.IsNullOrWhiteSpace(m.UnitType) ? m.Modality : m.UnitType)} · {m.FilledCount} of {total} filled",
                m.FilledCount, total);
            return name.Length > 0 ? e with { Title = name } : e;
        }

        static string Count(int n) => n.ToString(CultureInfo.CurrentCulture);

        var shown = tab.Models.Where(m => PassesModelFilter(tab, m) && PassesOverviewFilter(m)).ToList();
        if (shown.Count == 0 && HasOverviewFilter) return null;   // the filter box hides the group
        var sections = new List<LibraryOverviewSection>();
        foreach (var brand in shown.GroupBy(m => ProductLines.Manufacturer(m.Make), StringComparer.OrdinalIgnoreCase)
                     .OrderBy(g => g.Key == ProductLines.NoManufacturer).ThenBy(g => g.Key, StringComparer.CurrentCultureIgnoreCase))
        {
            var lines = brand.GroupBy(LineKeyOf)
                .Select(g => (Key: g.Key, Name: ProductLines.Spelling(g.Select(m => ProductLines.Of(m.Make, m.Model))),
                              Models: g.OrderBy(m => m.Model, StringComparer.CurrentCultureIgnoreCase).ToList()))
                .OrderBy(l => l.Name.Length == 0 ? l.Models[0].DisplayName : l.Name, StringComparer.CurrentCultureIgnoreCase)
                .Select(l => l.Models.Count > 1 && l.Key.Length > 0
                    ? new LibraryOverviewLine(l.Name, Count(l.Models.Count),
                        l.Models.Select(m => EntryOf(m, ProductLines.ShortName(m.Make, m.Model, l.Name))).ToList())
                    : new LibraryOverviewLine(string.Empty, string.Empty,
                        l.Models.Select(m => EntryOf(m, ProductLines.WithoutMake(m.Make, m.Model))).ToList()))
                .ToList();
            sections.Add(new LibraryOverviewSection(brand.Key, Count(brand.Count()), lines.SelectMany(l => l.Entries).ToList())
            {
                Lines = lines, Fold = FoldFor(tab.Name, heading, brand.Key)
            });
        }

        return new LibraryOverviewGroup(heading, shown.Count, sections.SelectMany(s => s.Entries).ToList())
        {
            CountText = shown.Count == tab.Models.Count ? Count(shown.Count) : $"{shown.Count} of {tab.Models.Count}",
            Sections = sections,
            EmptyText = shown.Count == 0 ? NoModelsMatch : string.Empty,
            Fold = FoldFor(tab.Name, heading)
        };
    }
}
