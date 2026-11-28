using Olympus.Simulation.Io;
using Olympus.Simulation.Pipeline;

namespace Olympus.Simulation.Tests;

/// <summary>WP-50 A10-05: an element count larger than the payload that is left is a damaged file (InvalidDataException), never an allocation.</summary>
public class StageResultFormatBoundsTests
{
    private const int HeaderBytes = 56;

    private static byte[] CalibrationFile()
    {
        var stream = new MemoryStream();
        StageResultFormat.Write(stream, new ScatterKernelCalibration([new RotationKernelTable(1.5, "table", 0.9)]));
        return stream.ToArray();
    }

    [Fact]
    public void A_valid_file_still_reads()
    {
        object back = StageResultFormat.Read(new MemoryStream(CalibrationFile()));
        Assert.Single(Assert.IsType<ScatterKernelCalibration>(back).Rotations);
    }

    [Theory]
    [InlineData(1_000_000)]
    [InlineData(int.MaxValue - 2000)]
    public void A_count_that_exceeds_the_payload_is_reported_as_damaged(int count)
    {
        byte[] file = CalibrationFile();
        BitConverter.TryWriteBytes(file.AsSpan(HeaderBytes), count); // the rotation count is the first payload field
        Assert.Throws<InvalidDataException>(() => StageResultFormat.Read(new MemoryStream(file)));
    }
}
