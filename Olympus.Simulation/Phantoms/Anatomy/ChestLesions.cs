using System.Globalization;
using System.Text.RegularExpressions;
using Olympus.Simulation.Geometry;
using Olympus.Simulation.Materials;

namespace Olympus.Simulation.Phantoms.Anatomy;

/// <summary>What a chest lesion is (D223).</summary>
public enum ChestLesionKind
{
    /// <summary>Air in the pleural space; the lung collapsed toward its hilum.</summary>
    Pneumothorax,

    /// <summary>Blood in the pleural space, lying where gravity puts it.</summary>
    Haemothorax,
}

/// <summary>One chest lesion: its kind, side (the patient's left or right) and, for a haemothorax, its blood volume (mL).</summary>
public sealed record ChestLesion(ChestLesionKind Kind, bool PatientLeft, double VolumeMl = 0)
{
    /// <summary>A pneumothorax on the patient's left or right; its size follows from the lung's collapse (<see cref="ChestLesions.CollapsedLungFraction"/>).</summary>
    public static ChestLesion Pneumothorax(bool patientLeft) => new(ChestLesionKind.Pneumothorax, patientLeft);

    /// <summary>A haemothorax of <paramref name="volumeMl"/> on the patient's left or right.</summary>
    public static ChestLesion Haemothorax(bool patientLeft, double volumeMl = ChestLesions.HaemothoraxVisibleMl) => new(ChestLesionKind.Haemothorax, patientLeft, volumeMl);

    /// <summary>Short lower-case tag for definition keys, e.g. "ptxrs20" (with its mediastinal shift, mm), "htxl500".</summary>
    public string Tag => Kind == ChestLesionKind.Pneumothorax
        ? string.Create(CultureInfo.InvariantCulture, $"ptx{(PatientLeft ? "l" : "r")}s{ChestLesions.MediastinalShiftMm:0}")
        : string.Create(CultureInfo.InvariantCulture, $"htx{(PatientLeft ? "l" : "r")}{VolumeMl:0}");
}

/// <summary>
/// Chest lesions painted into an anatomical phantom's definition (D223) as extra regions over the lung meshes, so the radiograph and its
/// Monte Carlo see them like any structure. A haemothorax is blood (<c>tissue-blood-venous</c>) in the lung's space that the fluid frees
/// by lifting the lung against gravity (up when the patient is erect, toward the front when supine): the lung's space minus the lung
/// moved by the lift that frees <see cref="ChestLesion.VolumeMl"/>, so the blood lies under the base and climbs the chest wall (the
/// meniscus) erect, and lines the back supine. A level cut would give an air-fluid level, the sign of a hydropneumothorax instead.
/// A pneumothorax turns the lung's whole space to air and puts back the lung
/// collapsed toward its hilum: the lung mesh within an ellipsoid round the hilum, airless (ICRU-44 lung at tissue density,
/// <see cref="BuiltInMaterials.Lung"/>), its size set by keeping the lung's mass (<see cref="CollapsedLungFraction"/>). A pneumothorax is a
/// tension one (Sim Med's), so it also pushes the mediastinum (<see cref="IsMediastinal"/>) <see cref="MediastinalShiftMm"/> away from its
/// side (D224): those structures move, and the space they leave becomes air, part of the pneumothorax.
/// </summary>
public static class ChestLesions
{
    /// <summary>
    /// Mediastinal shift of a tension pneumothorax, mm, away from its side: a stand-in the user chose (2026-12-03), as no measured
    /// value for a tension pneumothorax was found. For scale, a contralateral shift of up to 3.5 cm on expiration is accepted after
    /// a pneumonectomy (AuntMinnie, Pneumonectomy, https://www.auntminnie.com/15561109).
    /// </summary>
    public const double MediastinalShiftMm = 20.0;

