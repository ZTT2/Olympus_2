using System.Buffers.Binary;
using System.Text;
using Olympus.Simulation.Io;
using Olympus.Simulation.Physics.Ct;

namespace Olympus.Simulation.Tests;

public class OsimTests
{
    [Fact]
    public void A_sinogram_round_trips_through_a_file_in_its_own_row_view_channel_order()
    {
        var s = new Sinogram([-2.5, 0.0, 2.5], 4, 5);
        for (int row = 0; row < 3; row++)
            for (int view = 0; view < 4; view++)
                for (int ch = 0; ch < 5; ch++)
                    s.Values[s.Index(row, view, ch)] = row * 100 + view * 10 + ch;
        OsimData d = OsimData.FromSinogram(s, "{}");
        Assert.Equal((4, 3, 5), (d.Views, d.Rows, d.Channels));
        // No transposition: the payload is the sinogram's own flat order (row, then view, then channel).
        Assert.Equal(s.Values, d.Sinogram);
        Assert.NotSame(s.Values, d.Sinogram);
        Sinogram back = OsimReader.Read(new MemoryStream(Bytes(d))).ToSinogram(s.RowZMm);
        Assert.Equal(s.RowZMm, back.RowZMm);
        Assert.Equal((s.Views, s.Channels), (back.Views, back.Channels));
        Assert.Equal(s.Values, back.Values);
        Assert.Equal(213f, back[2, 1, 3]);
        Assert.Throws<ArgumentException>(() => d.ToSinogram([0.0]));
    }

    private static OsimData Sample() =>
        new(3, 2, 4, "{\"unit\":\"test\"}", Enumerable.Range(0, 24).Select(i => i * 0.25f - 1f).ToArray());

    private static byte[] Bytes(OsimData d)
    {
        using var ms = new MemoryStream();
        OsimWriter.Write(ms, d);
        return ms.ToArray();
    }

    private static OsimFormatException Refused(byte[] file, bool seekable = true)
    {
        Stream s = seekable ? new MemoryStream(file) : new NonSeekable(file);
        return Assert.Throws<OsimFormatException>(() => OsimReader.Read(s));
    }

    /// <summary>A header with the given fields and correct checksums, followed by <paramref name="body"/>.</summary>
    private static byte[] Craft(uint metadataLength, uint views, uint rows, uint channels, ulong payload, ushort version = 1, byte[]? body = null)
    {
        var h = new byte[OsimFormat.HeaderSize];
        OsimFormat.Magic.CopyTo(h, 0);
        BinaryPrimitives.WriteUInt16LittleEndian(h.AsSpan(8), version);
        BinaryPrimitives.WriteUInt32LittleEndian(h.AsSpan(12), metadataLength);
        BinaryPrimitives.WriteUInt32LittleEndian(h.AsSpan(16), views);
        BinaryPrimitives.WriteUInt32LittleEndian(h.AsSpan(20), rows);
        BinaryPrimitives.WriteUInt32LittleEndian(h.AsSpan(24), channels);
        BinaryPrimitives.WriteUInt64LittleEndian(h.AsSpan(28), payload);
        BinaryPrimitives.WriteUInt32LittleEndian(h.AsSpan(36), OsimFormat.Crc32(Array.Empty<byte>()));
        BinaryPrimitives.WriteUInt32LittleEndian(h.AsSpan(40), OsimFormat.Crc32(h.AsSpan(0, 40)));
        return body is null ? h : h.Concat(body).ToArray();
    }

    private sealed class NonSeekable(byte[] data) : MemoryStream(data)
    {
        public override bool CanSeek => false;
    }

    [Fact]
    public void Crc32_matches_the_standard_check_value() =>
        Assert.Equal(0xCBF43926u, OsimFormat.Crc32(Encoding.ASCII.GetBytes("123456789")));

    [Fact]
    public void Round_trip_keeps_dimensions_metadata_and_every_sample()
    {
        var d = Sample();
        var back = OsimReader.Read(new MemoryStream(Bytes(d)));
        Assert.Equal((3, 2, 4), (back.Views, back.Rows, back.Channels));
        Assert.Equal(d.MetadataJson, back.MetadataJson);
        Assert.Equal(d.Sinogram, back.Sinogram);
    }

