using Olympus.Simulation.Geometry;

namespace Olympus.Simulation.Tests;

/// <summary>A ray with a zero direction vector has no chord through any solid, including one that contains its origin.</summary>
public class ZeroDirectionRayTests
{
    public static TheoryData<string, ISolid> InsideSolids => new()
    {
        { "ellipsoid", new Ellipsoid(Vec3.Zero, new Vec3(10, 8, 6)) },
        { "elliptic cylinder", new EllipticCylinder(10, 8, 6) },
        { "box", new Box(new Vec3(10, 8, 6)) },
    };

    [Theory]
    [MemberData(nameof(InsideSolids))]
    public void Zero_direction_from_an_interior_point_gives_no_interval(string name, ISolid solid)
    {
        Assert.True(solid.Contains(Vec3.Zero), name);
        Assert.Empty(Chords.Of(solid, new Ray(Vec3.Zero, Vec3.Zero)));
    }
}
