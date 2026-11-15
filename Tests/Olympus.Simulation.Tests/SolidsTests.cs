using Olympus.Simulation.Geometry;

namespace Olympus.Simulation.Tests;

internal static class Chords
{
    public const double Tol = 1e-6; // mm

    public static List<Interval> Of(ISolid s, Ray r)
    {
        var l = new List<Interval>();
        s.Intersect(r, l);
        return l;
    }

    public static double Length(ISolid s, Ray r)
    {
        var l = Of(s, r);
        foreach (var i in l)
        {
            Assert.False(double.IsNaN(i.TEnter) || double.IsNaN(i.TExit));
            Assert.True(i.TExit > i.TEnter);
        }
        return l.Sum(i => i.Length);
    }

    public static Ray MakeRay(Vec3 o, Vec3 d) => new(o, d.Normalized());
}

public class SolidsTests
{
    [Theory]
    [InlineData(0.0)]
    [InlineData(0.3)]
    [InlineData(0.5)]
    [InlineData(0.9)]
    [InlineData(1.0)]
    public void Sphere_ChordMatchesImpactParameter(double fraction)
    {
        const double r = 25.0;
        var s = new Ellipsoid(Vec3.Zero, new Vec3(r, r, r));
        double b = fraction * r;
        double expected = 2.0 * Math.Sqrt(Math.Max(0.0, r * r - b * b));
        double got = Chords.Length(s, Chords.MakeRay(new Vec3(-100, b, 0), new Vec3(1, 0, 0)));
        Assert.Equal(expected, got, 6);
    }

    [Fact]
    public void Ellipsoid_AxisChordsAreTwiceTheSemiAxes()
    {
        var s = new Ellipsoid(new Vec3(5, -3, 2), new Vec3(10, 6, 4));
        Assert.Equal(20.0, Chords.Length(s, Chords.MakeRay(new Vec3(-50, -3, 2), new Vec3(1, 0, 0))), 6);
        Assert.Equal(12.0, Chords.Length(s, Chords.MakeRay(new Vec3(5, 50, 2), new Vec3(0, -1, 0))), 6);
        Assert.Equal(8.0, Chords.Length(s, Chords.MakeRay(new Vec3(5, -3, -50), new Vec3(0, 0, 1))), 6);
    }

    [Fact]
    public void RotatedTranslatedEllipsoid_MatchesUntransformedAnalyticChord()
    {
        const double a = 30, b = 20, c = 10;
        var xf = Transform3.FromAxisAngle(new Vec3(1, 2, 3), 0.9, new Vec3(40, -25, 12));
        var s = new Ellipsoid(Vec3.Zero, new Vec3(a, b, c), xf);
        // Local ray along x at (y0, z0): half-chord = a * sqrt(1 - (y0/b)^2 - (z0/c)^2).
        double y0 = 7, z0 = 3;
        double expected = 2.0 * a * Math.Sqrt(1 - (y0 / b) * (y0 / b) - (z0 / c) * (z0 / c));
        var local = new Ray(new Vec3(-100, y0, z0), new Vec3(1, 0, 0));
        var world = new Ray(xf.TransformPoint(local.Origin), xf.TransformVector(local.Direction));
        Assert.Equal(expected, Chords.Length(s, world), 6);
        Assert.True(s.Contains(xf.TransformPoint(Vec3.Zero)));
        Assert.False(s.Contains(Vec3.Zero + new Vec3(0, 0, 500)));
    }