    [Fact]
    public void Round_trip_works_on_a_stream_that_cannot_seek_and_across_chunks()
    {
        var big = new OsimData(5, 4, 2000, "{}", Enumerable.Range(0, 5 * 4 * 2000).Select(i => (float)Math.Sin(i)).ToArray());
        var back = OsimReader.Read(new NonSeekable(Bytes(big)));
        Assert.Equal(big.Sinogram, back.Sinogram);
    }

    [Fact]
    public void Truncated_file_is_refused()
    {
        var file = Bytes(Sample());
        Assert.Contains("truncated", Refused(file[..^5]).Message);
        Assert.Contains("truncated", Refused(file[..^5], seekable: false).Message);
        Assert.Contains("truncated", Refused(file[..20]).Message);
    }

    [Fact]
    public void Wrong_magic_is_refused()
    {
        var file = Bytes(Sample());
        file[1] = (byte)'X';
        Assert.Contains("not a .osim", Refused(file).Message);
    }

    [Fact]
    public void Newer_version_is_refused_with_an_update_hint()
    {
        var msg = Refused(Craft(0, 1, 1, 1, 4, version: 2, body: new byte[4])).Message;
        Assert.Contains("version 2", msg);
        Assert.Contains("Update", msg);
    }

    [Fact]
    public void Bad_header_crc_is_refused()
    {
        var file = Bytes(Sample());
        file[17] ^= 0x01;   // a dimension byte changed after the checksum was written
        Assert.Contains("header checksum", Refused(file).Message);
    }

    [Fact]
    public void Bad_metadata_crc_is_refused()
    {
        var file = Bytes(Sample());
        file[OsimFormat.HeaderSize + 2] ^= 0x01;
        Assert.Contains("metadata checksum", Refused(file).Message);
    }

    [Theory]
    [InlineData(0u, 1u, 1u)]
    [InlineData(200_001u, 1u, 1u)]
    [InlineData(1u, 4_097u, 1u)]
    [InlineData(1u, 1u, 16_385u)]
    [InlineData(uint.MaxValue, uint.MaxValue, uint.MaxValue)]
    public void Dimensions_outside_the_caps_are_refused_before_any_allocation(uint views, uint rows, uint channels)
    {
        var e = Refused(Craft(0, views, rows, channels, 0));
        Assert.Contains("outside", e.Message);
    }

    [Fact]
    public void Payload_over_the_size_cap_is_refused_even_when_each_dimension_is_allowed()
    {
        // 100 000 x 1 000 x 1 000 x 4 bytes = 400 GB: every factor is within its own cap.
        var e = Refused(Craft(0, 100_000, 1_000, 1_000, 400_000_000_000UL));
        Assert.Contains("limit", e.Message);
    }

    [Fact]
    public void Metadata_over_the_cap_is_refused()
    {
        var e = Refused(Craft((uint)OsimFormat.MaxMetadataBytes + 1, 1, 1, 1, 4));
        Assert.Contains("metadata length", e.Message);
    }

    [Fact]
    public void Declared_payload_that_disagrees_with_the_dimensions_is_refused()
    {
        var e = Refused(Craft(0, 2, 2, 2, 100, body: new byte[100]));
        Assert.Contains("does not match", e.Message);
    }

    [Fact]
    public void Declared_length_that_the_file_does_not_hold_is_refused_for_both_directions()
    {
        // Header declares 1 x 1 x 4 = 16 bytes.
        Assert.Contains("truncated", Refused(Craft(0, 1, 1, 4, 16, body: new byte[10])).Message);
        Assert.Contains("longer", Refused(Craft(0, 1, 1, 4, 16, body: new byte[20])).Message);
        Assert.Contains("longer", Refused(Craft(0, 1, 1, 4, 16, body: new byte[20]), seekable: false).Message);
    }

    [Fact]
    public void Writer_refuses_a_sinogram_that_does_not_match_its_dimensions()
    {
        var e = Assert.Throws<OsimFormatException>(() => OsimWriter.Write(new MemoryStream(), new OsimData(2, 2, 2, "{}", new float[7])));
        Assert.Contains("declared", e.Message);
    }
}
