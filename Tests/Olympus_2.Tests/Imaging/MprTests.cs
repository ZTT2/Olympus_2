using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Models.Imaging;
using Olympus_2.Models.Imaging.Mpr;
using Xunit;

namespace Olympus_2.Tests.Imaging;

/// <summary>Multiplanar reformat maths (D251): building a volume, sampling, planes, slabs and the linked crosshair.</summary>
public class MprTests
{
    private const int W = 20, H = 16, D = 10;
    private const double Px = 0.8, Step = -5;

    private static double Value(int i, int j, int k) => i + 20 * j + 400 * k;

    /// <summary>Axial slices of a known field, positions going down (as CT stores them), first pixel at (−8, −6, 0).</summary>
    private static List<ImageFrame> Axials(Func<int, double[]>? position = null, Func<int, int, int, double>? value = null, bool integer = true)
    {
        var frames = new List<ImageFrame>();
        for (var k = 0; k < D; k++)
        {
            var v = new float[W * H];
            for (var j = 0; j < H; j++)
            for (var i = 0; i < W; i++)
                v[j * W + i] = (float)((value ?? Value)(i, j, k) + (integer ? 0 : 0.25));
            frames.Add(new ImageFrame(W, H, v)
            {
                RowSpacingMm = Px, ColumnSpacingMm = Px,
                Position = position?.Invoke(k) ?? new[] { -8.0, -6.0, k * Step },
                Orientation = new[] { 1.0, 0, 0, 0, 1, 0 }, Units = "HU",
            });
        }
        return frames;
    }

    private static MprVolume Volume(List<ImageFrame>? frames = null)
    {
        var b = MprVolume.Build(frames ?? Axials());
        Assert.Null(b.Refusal);
        return b.Volume!;
    }

    [Fact]
    public void A_volume_keeps_the_grid_and_its_place()
    {
        var v = Volume();
        Assert.Equal((W, H, D), (v.Width, v.Height, v.Depth));
        Assert.Equal(5, v.SliceSpacingMm, 9);
        Assert.Equal(new MprVector(0, 0, -1), v.SliceDirection);
        Assert.Equal(Value(3, 4, 5), v.ValueAt(3, 4, 5));
        Assert.Equal(new MprVector(-8 + 3 * Px, -6 + 4 * Px, -25), v.PatientAt(3, 4, 5));
        Assert.Equal((long)W * H * D * 2, v.SizeBytes);
    }

    [Fact]
    public void Sampling_is_exact_at_voxel_centres_and_trilinear_between()
    {
        var v = Volume();
        Assert.Equal(Value(7, 9, 2), v.Sample(v.PatientAt(7, 9, 2), float.NaN), 3);
        var mid = (Value(7, 9, 2) + Value(8, 9, 2) + Value(7, 9, 3) + Value(8, 9, 3)) / 4;
        Assert.Equal(mid, v.Sample(v.PatientAt(7.5, 9, 2.5), float.NaN), 3);
        Assert.True(float.IsNaN(v.Sample(new MprVector(500, 0, 0), float.NaN)));
    }

    [Fact]
    public void Non_integer_data_keeps_its_values_within_a_quantum()
    {
        var v = Volume(Axials(integer: false));
        Assert.NotEqual(1, v.Slope);
        Assert.InRange(Math.Abs(v.ValueAt(5, 5, 5) - (Value(5, 5, 5) + 0.25)), 0, v.Slope);
    }

    [Theory]
    [InlineData("few")]
    [InlineData("uneven")]
    [InlineData("tilted")]
    [InlineData("same")]
    public void Unusable_series_are_refused_with_a_reason(string kind)
    {
        var frames = kind switch
        {
            "few" => Axials().Take(2).ToList(),
            "uneven" => Axials(k => new[] { -8.0, -6.0, k < 5 ? k * -5.0 : k * -7.0 }),
            "tilted" => Axials(k => new[] { -8.0, -6.0 + k * 2.0, k * Step }),
            _ => Axials(k => new[] { -8.0, -6.0, 0.0 }),
        };
        var b = MprVolume.Build(frames);
        Assert.Null(b.Volume);
        Assert.False(string.IsNullOrWhiteSpace(b.Refusal));
    }

    [Fact]
    public void The_axial_plane_through_a_slice_reproduces_it()
    {
        var v = Volume();
        var centre = v.PatientAt((W - 1) / 2.0, (H - 1) / 2.0, 4);
        var plane = new MprCrosshair(centre).Plane(MprOrientation.Axial, Px, W);
        var f = MprRenderer.Render(v, plane, ct: TestContext.Current.CancellationToken);
        // Square plane W×W over a W×H slice: rows inside the slice match it.
        var top = (W - H) / 2;
        for (var j = 0; j < H; j++)
        for (var i = 0; i < W; i++)
            Assert.Equal(Value(i, j, 4), f.ValueAt(i, j + top), 3);
        Assert.Equal(MprRenderer.Outside, f.ValueAt(0, 0));
    }

    [Fact]
    public void The_coronal_plane_runs_head_up()
    {
        var v = Volume();
        var centre = v.PatientAt(10, 8, 4.5);
        var plane = new MprCrosshair(centre).Plane(MprOrientation.Coronal, 5, 8);
        var f = MprRenderer.Render(v, plane, ct: TestContext.Current.CancellationToken);
        Assert.Equal(new[] { 1.0, 0, 0, 0, 0, -1 }, f.Orientation);
        // Screen down is inferior: values grow downwards (slice index k grows as z falls).
        Assert.True(f.ValueAt(4, 5) > f.ValueAt(4, 2));
        Assert.Equal(5, f.RowSpacingMm);
    }

