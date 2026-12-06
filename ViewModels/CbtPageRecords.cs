using Lucide.Avalonia;
using Olympus_2.Models.Cbt;

namespace Olympus_2.ViewModels;

/// <summary>A card of the CBT start page: one library, with its counts.</summary>
public sealed record CbtLibraryCard(string Library, string Lead, string Counts)
{
    public LucideIconKind IconKind => Library == CbtLibraries.Medical ? LucideIconKind.Stethoscope : LucideIconKind.Atom;
}

/// <summary>One search result: an item, where it is, and the page that shows it.</summary>
public sealed record CbtSearchResult(string Title, string Where, string KindLabel, LucideIconKind IconKind, string Library, int? SectionId);

/// <summary>One recently viewed page: a library's top page or a section.</summary>
public sealed record CbtRecentPage(string Title, string Where, string Library, int? SectionId, LucideIconKind IconKind);
