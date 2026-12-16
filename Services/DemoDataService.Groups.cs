using System;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models;
using SkiaSharp;

namespace Olympus_2.Services;

/// <summary>
/// The demonstration site groups: one health system with two regions that hold the demonstration facilities. They are marked by who made
/// them (<see cref="HealthSystem.IsDemonstration"/>), so a new name changes nothing. A real site is never put in one; what somebody put in one
/// goes up when it is removed, as with every deleted group.
/// </summary>
public static partial class DemoDataService
{
    /// <summary>The region of each facility, by its <see cref="DemoFacility.Code"/>.</summary>
    private static readonly (string Region, string[] Codes)[] DemoRegions = [("Western Region", ["CR", "PC"]), ("Eastern Region", ["LS", "SU", "BW"])];

    private const string DemoHealthSystem = "Cedar Valley Health (Demonstration)";

    /// <summary>Adds the groups when there are none, over the demonstration facilities that are in no group. Returns how many groups were added.</summary>
    internal static int EnsureDemoGroups()
    {
        if (HealthSystems.All().Any(g => g.IsDemonstration || g.ParentId is null && Same(g.Name, DemoHealthSystem))) return 0;
        var sites = DemoSites().Where(s => s.HealthSystemID is null)
            .GroupBy(s => Facilities.First(f => Same(f.Name, s.Name)).Code).ToDictionary(g => g.Key, g => g.Select(s => s.SiteID!.Value).ToList());
        var regions = DemoRegions.Select(r => (r.Region, Sites: r.Codes.Where(sites.ContainsKey).SelectMany(c => sites[c]).ToList())).Where(r => r.Sites.Count > 0).ToList();
        if (regions.Count == 0) return 0;

        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var top = HealthSystems.Insert(transaction, DemoHealthSystem, null, HealthSystems.Kinds[0], null, Marker);
        SiteGroupImages.Write(transaction, top, DemoHealthSystem, DemoPicture(new SKColor(0xFF1B5E3F), "M128 28 L228 212 L28 212 Z M128 110 L176 212 L80 212 Z"));
        foreach (var (name, regionSites) in regions)
        {
            var region = HealthSystems.Insert(transaction, name, null, HealthSystems.Kinds[1], top, Marker);
            SiteGroupImages.Write(transaction, region, name, name == DemoRegions[0].Region ? DemoPicture(new SKColor(0xFFB4501E), "M20 128 L116 40 L116 92 L236 92 L236 164 L116 164 L116 216 Z")
                : DemoPicture(new SKColor(0xFF1F5FA8), "M236 128 L140 40 L140 92 L20 92 L20 164 L140 164 L140 216 Z"));
            foreach (var site in regionSites) HealthSystems.SetSite(transaction, site, null, region);
        }

        transaction.Commit();
        SiteGroupImages.RaiseChanged();
        return regions.Count + 1;
    }

    /// <summary>A plain drawn mark on no background, so the demonstration shows that a picture keeps its transparency.</summary>
    private static byte[] DemoPicture(SKColor colour, string path)
    {
        using var bitmap = new SKBitmap(new SKImageInfo(256, 256, SKColorType.Rgba8888, SKAlphaType.Premul));
        using (var canvas = new SKCanvas(bitmap))
        using (var paint = new SKPaint())
        using (var shape = SKPath.ParseSvgPathData(path))
        {
            (paint.Color, paint.IsAntialias) = (colour, true);
            shape.FillType = SKPathFillType.EvenOdd;
            canvas.Clear(SKColors.Transparent);
            canvas.DrawPath(shape, paint);
        }

        using var drawn = SKImage.FromBitmap(bitmap);
        using var png = drawn.Encode(SKEncodedImageFormat.Png, 100);
        return png.ToArray();
    }

    /// <summary>Removes the marked groups, the highest first, so that a real site or group in one moves up once. Returns how many went.</summary>
    internal static int RemoveDemoGroups()
    {
        var groups = HealthSystemTree.Read().Nodes.Where(n => n.System.IsDemonstration).Select(n => n.System.Id).ToList();
        if (groups.Count == 0) return 0;
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        foreach (var group in groups) HealthSystems.Delete(transaction, group);
        transaction.Commit();
        SiteGroupImages.RaiseChanged();
        return groups.Count;
    }
}