    [Fact]
    public void A_frame_carries_its_patient_geometry_for_measurements()
    {
        var v = Volume();
        var plane = new MprCrosshair(v.Centre).Plane(MprOrientation.Sagittal, 1, 16);
        var f = MprRenderer.Render(v, plane, ct: TestContext.Current.CancellationToken);
        var p = ImageGeometry.ToPatient(f, new PixelPoint(3.5, 9.5))!;
        var q = plane.ToPatient(new PixelPoint(3.5, 9.5));
        Assert.Equal(q.X, p[0], 6); Assert.Equal(q.Y, p[1], 6); Assert.Equal(q.Z, p[2], 6);
    }

    [Fact]
    public void A_slab_takes_the_max_min_or_mean()
    {
        var spike = Axials(value: (i, j, k) => k == 5 && i == 10 && j == 8 ? 1000 : k == 4 && i == 10 && j == 8 ? -500 : 0);
        var v = Volume(spike);
        var plane = new MprCrosshair(v.PatientAt(10, 8, 4.5)).Plane(MprOrientation.Axial, Px, 3);
        float Centre(MprSlabMode m, double slab) => MprRenderer.Render(v, plane, slab, m, TestContext.Current.CancellationToken).ValueAt(1, 1);
        Assert.InRange(Centre(MprSlabMode.Maximum, 20), 900, 1000);   // samples ~1 voxel apart, trilinear
        Assert.InRange(Centre(MprSlabMode.Minimum, 20), -500, -450);
        Assert.InRange(Centre(MprSlabMode.Average, 20), 0, 200);
        Assert.InRange(Centre(MprSlabMode.Average, 0), 200, 300);
    }

    [Fact]
    public void Standard_planes_are_mutually_perpendicular()
    {
        var c = new MprCrosshair(MprVector.Zero);
        var a = c.Plane(MprOrientation.Axial, 1, 10).Normal;
        var co = c.Plane(MprOrientation.Coronal, 1, 10).Normal;
        var s = c.Plane(MprOrientation.Sagittal, 1, 10).Normal;
        Assert.Equal(0, a.Dot(co), 9); Assert.Equal(0, a.Dot(s), 9); Assert.Equal(0, co.Dot(s), 9);
        Assert.Equal(1, Math.Abs(a.Z), 9);
    }

    [Fact]
    public void Rotation_turns_coronal_and_sagittal_about_the_long_axis()
    {
        var c = new MprCrosshair(MprVector.Zero, RotationDeg: 30);
        var (u, _) = c.Axes(MprOrientation.Coronal);
        Assert.Equal(Math.Cos(Math.PI / 6), u.X, 9);
        Assert.Equal(Math.Sin(Math.PI / 6), u.Y, 9);
        Assert.Equal(0, c.Plane(MprOrientation.Coronal, 1, 10).Normal.Dot(c.Plane(MprOrientation.Sagittal, 1, 10).Normal), 9);
        var line = c.Plane(MprOrientation.Axial, 1, 100).Intersection(c.Plane(MprOrientation.Coronal, 1, 100))!.Value;
        Assert.Equal(30, (Math.Atan2(line.Dy, line.Dx) * 180 / Math.PI + 360) % 180, 6);
        Assert.Equal(50, line.Point.X, 6);
        Assert.Equal(50, line.Point.Y, 6);
    }

    [Fact]
    public void Tilt_shows_as_a_sloped_axial_line_on_the_sagittal()
    {
        var c = new MprCrosshair(MprVector.Zero, TiltDeg: 20);
        var line = c.Plane(MprOrientation.Sagittal, 1, 100).Intersection(c.Plane(MprOrientation.Axial, 1, 100))!.Value;
        Assert.Equal(20, Math.Abs(Math.Atan2(line.Dy, line.Dx) * 180 / Math.PI) % 180, 6);
    }

    [Fact]
    public void Parallel_planes_have_no_intersection()
    {
        var c = new MprCrosshair(MprVector.Zero);
        var a = c.Plane(MprOrientation.Axial, 1, 10);
        Assert.Null(a.Intersection(c.Paged(MprOrientation.Axial, 5).Plane(MprOrientation.Axial, 1, 10)));
    }

    [Fact]
    public void Paging_moves_along_the_normal_and_angles_are_clamped()
    {
        var c = new MprCrosshair(MprVector.Zero).Paged(MprOrientation.Axial, 5);
        Assert.Equal(5, Math.Abs(c.Centre.Z), 9);
        var big = new MprCrosshair(MprVector.Zero, 200, -200).Clamped();
        Assert.Equal(MprCrosshair.MaxAngleDeg, big.RotationDeg);
        Assert.Equal(-MprCrosshair.MaxAngleDeg, big.TiltDeg);
    }

    [Fact]
    public void Pixel_and_patient_coordinates_round_trip()
    {
        var plane = new MprCrosshair(new MprVector(3, -4, 12), 25, 10).Plane(MprOrientation.Coronal, 0.7, 64, (5, -2));
        var p = new PixelPoint(17.25, 40.5);
        var back = plane.ToPixel(plane.ToPatient(p));
        Assert.Equal(p.X, back.X, 9);
        Assert.Equal(p.Y, back.Y, 9);
        Assert.Equal(0, plane.DistanceMm(plane.ToPatient(p)), 9);
    }
}