    [Fact]
    public void Cylinder_SideOnEndOnAndOblique()
    {
        const double rad = 12, h = 30;
        var cyl = new EllipticCylinder(rad, rad, h);
        // Side-on, offset 5 mm from the axis, along x: 2 sqrt(R^2 - 25).
        Assert.Equal(2 * Math.Sqrt(rad * rad - 25), Chords.Length(cyl, Chords.MakeRay(new Vec3(-100, 5, 4), new Vec3(1, 0, 0))), 6);
        // End-on along z, inside the section: full length 2h.
        Assert.Equal(2 * h, Chords.Length(cyl, Chords.MakeRay(new Vec3(3, 4, -100), new Vec3(0, 0, 1))), 6);
        // End-on but outside the section: nothing.
        Assert.Empty(Chords.Of(cyl, Chords.MakeRay(new Vec3(13, 0, -100), new Vec3(0, 0, 1))));
        // Oblique through the centre at polar angle theta: min(2h / cos, 2R / sin).
        foreach (double deg in new[] { 5.0, 20.0, 31.0, 45.0, 70.0, 89.0 })
        {
            double th = deg * Math.PI / 180;
            double expected = Math.Min(2 * h / Math.Cos(th), 2 * rad / Math.Sin(th));
            var dir = new Vec3(Math.Sin(th) * Math.Cos(0.4), Math.Sin(th) * Math.Sin(0.4), Math.Cos(th));
            Assert.Equal(expected, Chords.Length(cyl, new Ray(dir * -200.0, dir)), 6);
        }
    }

    [Fact]
    public void EllipticCylinder_SideOnChordUsesBothSemiAxes()
    {
        const double a = 20, b = 10, h = 15;
        var cyl = new EllipticCylinder(a, b, h);
        double y0 = 6;
        Assert.Equal(2 * a * Math.Sqrt(1 - (y0 / b) * (y0 / b)), Chords.Length(cyl, Chords.MakeRay(new Vec3(-90, y0, 0), new Vec3(1, 0, 0))), 6);
    }

    [Fact]
    public void Box_AxisAndDiagonalChords()
    {
        var box = new Box(new Vec3(10, 20, 30));
        Assert.Equal(20.0, Chords.Length(box, Chords.MakeRay(new Vec3(-99, 5, -7), new Vec3(1, 0, 0))), 6);
        Assert.Equal(60.0, Chords.Length(box, Chords.MakeRay(new Vec3(1, 2, 99), new Vec3(0, 0, -1))), 6);
        var cube = new Box(new Vec3(5, 5, 5));
        var d = new Vec3(1, 1, 1);
        Assert.Equal(2 * Math.Sqrt(3) * 5, Chords.Length(cube, new Ray(d.Normalized() * -50.0, d.Normalized())), 6);
        var d2 = new Vec3(1, 1, 0);
        Assert.Equal(2 * Math.Sqrt(2) * 5, Chords.Length(cube, new Ray(new Vec3(-50, -50, 0), d2.Normalized())), 6);
    }

    [Fact]
    public void RotatedBox_ChordMatchesLocalAnalytic()
    {
        var xf = Transform3.FromAxisAngle(new Vec3(0, 0, 1), Math.PI / 4, new Vec3(10, 10, 0));
        var box = new Box(new Vec3(5, 5, 5), xf);
        // A world ray along the rotated local x axis through the box centre crosses 10 mm.
        var dir = xf.TransformVector(new Vec3(1, 0, 0));
        Assert.Equal(10.0, Chords.Length(box, new Ray(new Vec3(10, 10, 0) - dir * 40.0, dir)), 6);
        Assert.True(box.Bounds.Contains(new Vec3(10, 10, 0)));
        // The 45-degree rotation widens the world X extent to 5*sqrt(2).
        Assert.Equal(10 - 5 * Math.Sqrt(2), box.Bounds.Min.X, 9);
    }