    private static readonly Regex MediastinalName = new(
        @"^(cavity of (left|right) (ventricle|atrium)|ascending aorta|arch of aorta|pulmonary trunk|(left|right) pulmonary artery|" +
        @"superior vena cava|brachiocephalic artery|(left|right) brachiocephalic vein|trachea( \(wall\))?|" +
        @"(left|right) main bronchus( proper)?( \(wall\))?|(left|right) lobe of thymus)$|coronary artery|interventricular|of left ventricle$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>
    /// Whether <paramref name="s"/> moves with the mediastinum: the heart (myocardium, its cavities, coronary vessels), the ascending
    /// aorta and arch, the pulmonary trunk and main pulmonary arteries, the superior vena cava and brachiocephalic vessels, the
    /// trachea and main bronchi, and the thymus. The posterior mediastinum (descending aorta, oesophagus, azygos) stays, being held by
    /// the spine. Structures outside the lungs' height (the brain's ventricles) never move.
    /// </summary>
    public static bool IsMediastinal(AnatomicalPhantom anatomy, AnatomyStructure s)
    {
        ArgumentNullException.ThrowIfNull(anatomy);
        ArgumentNullException.ThrowIfNull(s);
        return IsMediastinal(s, LungHeight(anatomy));
    }

    private static bool IsMediastinal(AnatomyStructure s, (double Z0, double Z1) lungs)
    {
        var (min, max) = s.Bounds;
        if (max.Z < lungs.Z0 || min.Z > lungs.Z1) return false;
        return s.TissueKey == "myocardium" || MediastinalName.IsMatch(s.Name);
    }

    private static (double Z0, double Z1) LungHeight(AnatomicalPhantom anatomy)
    {
        double z0 = double.PositiveInfinity, z1 = double.NegativeInfinity;
        foreach (AnatomyStructure s in anatomy.Structures)
            if (s.TissueKey == "lung")
            {
                var (min, max) = s.Bounds;
                z0 = Math.Min(z0, min.Z);
                z1 = Math.Max(z1, max.Z);
            }
        return (z0, z1);
    }

    /// <summary>
    /// A haemothorax big enough to see on a chest radiograph, mL: "usually requiring about 500 mL" (Merck Manual Professional,
    /// Hemothorax, Weiser 2024); an erect film's costophrenic angle blunts from at least 300 mL (RCEM Learning, Haemothorax).
    /// </summary>
    public const double HaemothoraxVisibleMl = 500.0;

    /// <summary>Edge of the grid the lungs are sampled on to size the lesions, mm.</summary>
    public const double SampleMm = 2.0;

    /// <summary>Where the hilum sits in the lung's box: from the medial side toward the lateral, and from the base up (generic).</summary>
    public const double HilumFromMedial = 0.2, HilumFromBase = 0.6;

    /// <summary>
    /// The fraction of its volume a collapsed lung keeps: it keeps its mass and loses its air, so inflated density over tissue density
    /// (ICRU-44 lung, not inflated, 1.05 g/cm³). With the anatomy's lung at 0.38 g/cm³ that is 0.36, a pneumothorax of 64 % by the
    /// cube rule (size = 1 − (lung width / hemithorax width)³, Merck Manual Professional, Pneumothorax).
    /// </summary>
    public static double CollapsedLungFraction(PhantomMaterialLibrary materials)
    {
        ArgumentNullException.ThrowIfNull(materials);
        double inflated = materials.Resolve(Materials.Tissues.TissueClass.MaterialKeyPrefix + "lung").DensityGPerCm3.Value;
        return Math.Min(1.0, inflated / BuiltInMaterials.Lung.DensityGPerCm3.Value);
    }

    /// <summary>One lesion region in the anatomy's own frame (LPS): its solid (lung meshes, boxes, ellipsoids), material and volume.</summary>
    public sealed record Region(string Id, SolidSpec Solid, string MaterialKey, double VolumeMl);

    /// <summary>The regions of <paramref name="lesions"/> on <paramref name="anatomy"/>, in painting order (later wins).</summary>
    public static IReadOnlyList<Region> Regions(AnatomicalPhantom anatomy, IReadOnlyList<ChestLesion> lesions, bool supine, PhantomMaterialLibrary? materials = null)
    {
        ArgumentNullException.ThrowIfNull(anatomy);
        ArgumentNullException.ThrowIfNull(lesions);
        PhantomMaterialLibrary lib = materials ?? PhantomMaterialLibrary.BuiltIn;
        var regions = new List<Region>();
        foreach (ChestLesion lesion in Ordered(lesions)) // pneumothorax first, blood over it
        {
            Lung lung = Lung.Of(anatomy, lesion.PatientLeft);
            SolidSpec meshes = lung.Meshes(anatomy);
            string side = lesion.PatientLeft ? "left" : "right";
            if (lesion.Kind == ChestLesionKind.Pneumothorax)
            {
                regions.Add(new Region($"lesion-ptx-{side}-air", meshes, BuiltInMaterials.Air.Key, lung.VolumeMl));
                double keep = CollapsedLungFraction(lib);
                (Vec3 centre, Vec3 semi, double ml) = lung.CollapsedEllipsoid(keep);
                var ellipsoid = new EllipsoidSpec(semi) { Transform = InPhantomFrame(centre) };
                regions.Add(new Region($"lesion-ptx-{side}-lung", new IntersectionSpec(meshes, ellipsoid), BuiltInMaterials.Lung.Key, ml));
            }
            else
            {
                if (!(lesion.VolumeMl > 0)) throw new ArgumentException("A haemothorax needs a positive volume.", nameof(lesions));
                (double liftMm, double ml) = lung.Lift(lesion.VolumeMl, supine);
                // Phantom frame (y anterior): erect, the lung rises (+z); supine, it rises toward the front (+y).
                TransformSpec up = supine ? TransformSpec.At(0, liftMm, 0) : TransformSpec.At(0, 0, liftMm);
                regions.Add(new Region($"lesion-htx-{side}", new DifferenceSpec(meshes, Moved(meshes, up)),
                    Materials.Tissues.TissueClass.MaterialKeyPrefix + "blood-venous", ml));
            }
        }
        return regions;
    }

    /// <summary>
    /// <paramref name="definition"/> (an anatomy's definition, <see cref="AnatomicalPhantoms.ToPhantomDefinition"/>) with <paramref name="lesions"/>
    /// painted over its lungs, placed as its lung meshes are, above every other region; its key gains the lesions' tags.
    /// </summary>
    public static PhantomDefinition Apply(PhantomDefinition definition, AnatomicalPhantom anatomy, IReadOnlyList<ChestLesion> lesions, bool supine,
        PhantomMaterialLibrary? materials = null)
    {
        ArgumentNullException.ThrowIfNull(definition);
        if (lesions.Count == 0) return definition;
        TransformSpec? shift = null;
        foreach (PhantomRegion r in definition.AllRegions)
            if (FindMesh(r.Solid) is { } m && (uint)m.Structure < (uint)anatomy.Structures.Count && anatomy.Structures[m.Structure].TissueKey == "lung")
            {
                shift = m.Transform;
                break;
            }
        if (shift is null) throw new InvalidOperationException("The definition holds no lung to paint a chest lesion on.");
        double dx = lesions.Where(l => l.Kind == ChestLesionKind.Pneumothorax).Sum(l => l.PatientLeft ? -MediastinalShiftMm : MediastinalShiftMm);
        if (dx != 0) definition = ShiftMediastinum(definition, anatomy, dx);
        int top = definition.AllRegions.Max(r => r.Priority);
        var added = Regions(anatomy, lesions, supine, materials)
            .Select((r, i) => new PhantomRegion(r.Id, Placed(r.Solid, shift), r.MaterialKey, top + 1 + i)).ToList();
        var modules = definition.Modules.Append(new PhantomModule("chest-lesions", added)).ToList();
        return definition with { Key = definition.Key + "-" + string.Join("-", Ordered(lesions).Select(l => l.Tag)), Modules = modules };
    }

    /// <summary>
    /// <paramref name="definition"/> with its mediastinal structures (<see cref="IsMediastinal"/>) moved <paramref name="dxMm"/> along x
    /// (+ toward the patient's left; a mesh mirrors only y into the phantom frame), each leaving an air copy at its old place ranked just
    /// below it. Every priority doubles so the air copy fits under its structure: where a moved structure won, its air now wins; where
    /// another structure won, it still does.
    /// </summary>
    private static PhantomDefinition ShiftMediastinum(PhantomDefinition definition, AnatomicalPhantom anatomy, double dxMm)
    {
        (double, double) lungs = LungHeight(anatomy);
        IEnumerable<PhantomRegion> Shifted(PhantomRegion r)
        {
            if (r.Solid is MeshSpec m && (uint)m.Structure < (uint)anatomy.Structures.Count && IsMediastinal(anatomy.Structures[m.Structure], lungs))
            {
                TransformSpec t = m.Transform ?? TransformSpec.At(0, 0, 0);
                var moved = t with { TranslationMm = new Vec3(t.TranslationMm.X + dxMm, t.TranslationMm.Y, t.TranslationMm.Z) };
                yield return new PhantomRegion("vacated-" + r.Id, m, BuiltInMaterials.Air.Key, 2 * r.Priority - 1);
                yield return r with { Solid = m with { Transform = moved }, Priority = 2 * r.Priority };
            }
            else
            {
                yield return r with { Priority = 2 * r.Priority };
            }
        }
        return definition with { Modules = definition.Modules.Select(mod => mod with { Regions = mod.Regions.SelectMany(Shifted).ToList() }).ToList() };
    }

    /// <summary>Painting order (and key order): pneumothoraces before haemothoraces, right before left, then by volume.</summary>
    private static IEnumerable<ChestLesion> Ordered(IEnumerable<ChestLesion> lesions) => lesions.OrderBy(l => l.Kind).ThenBy(l => l.PatientLeft).ThenBy(l => l.VolumeMl);

    private static SolidSpec Placed(SolidSpec s, TransformSpec shift) => s switch
    {
        MeshSpec m => m with { Transform = shift },
        UnionSpec u => u with { Transform = shift },
        IntersectionSpec i => i with { Transform = shift },
        DifferenceSpec d => d with { Transform = shift },
        _ => throw new InvalidOperationException("Unexpected lesion solid."),
    };

    /// <summary>The lung meshes <paramref name="s"/> each moved by <paramref name="by"/> (applied after the mesh's own y mirror).</summary>
    private static SolidSpec Moved(SolidSpec s, TransformSpec by) => s switch
    {
        MeshSpec m => m with { Transform = by },
        UnionSpec u => new UnionSpec(Moved(u.Left, by), Moved(u.Right, by)),
        _ => throw new InvalidOperationException("Unexpected lung solid."),
    };

    private static MeshSpec? FindMesh(SolidSpec s) => s switch
    {
        MeshSpec m => m,
        IntersectionSpec i => FindMesh(i.Left) ?? FindMesh(i.Right),
        UnionSpec u => FindMesh(u.Left) ?? FindMesh(u.Right),
        DifferenceSpec d => FindMesh(d.Left),
        _ => null,
    };

    /// <summary>A primitive at LPS point <paramref name="c"/> in a node beside a <see cref="MeshSpec"/> (which mirrors y itself).</summary>
    private static TransformSpec InPhantomFrame(Vec3 c) => TransformSpec.At(c.X, -c.Y, c.Z);

    /// <summary>One side's lung: its structures, box and inside samples (LPS, mm).</summary>
    private sealed class Lung
    {
        private readonly int[] _structures;
        private readonly List<Vec3> _inside;
        private readonly Box3 _box;
        private readonly bool _left;
        private readonly bool[] _grid; // inside flags on the sampling grid, x fastest
        private readonly int _nx, _ny, _nz;

        private Lung(int[] structures, List<Vec3> inside, Box3 box, bool left, bool[] grid, int nx, int ny, int nz)
        {
            _structures = structures; _inside = inside; _box = box; _left = left; _grid = grid; _nx = nx; _ny = ny; _nz = nz;
        }

        public double VolumeMl => _inside.Count * SampleMm * SampleMm * SampleMm / 1000.0;

        public static Lung Of(AnatomicalPhantom anatomy, bool left)
        {
            var ids = new List<int>();
            Box3 box = Box3.Empty;
            for (int i = 0; i < anatomy.Structures.Count; i++)
            {
                AnatomyStructure s = anatomy.Structures[i];
                if (s.TissueKey != "lung") continue;
                var (min, max) = s.Bounds;
                if (min.X + max.X > 0 != left) continue; // x is the patient's left
                ids.Add(i);
                box = box.Union(new Box3(min, max));
            }
            if (ids.Count == 0) throw new InvalidOperationException($"{anatomy.KeyAtVersion} has no {(left ? "left" : "right")} lung.");
            var solids = ids.Select(i => new MeshSolid(anatomy.Structures[i].Bvh)).ToArray();
            int nx = (int)Math.Ceiling((box.Max.X - box.Min.X) / SampleMm), ny = (int)Math.Ceiling((box.Max.Y - box.Min.Y) / SampleMm),
                nz = (int)Math.Ceiling((box.Max.Z - box.Min.Z) / SampleMm);
            var perSlice = new List<Vec3>[nz];
            var grid = new bool[nx * ny * nz];
            Parallel.For(0, nz, k =>
            {
                var found = new List<Vec3>();
                for (int j = 0; j < ny; j++)
                    for (int i = 0; i < nx; i++)
                    {
                        var p = new Vec3(box.Min.X + (i + 0.5) * SampleMm, box.Min.Y + (j + 0.5) * SampleMm, box.Min.Z + (k + 0.5) * SampleMm);
                        foreach (MeshSolid s in solids)
                            if (s.Contains(p)) { found.Add(p); grid[i + nx * (j + ny * k)] = true; break; }
                    }
                perSlice[k] = found;
            });
            return new Lung(ids.ToArray(), perSlice.SelectMany(l => l).ToList(), box, left, grid, nx, ny, nz);
        }

        public SolidSpec Meshes(AnatomicalPhantom anatomy)
        {
            SolidSpec s = new MeshSpec(anatomy.KeyAtVersion, _structures[0]);
            for (int i = 1; i < _structures.Length; i++) s = new UnionSpec(s, new MeshSpec(anatomy.KeyAtVersion, _structures[i]));
            return s;
        }

        /// <summary>
        /// How far the fluid lifts the lung (mm, whole sampling steps) so that the lung's space it leaves holds <paramref name="ml"/>: erect
        /// the lung rises (blood under the base, climbing the walls: the meniscus), supine it rises toward the front (blood along the
        /// back). The blood is the lung's space minus the lifted lung: points p of the lung whose p − lift is outside it.
        /// </summary>
        public (double LiftMm, double Ml) Lift(double ml, bool supine)
        {
            long target = (long)Math.Round(ml * 1000.0 / (SampleMm * SampleMm * SampleMm));
            long Count(int n)
            {
                long c = 0;
                for (int k = 0; k < _nz; k++)
                    for (int j = 0; j < _ny; j++)
                        for (int i = 0; i < _nx; i++)
                        {
                            if (!_grid[i + _nx * (j + _ny * k)]) continue;
                            // LPS: erect, lifted by +z, so look n steps down; supine, lifted toward the front (−y), so look n steps back (+y).
                            int kk = supine ? k : k - n, jj = supine ? j + n : j;
                            bool under = kk >= 0 && jj < _ny && _grid[i + _nx * (jj + _ny * kk)];
                            if (!under) c++;
                        }
                return c;
            }
            int lo = 0, hi = supine ? _ny : _nz;
            while (lo < hi)
            {
                int mid = (lo + hi) / 2;
                if (Count(mid) < target) lo = mid + 1; else hi = mid;
            }
            return (lo * SampleMm, Count(lo) * SampleMm * SampleMm * SampleMm / 1000.0);
        }

        /// <summary>The ellipsoid round the hilum that keeps <paramref name="fraction"/> of this lung's volume inside the lung.</summary>
        public (Vec3 Centre, Vec3 Semi, double Ml) CollapsedEllipsoid(double fraction)
        {
            double medial = _left ? _box.Min.X : _box.Max.X, lateral = _left ? _box.Max.X : _box.Min.X;
            var centre = new Vec3(medial + HilumFromMedial * (lateral - medial), (_box.Min.Y + _box.Max.Y) / 2,
                _box.Min.Z + HilumFromBase * (_box.Max.Z - _box.Min.Z));
            Vec3 half = (_box.Max - _box.Min) * 0.5;
            int target = (int)Math.Round(fraction * _inside.Count);
            int Count(double k)
            {
                double ax = k * half.X, ay = k * half.Y, az = k * half.Z;
                int c = 0;
                foreach (Vec3 p in _inside)
                {
                    double dx = (p.X - centre.X) / ax, dy = (p.Y - centre.Y) / ay, dz = (p.Z - centre.Z) / az;
                    if (dx * dx + dy * dy + dz * dz <= 1) c++;
                }
                return c;
            }
            double kLo = 0.0, kHi = 2.5;
            for (int it = 0; it < 40; it++)
            {
                double k = (kLo + kHi) / 2;
                if (Count(k) < target) kLo = k; else kHi = k;
            }
            double kk = (kLo + kHi) / 2;
            return (centre, half * kk, Count(kk) * SampleMm * SampleMm * SampleMm / 1000.0);
        }
    }
}
