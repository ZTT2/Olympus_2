using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services;

namespace Olympus_2.ViewModels.Compliance;

/// <summary>
/// The Radiation Safety tab of the Compliance page (B3 G4): one tab that holds the six radiation and MR safety records as parts, so the page keeps one
/// row of tabs. Incidents (B3.18), NM Surveys and Waste Decay (B3.16), MR Implants (B3.17), Technique Charts (B3.19) and Scatter Maps (B3.20).
/// The site group of the page reaches every part.
/// </summary>
public sealed partial class RadiationSafetyTabViewModel : ComplianceTabViewModel
{
    public RadiationSafetyTabViewModel(Func<DateTime>? now = null) : base("Radiation Safety")
    {
        Parts.Add(new IncidentsTabViewModel(now));
        Parts.Add(new NmSurveysTabViewModel());
        Parts.Add(new DecayTabViewModel(now));
        Parts.Add(new MrImplantsTabViewModel());
        Parts.Add(new TechniqueChartsTabViewModel());
        Parts.Add(new ScatterMapsTabViewModel());
    }

    public override string Lead => "Radiation incidents with their reporting clock, nuclear medicine surveys and waste held for decay, MR implant checks, technique charts and in-room scatter maps.";

    public override string EmptyText => "";

    public ObservableCollection<ComplianceTabViewModel> Parts { get; } = [];

    [ObservableProperty] private int _selectedPartIndex;

    public override bool CanAdd => false;

    /// <summary>Opens the part with this title (the Dashboard's clock opens Incidents).</summary>
    public bool Show(string title)
    {
        var index = Parts.ToList().FindIndex(p => p.Title == title);
        if (index >= 0) SelectedPartIndex = index;
        return index >= 0;
    }

    protected override IEnumerable<ComplianceRow> Read()
    {
        foreach (var part in Parts)
        {
            part.Sites = Sites;
            part.Reload();
        }

        return [];
    }

    protected override void Add() { }

    protected override void Change(ComplianceRow row) { }

    protected override void Remove(ComplianceRow row) { }

    protected override void Fill(ComplianceRow row) { }
}

/// <summary>The choices the radiation safety parts share: sites and units by name, numbers typed in the form, saving a sheet.</summary>
internal static class SafetyChoices
{
    /// <summary>The live units of the chosen sites by "Site · Make Model (Room)", optionally only some modalities.</summary>
    public static Dictionary<string, (int Id, int SiteId)> Units(IReadOnlySet<int>? group, Func<string?, bool>? modality = null)
    {
        var rows = Db.Query($"""
                             SELECT u.ID, CAST(u.SiteID AS INTEGER), IFNULL(s.SiteName, s.FacilityName), u.Make, u.Model, u.Room, u.Modality FROM Units u
                             JOIN Sites s ON s.ID = CAST(u.SiteID AS INTEGER)
                             WHERE {LiveRecords.Unit("u")} AND {LiveRecords.Site("s")}
                             ORDER BY 3 COLLATE NOCASE, u.Room, u.Make, u.Model
                             """, r => (Id: r.Int(0) ?? 0, Site: r.Int(1) ?? 0, SiteName: r.Str(2) ?? "", Make: r.Str(3), Model: r.Str(4), Room: r.Str(5), Modality: r.Str(6)));
        var names = new Dictionary<string, (int, int)>(StringComparer.CurrentCultureIgnoreCase);
        foreach (var u in rows.Where(u => (group is null || group.Contains(u.Site)) && (modality is null || modality(u.Modality))))
        {
            var name = $"{u.SiteName} · " + string.Join(" ", new[] { u.Modality, u.Make, u.Model }.Where(s => !string.IsNullOrWhiteSpace(s))) +
                       (string.IsNullOrWhiteSpace(u.Room) ? "" : $" (Room {u.Room})");
            names[names.ContainsKey(name) ? $"{name} #{u.Id}" : name] = (u.Id, u.Site);
        }

        return names;
    }

    /// <summary>A typed number, or null for blank; a sentence for a value that is not one.</summary>
    public static double? Number(string text, string what)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        return Models.RadiationSafety.SafetyStore.Number(text) ?? throw new ArgumentException($"{what} must be a number.");
    }

    public static string Show(double? value, string format = "0.###") => value is { } v ? Models.RadiationSafety.SafetyStore.Show(v, format) : "";

    /// <summary>Saves a sheet as a PDF where the person chooses.</summary>
    public static Task<string?> SaveSheet(string title, string fileName, Func<Sheet> sheet) =>
        ExportService.SaveAsync(null, title, fileName, ExportService.PdfFile, () => Task.Run(() => SafetySheet.GeneratePdf(sheet(), PracticeBrandManager.LoadLetterhead())));

    /// <summary>A PNG as a bitmap for the results panel, or null.</summary>
    public static Avalonia.Media.Imaging.Bitmap? Bitmap(byte[]? png)
    {
        if (png is not { Length: > 0 }) return null;
        using var stream = new MemoryStream(png);
        return new Avalonia.Media.Imaging.Bitmap(stream);
    }
}
