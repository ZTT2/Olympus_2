using Olympus.Simulation.Geometry;
using Olympus.Simulation.Geometry.Scanner;

namespace Olympus.Simulation.Tests;

/// <summary>The patient poses in the scanner (D254): proper rotations that put the right side of the body down.</summary>
public class ScannerPoseTests
{
    private static readonly Vec3 Left = new(1, 0, 0), Posterior = new(0, 1, 0), Head = new(0, 0, 1);
    private static readonly Vec3 Down = new(0, 1, 0), IntoGantry = new(0, 0, 1);

    private static void Same(Vec3 expected, Vec3 actual)
    {
        Assert.Equal(expected.X, actual.X, 9);
        Assert.Equal(expected.Y, actual.Y, 9);
        Assert.Equal(expected.Z, actual.Z, 9);
    }

    public static TheoryData<ScannerPatientPosition> All() => new(ScannerPatientPositions.All);

    [Theory]
    [MemberData(nameof(All))]
    public void Every_pose_is_a_rotation_not_a_mirror(ScannerPatientPosition p)
    {
        var t = ScannerPose.ToScanner(p);
        var x = t.TransformVector(Left); var y = t.TransformVector(Posterior); var z = t.TransformVector(Head);
        var det = x.X * (y.Y * z.Z - y.Z * z.Y) - x.Y * (y.X * z.Z - y.Z * z.X) + x.Z * (y.X * z.Y - y.Y * z.X);
        Assert.Equal(1, det, 9);
        var back = ScannerPose.ToPatient(p).TransformVector(t.TransformVector(new Vec3(0.3, -2, 5)));
        Same(new Vec3(0.3, -2, 5), back);
    }

    [Theory]
    [InlineData(ScannerPatientPosition.Hfs, true, true)]
    [InlineData(ScannerPatientPosition.Hfp, false, true)]
    [InlineData(ScannerPatientPosition.Ffs, true, false)]
    [InlineData(ScannerPatientPosition.Ffp, false, false)]
    public void Supine_backs_go_down_and_head_first_heads_go_in(ScannerPatientPosition p, bool supine, bool headFirst)
    {
        var t = ScannerPose.ToScanner(p);
        Same(supine ? Down : new Vec3(0, -1, 0), t.TransformVector(Posterior));
        Same(headFirst ? IntoGantry : new Vec3(0, 0, -1), t.TransformVector(Head));
    }

    [Fact]
    public void Decubitus_left_lies_on_the_left_side_and_right_on_the_right()
    {
        Same(Down, ScannerPose.ToScanner(ScannerPatientPosition.Hfdl).TransformVector(Left));
        Same(Down, ScannerPose.ToScanner(ScannerPatientPosition.Hfdr).TransformVector(new Vec3(-1, 0, 0)));
        Same(IntoGantry, ScannerPose.ToScanner(ScannerPatientPosition.Hfdl).TransformVector(Head));
    }
}
