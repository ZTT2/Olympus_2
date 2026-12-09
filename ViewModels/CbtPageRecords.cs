using Lucide.Avalonia;
using Olympus_2.Models.Cbt;

namespace Olympus_2.ViewModels;

/// <summary>A card of the CBT start page: one library, with its counts.</summary>
public sealed record CbtLibraryCard(string Library, string Lead, string Counts)
{
    public LucideIconKind IconKind => Library == CbtLibraries.Medical ? LucideIconKind.Stethoscope : LucideIconKind.Atom;

    /// <summary>The signed-in account's content blocks marked Done in the library (CBT-09), of <see cref="ProgressTotal"/>.</summary>
    public int ProgressDone { get; init; }

    public int ProgressTotal { get; init; }

    public bool HasProgress => ProgressTotal > 0;

    /// <summary>"8 of 12 done".</summary>
    public string ProgressText => string.Create(System.Globalization.CultureInfo.CurrentCulture, $"{ProgressDone} of {ProgressTotal} done");

    public double ProgressPercent => ProgressTotal == 0 ? 0 : 100.0 * ProgressDone / ProgressTotal;
}

/// <summary>One search result: an item, where it is, and the page that shows it.</summary>
public sealed record CbtSearchResult(string Title, string Where, string KindLabel, LucideIconKind IconKind, string Library, int? SectionId);

/// <summary>One recently viewed page: a library's top page or a section.</summary>
public sealed record CbtRecentPage(string Title, string Where, string Library, int? SectionId, LucideIconKind IconKind);
