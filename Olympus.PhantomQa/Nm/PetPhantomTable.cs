using System.Text.Json;

namespace Olympus.PhantomQa.Nm;

/// <summary>
/// One insert of a PET phantom: its id, label, whether it is hot or cold, its diameter and where its centre lies in the slice through it
/// (a distance from the phantom's centre and an angle from +x towards +y, as the image shows it).
/// </summary>
public sealed record PetTarget(string Id, string Label, bool Hot, double DiameterMm, double RadiusMm, double AngleDeg)
{
    /// <summary>The insert's centre offset from the phantom's centre, mm.</summary>
    public (double X, double Y) Offset => (RadiusMm * Math.Cos(AngleDeg * Math.PI / 180), RadiusMm * Math.Sin(AngleDeg * Math.PI / 180));
}

/// <summary>
/// A PET phantom's layout (the sizes and places of its inserts), editable: the defaults are stand-ins to check against your phantom's drawing,
/// not published coordinates. Read from and written as JSON (<see cref="ToJson"/>, <see cref="FromJson"/>), so the physicist can keep the
/// layout of the phantom in use. <see cref="ActivityRatio"/> is the hot inserts' activity concentration over the background's (NEMA NU 2 IQ: 4 or 8).
/// </summary>
public sealed record PetPhantomTable(string Name, string Source, double UniformRadiusMm, double SnapMm, double ActivityRatio, IReadOnlyList<PetTarget> Targets,
    double LungInsertDiameterMm = 0)
{
    /// <summary>
    /// The ACR PET phantom stand-in: hot cylinders of 25, 16, 12 and 8 mm and cold regions (bone, air, water, 25 mm) on a ring of 55 mm
    /// around the centre, in the uniform background. The sizes are the suite's rows; the angles are placeholders.
    /// </summary>
    public static PetPhantomTable Acr { get; } = new("ACR PET phantom", "Default layout: check the angles and radius against your phantom's drawing.", 20, 6, 4,
    [
        new("hot-25", "25 mm", true, 25, 55, 0), new("hot-16", "16 mm", true, 16, 55, 90), new("hot-12", "12 mm", true, 12, 55, 180), new("hot-8", "8 mm", true, 8, 55, 270),
        new("cold-bone", "Bone", false, 25, 55, 45), new("cold-air", "Air", false, 25, 55, 135), new("cold-water", "Water", false, 25, 55, 225),
    ]);

    /// <summary>
    /// The NEMA NU 2 image quality phantom: six spheres (inner diameters 10, 13, 17, 22, 28 and 37 mm) on a circle of 57.2 mm radius in the
    /// central slice; the two largest are cold (NEMA NU 2-2012 §7). The angles are placeholders. Ratio 4:1 (the other NEMA choice is 8:1).
    /// </summary>
    public static PetPhantomTable NemaIq { get; } = new("NEMA NU 2 image quality phantom", "NEMA NU 2-2012 section 7: sphere diameters and circle radius; angles are placeholders.", 20, 6, 4,
    [
        new("sphere-10", "10 mm", true, 10, 57.2, 0), new("sphere-13", "13 mm", true, 13, 57.2, 60), new("sphere-17", "17 mm", true, 17, 57.2, 120),
        new("sphere-22", "22 mm", true, 22, 57.2, 180), new("sphere-28", "28 mm", false, 28, 57.2, 240), new("sphere-37", "37 mm", false, 37, 57.2, 300),
    ], LungInsertDiameterMm: 50);   // the lung insert: about 50 mm across (verify against your phantom's drawing; editable in the table)

    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    public string ToJson() => JsonSerializer.Serialize(this, Options);

    /// <exception cref="InvalidDataException">The text is not a phantom table.</exception>
    public static PetPhantomTable FromJson(string json)
    {
        try
        {
            var table = JsonSerializer.Deserialize<PetPhantomTable>(json, Options) ?? throw new InvalidDataException("The phantom table is empty.");
            if (table.Targets is null || table.Targets.Count == 0 || table.Targets.Any(t => !(t.DiameterMm > 0))) throw new InvalidDataException("The phantom table needs inserts with a diameter.");
            return table;
        }
        catch (JsonException e)
        {
            throw new InvalidDataException("The phantom table can't be read: " + e.Message, e);
        }
    }
}