    [Fact]
    public void DegenerateSolids_GiveEmptyIntervalsNeverNaN()
    {
        ISolid[] solids =
        [
            new Ellipsoid(Vec3.Zero, new Vec3(0, 5, 5)),
            new Ellipsoid(Vec3.Zero, new Vec3(5, 5, -1)),
            new EllipticCylinder(0, 5, 10),
            new EllipticCylinder(5, 5, 0),
            new Box(new Vec3(5, 0, 5)),
            new Box(new Vec3(double.NaN, 5, 5)),
        ];
        Ray[] rays =
        [
            Chords.MakeRay(new Vec3(-50, 0, 0), new Vec3(1, 0, 0)),
            Chords.MakeRay(new Vec3(0, 0, -50), new Vec3(0, 0, 1)),
            Chords.MakeRay(new Vec3(-50, 1, 1), new Vec3(1, 1, 1)),
        ];
        foreach (var s in solids)
        {
            Assert.True(s.Bounds.IsEmpty);
            Assert.False(s.Contains(Vec3.Zero));
            foreach (var r in rays)
                Assert.Empty(Chords.Of(s, r));
        }
    }

    [Fact]
    public void TangentRays_NeverProduceNaNOrPositiveChordForExactTangent()
    {
        const double r = 10;
        var sphere = new Ellipsoid(Vec3.Zero, new Vec3(r, r, r));
        var cyl = new EllipticCylinder(r, r, 20);
        var box = new Box(new Vec3(r, r, r));
        Assert.Empty(Chords.Of(sphere, Chords.MakeRay(new Vec3(-50, r, 0), new Vec3(1, 0, 0))));
        Assert.Empty(Chords.Of(cyl, Chords.MakeRay(new Vec3(-50, r, 0), new Vec3(1, 0, 0))));
        Assert.Empty(Chords.Of(box, Chords.MakeRay(new Vec3(-50, r + 1e-9, r), new Vec3(1, 0, 0))));
        foreach (double eps in new[] { 1e-15, 1e-12, 1e-9, -1e-12 })
        {
            double len = Chords.Length(sphere, Chords.MakeRay(new Vec3(-50, r * (1 + eps), 0), new Vec3(1, 0, 0)));
            Assert.True(len >= 0 && len < 1e-3);
        }
    }

    [Fact]
    public void Contains_AgreesWithIntersect_OnRandomPoints()
    {
        var xf = Transform3.FromAxisAngle(new Vec3(1, 1, 0), 0.7, new Vec3(3, -2, 1));
        var sphereA = new Ellipsoid(Vec3.Zero, new Vec3(10, 10, 10));
        var sphereB = new Ellipsoid(new Vec3(8, 0, 0), new Vec3(7, 7, 7));
        ISolid[] solids =
        [
            new Ellipsoid(new Vec3(1, 2, 3), new Vec3(12, 7, 5), xf),
            new EllipticCylinder(8, 5, 12, xf),
            new Box(new Vec3(6, 9, 4), xf),
            new Union(sphereA, sphereB),
            new Intersection(sphereA, sphereB),
            new Difference(sphereA, sphereB),
            new Difference(new Box(new Vec3(12, 12, 12)), new EllipticCylinder(4, 4, 20, xf)),
        ];
        var rng = new System.Random(20250101);
        foreach (var s in solids)
        {
            int checkedPoints = 0, inside = 0;
            for (int i = 0; i < 4000; i++)
            {
                var p = new Vec3(rng.NextDouble() * 50 - 25, rng.NextDouble() * 50 - 25, rng.NextDouble() * 50 - 25);
                var d = new Vec3(rng.NextDouble() - 0.5, rng.NextDouble() - 0.5, rng.NextDouble() - 0.5).Normalized();
                if (d == Vec3.Zero) continue;
                var list = Chords.Of(s, new Ray(p, d));
                if (list.Any(iv => Math.Abs(iv.TEnter) < 1e-7 || Math.Abs(iv.TExit) < 1e-7)) continue; // on the boundary
                bool viaIntersect = list.Any(iv => iv.TEnter < 0 && iv.TExit > 0);
                Assert.Equal(viaIntersect, s.Contains(p));
                checkedPoints++;
                if (viaIntersect) inside++;
            }
            Assert.True(checkedPoints > 3500);
            Assert.True(inside > 20, "the test must exercise inside points too");
        }
    }
}
