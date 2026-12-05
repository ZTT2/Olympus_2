using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Olympus.Simulation.Geometry;
using Olympus.Simulation.Materials;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Raster;


namespace Olympus_2.Services.Simulation;

/// <summary>The plane of a phantom slice picture (the Phantoms tab's preview shows all three).</summary>
public enum PhantomSliceOrientation
{
    /// <summary>Across the scanner axis, through the middle of the first module.</summary>
    Axial,
    /// <summary>Along the axis, through the centre, left to right.</summary>
    Coronal,
    /// <summary>Along the axis, through the centre, front to back.</summary>
    Sagittal,
}

public static partial class SimulationThumbnails
{
    /// <summary>
    /// A phantom's slice as mass density (g/cm³), <paramref name="size"/>² pixels, in the scanner frame (placed centred, head first):
    /// axial as <see cref="PhantomAxialSlice"/>; coronal (x across, z down) and sagittal (y across, z down) through the centre of the
    /// regions, over the square that holds every region plus a margin.
    /// </summary>
    public static float[] PhantomSlice(PhantomDefinition phantom, PhantomMaterialLibrary materials, PhantomSliceOrientation orientation,
        int size = MaxPreviewSize)
    {
        if (orientation == PhantomSliceOrientation.Axial) return PhantomAxialSlice(phantom, materials, size);
        ArgumentNullException.ThrowIfNull(phantom);
        ArgumentNullException.ThrowIfNull(materials);
        if (size < 1) throw new ArgumentOutOfRangeException(nameof(size));
        var compiled = CompiledPhantom.Compile(phantom, PhantomPlacement.Default);
        var all = Bounds(phantom.AllRegions, PhantomPlacement.Default.ToTransform());
        if (all.IsEmpty) return new float[size * size];
        var coronal = orientation == PhantomSliceOrientation.Coronal;
        var acrossMin = coronal ? all.Min.X : all.Min.Y;
        var acrossMax = coronal ? all.Max.X : all.Max.Y;
        var extent = Math.Max(acrossMax - acrossMin, all.Max.Z - all.Min.Z) * (1 + 2 * PhantomMargin);
        var ca = (acrossMin + acrossMax) / 2;
        var cz = (all.Min.Z + all.Max.Z) / 2;
        var cx = (all.Min.X + all.Max.X) / 2;
        var cy = (all.Min.Y + all.Max.Y) / 2;
        var density = compiled.Labels.Select(l => (float)(materials.Resolve(l.MaterialKey).DensityGPerCm3.Value * l.DensityScale)).ToArray();
        var values = new float[size * size];
        var step = extent / size;
        for (var j = 0; j < size; j++)
        for (var i = 0; i < size; i++)
        {
            var a = ca - extent / 2 + (i + 0.5) * step;
            var z = cz + extent / 2 - (j + 0.5) * step;
            var p = coronal ? new Vec3(a, cy, z) : new Vec3(cx, a, z);
            values[j * size + i] = density[compiled.LabelAt(p)];
        }
        return values;
    }

    /// <summary>Soft-tissue window of the real phantoms' pictures (D259), HU.</summary>
    public const double VoxelWindowCentreHu = 40, VoxelWindowWidthHu = 400;

