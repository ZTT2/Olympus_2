using Olympus.Simulation.Geometry;

namespace Olympus.Simulation.Tests;

public class CsgTests
{
    [Theory]
    [InlineData(0.0)]
    [InlineData(10.0)]
    [InlineData(29.9)]
    [InlineData(30.0)]
    [InlineData(40.0)]
    [InlineData(49.0)]
    public void Difference_ConcentricSpheres_GiveShellChord(double b)
    {
        const double outer = 50, inner = 30;
        var shell = new Difference(new Ellipsoid(Vec3.Zero, new Vec3(outer, outer, outer)),
            new Ellipsoid(Vec3.Zero, new Vec3(inner, inner, inner)));
        double expected = 2 * Math.Sqrt(outer * outer - b * b) - 2 * Math.Sqrt(Math.Max(0, inner * inner - b * b));
        var list = Chords.Of(shell, Chords.MakeRay(new Vec3(-200, b, 0), new Vec3(1, 0, 0)));
        Assert.Equal(expected, list.Sum(i => i.Length), 6);
        Assert.Equal(b < inner ? 2 : 1, list.Count);
    }

    [Fact]
    public void Union_OverlappingSpheres_DoesNotDoubleCount()
    {
        var u = new Union(new Ellipsoid(Vec3.Zero, new Vec3(1, 1, 1)), new Ellipsoid(new Vec3(1, 0, 0), new Vec3(1, 1, 1)));
        var list = Chords.Of(u, Chords.MakeRay(new Vec3(-10, 0, 0), new Vec3(1, 0, 0)));
        Assert.Single(list);
        Assert.Equal(3.0, list[0].Length, 9);
        Assert.Equal(-1.0 + 10, list[0].TEnter, 9);
    }

    [Fact]
    public void Union_DisjointSolids_GiveTwoIntervals()
    {
        var u = new Union(new Ellipsoid(Vec3.Zero, new Vec3(1, 1, 1)), new Ellipsoid(new Vec3(5, 0, 0), new Vec3(1, 1, 1)));
        var list = Chords.Of(u, Chords.MakeRay(new Vec3(-10, 0, 0), new Vec3(1, 0, 0)));
        Assert.Equal(2, list.Count);
        Assert.Equal(4.0, list.Sum(i => i.Length), 9);
    }

    [Fact]
    public void Intersection_OfOverlappingSpheres_IsTheLens()
    {
        var x = new Intersection(new Ellipsoid(Vec3.Zero, new Vec3(1, 1, 1)), new Ellipsoid(new Vec3(1, 0, 0), new Vec3(1, 1, 1)));
        Assert.Equal(1.0, Chords.Length(x, Chords.MakeRay(new Vec3(-10, 0, 0), new Vec3(1, 0, 0))), 9); // x from 0 to 1
        Assert.True(x.Contains(new Vec3(0.5, 0, 0)));
        Assert.False(x.Contains(new Vec3(-0.5, 0, 0)));
        Assert.False(x.Bounds.IsEmpty);
        var far = new Intersection(new Ellipsoid(Vec3.Zero, new Vec3(1, 1, 1)), new Ellipsoid(new Vec3(9, 0, 0), new Vec3(1, 1, 1)));
        Assert.True(far.Bounds.IsEmpty);
        Assert.Empty(Chords.Of(far, Chords.MakeRay(new Vec3(-10, 0, 0), new Vec3(1, 0, 0))));
    }

    [Fact]
    public void Difference_BoxWithCylinderHole_SplitsTheChord()
    {
        var plate = new Difference(new Box(new Vec3(20, 20, 5)), new EllipticCylinder(4, 4, 50));
        var list = Chords.Of(plate, Chords.MakeRay(new Vec3(-99, 0, 0), new Vec3(1, 0, 0)));
        Assert.Equal(2, list.Count);
        Assert.Equal(32.0, list.Sum(i => i.Length), 6);
        Assert.Equal(new Vec3(-20, -20, -5), plate.Bounds.Min);
    }

    [Fact]
    public void IntervalOps_HandleTouchingAndEmptyLists()
    {
        var a = new List<Interval> { new(0, 1), new(2, 3) };
        var b = new List<Interval> { new(1, 2) };
        var u = new List<Interval>();
        IntervalOps.Union(a, b, u);
        Assert.Equal([new Interval(0, 3)], u);
        var x = new List<Interval>();
        IntervalOps.Intersection(a, b, x);
        Assert.Empty(x); // touching at a point gives nothing
        var d = new List<Interval>();
        IntervalOps.Difference(a, new List<Interval>(), d);
        Assert.Equal(a, d);
        var none = new List<Interval>();
        IntervalOps.Difference(new List<Interval>(), a, none);
        Assert.Empty(none);
    }
}