/// <summary>Where a PET phantom lies in a series: the slices by z, the slice through the inserts, the phantom's centre there and each insert's centre.</summary>
internal sealed record PetPlacement(List<QaSlice> Slices, int LesionIndex, double CentreX, double CentreY, double TypicalValue, double PhantomRadiusMm,
    Dictionary<string, (double X, double Y)> Positions, bool Pinned, (double X, double Y, double R)? Lung = null, bool LungFound = false)
{
    public QaSlice Lesion => Slices[LesionIndex];

    /// <summary>
    /// The lung insert's centre in a slice: the coldest disc (0.6 of the insert's radius) within 30 mm of the centroid, when it is under 40 % of the typical
    /// value; else the centroid itself with Found false. Tables without a lung insert give the centroid.
    /// </summary>
    internal static (double X, double Y, bool Found) FindLung(QaSlice slice, double cx, double cy, double typical, PetPhantomTable table)
    {
        if (!(table.LungInsertDiameterMm > 0)) return (cx, cy, false);
        double probe = 0.6 * table.LungInsertDiameterMm / 2;
        var snap = NuclearImages.Snap(slice, cx, cy, probe, 30, false);
        double m = NuclearImages.Disc(slice, snap.X, snap.Y, probe).Mean;
        return double.IsFinite(m) && m < 0.4 * typical ? (snap.X, snap.Y, true) : (cx, cy, false);
    }

    /// <summary>Finds the phantom: the slice through the hot inserts (or the pinned one), its centre, and each insert snapped to the local extreme.</summary>
    public static PetPlacement Locate(QaSeries series, PetPhantomTable table, PhantomAnalysisSettings settings, string station, List<string> notes)
    {
        var slices = NuclearImages.SortedByZ(series);
        var hot = table.Targets.Where(t => t.Hot).ToList();
        int pinnedIndex = settings.Pins.TryGetValue(station, out int viewer) ? slices.FindIndex(s => s.ViewerIndex == viewer) : -1;
        var centres = slices.Select(NuclearImages.PhantomCentre).ToList();
        double maxArea = centres.Max(c => c?.AreaMm2 ?? 0);
        if (!(maxArea > 0)) throw new PhantomAnalysisException("No phantom was found in the series: the images hold no activity.");
        int best = -1;
        double bestScore = double.MinValue;
        for (int i = 0; i < slices.Count; i++)
        {
            if (centres[i] is not { } c || c.AreaMm2 < 0.5 * maxArea) continue;
            double score = 0;
            var (sx, sy, _) = FindLung(slices[i], c.X, c.Y, c.Typical, table);   // the ring is centred on the lung insert when there is one
            foreach (var t in hot)
            {
                var (dx, dy) = t.Offset;
                double m = NuclearImages.Disc(slices[i], sx + dx, sy + dy, Math.Max(0.35 * t.DiameterMm, slices[i].ColumnSpacingMm)).Mean;
                score += double.IsFinite(m) ? m / c.Typical : 0;
            }
            if (score > bestScore)
            {
                bestScore = score;
                best = i;
            }
        }
        bool pinned = pinnedIndex >= 0 && centres[pinnedIndex] is not null;
        if (pinned) best = pinnedIndex;
        if (best < 0) throw new PhantomAnalysisException("No slice through the phantom's inserts was found.");
        var (cx, cy, typical, area) = centres[best]!.Value;
        var lesion = slices[best];
        // the sphere ring is centred on the lung insert (the cold region near the centroid), not on the centroid: the phantom is not a circle
        var (rx, ry, lungFound) = FindLung(lesion, cx, cy, typical, table);
        (double X, double Y, double R)? lung = table.LungInsertDiameterMm > 0 ? (rx, ry, table.LungInsertDiameterMm / 2) : null;
        if (table.LungInsertDiameterMm > 0 && !lungFound)
            notes.Add("No cold lung insert was found near the phantom's centre: the sphere ring is centred on the activity centroid and the lung is assumed to be there.");
        var positions = new Dictionary<string, (double X, double Y)>();
        foreach (var t in table.Targets)
        {
            var (dx, dy) = t.Offset;
            double probe = Math.Max(0.35 * t.DiameterMm, Math.Min(lesion.ColumnSpacingMm, lesion.RowSpacingMm));
            positions[t.Id] = NuclearImages.Snap(lesion, rx + dx, ry + dy, probe, table.SnapMm, t.Hot);
        }
        notes.Add(NmAttributes.F($"The inserts are in slice {lesion.ViewerIndex + 1}; each ROI is moved up to {table.SnapMm:0} mm to the local extreme from the table's place ({table.Name}). {table.Source}"));
        return new PetPlacement(slices, best, cx, cy, typical, Math.Sqrt(area / Math.PI), positions, pinned, lung, lungFound);
    }
}