    /// <summary>
    /// A real phantom's slice (D259) as CT numbers, <paramref name="size"/>² pixels: axial through the middle of the volume, coronal (x
    /// across, head up) and sagittal (y across, front on the left, head up) through its centre, over the square that holds its larger side.
    /// </summary>
    public static float[] VoxelSlice(Olympus.Simulation.Phantoms.Voxel.CtVoxelVolume volume, PhantomSliceOrientation orientation, int size = MaxPreviewSize)
    {
        ArgumentNullException.ThrowIfNull(volume);
        if (size < 1) throw new ArgumentOutOfRangeException(nameof(size));
        var b = volume.Bounds;
        double cx = (b.Min.X + b.Max.X) / 2, cy = (b.Min.Y + b.Max.Y) / 2, cz = (b.Min.Z + b.Max.Z) / 2;
        double extent = orientation switch
        {
            PhantomSliceOrientation.Axial => Math.Max(b.Max.X - b.Min.X, b.Max.Y - b.Min.Y),
            PhantomSliceOrientation.Coronal => Math.Max(b.Max.X - b.Min.X, b.Max.Z - b.Min.Z),
            _ => Math.Max(b.Max.Y - b.Min.Y, b.Max.Z - b.Min.Z),
        };
        var values = new float[size * size];
        var step = extent / size;
        System.Threading.Tasks.Parallel.For(0, size, j =>
        {
            for (var i = 0; i < size; i++)
            {
                double a = -extent / 2 + (i + 0.5) * step, d = extent / 2 - (j + 0.5) * step;
                var p = orientation switch
                {
                    PhantomSliceOrientation.Axial => new Vec3(cx + a, cy + d, cz),     // anterior (+y) at the top
                    PhantomSliceOrientation.Coronal => new Vec3(cx + a, cy, cz + d),   // head up
                    _ => new Vec3(cx, cy - a, cz + d),                                 // front (+y) on the left, head up
                };
                values[j * size + i] = (float)volume.Sample(p);
            }
        });
        return values;
    }

    /// <summary>A real phantom's slice picture file, named by its key, version and plane (the file of one version never changes).</summary>
    public static string VoxelSlicePath(SimulationStore store, string keyAtVersion, PhantomSliceOrientation orientation) =>
        Path.Combine(store.ThumbnailsRoot, "voxel-" + string.Concat(keyAtVersion.Select(c => char.IsLetterOrDigit(c) || c is '-' or '.' ? c : '_'))
            + "-" + orientation.ToString().ToLowerInvariant() + ".png");

    /// <summary>
    /// A real phantom's slice picture in <paramref name="orientation"/> (D259), drawn on the thread pool from <paramref name="load"/> when missing;
    /// null when the phantom can't be loaded.
    /// </summary>
    public static Task<string?> VoxelSliceAsync(SimulationStore store, string keyAtVersion, Func<Olympus.Simulation.Phantoms.Voxel.CtVoxelVolume?> load,
        PhantomSliceOrientation orientation, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(load);
        var path = VoxelSlicePath(store, keyAtVersion, orientation);
        return Task.Run(() => File.Exists(path) ? path : Make(path, () => load() is { } volume
            ? RenderPng(VoxelSlice(volume, orientation), MaxPreviewSize, MaxPreviewSize, VoxelWindowCentreHu, VoxelWindowWidthHu)
            : null), token);
    }

    /// <summary>A phantom slice picture's file, named by the SHA-256 of its definition JSON and the plane.</summary>
    public static string PhantomSlicePath(SimulationStore store, string phantomJson, PhantomSliceOrientation orientation) =>
        orientation == PhantomSliceOrientation.Axial
            ? PhantomThumbnailPath(store, phantomJson)
            : Path.Combine(store.ThumbnailsRoot,
                "phantom-" + Olympus.Simulation.Pipeline.StageKey.Sha256(phantomJson) + "-" + orientation.ToString().ToLowerInvariant() + ".png");

    /// <summary>The phantom's slice picture in <paramref name="orientation"/>, drawn on the thread pool when missing; null when the JSON can't be read.</summary>
    public static Task<string?> PhantomSliceAsync(SimulationStore store, string phantomJson, PhantomSliceOrientation orientation,
        CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(phantomJson);
        var path = PhantomSlicePath(store, phantomJson, orientation);
        return Task.Run(() => File.Exists(path) ? path : Make(path, () =>
        {
            var values = PhantomSlice(PhantomJson.Read(phantomJson), PhantomMaterialLibrary.BuiltIn, orientation);
            return RenderPng(values, MaxPreviewSize, MaxPreviewSize, DensityWindowCentre, DensityWindowWidth);
        }), token);
    }
}
