using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using FellowOakDicom;
using FellowOakDicom.Network;

namespace Olympus_2.Services.Dicom;

/// <summary>
/// The clinical AE title's receive path (phantomless QA, B4.06): fo-dicom by default writes every received instance to a temporary file
/// before <see cref="OnCStoreRequestAsync"/> sees it. On an association called by the clinical AE title the instance goes to a capped
/// memory stream instead, so no clinical image touches the disk. fo-dicom 5.2 keeps that stream in a private field (its overridable
/// method returns nothing), so it is set by reflection; if the field is ever missing the image is refused rather than written.
/// </summary>
internal sealed partial class DicomListenerService
{
    /// <summary>The largest clinical instance held in memory (a CT slice is about 0.5 MB; a multi-frame one is refused, not measured).</summary>
    internal const int MaxClinicalInstanceBytes = 32 * 1024 * 1024;

    /// <summary>The most images and series one association may send to the clinical AE title.</summary>
    internal const int MaxClinicalImagesPerAssociation = 2000, MaxClinicalSeriesPerAssociation = 50;

    /// <summary>fo-dicom's receive stream (<c>DicomService._dimseStream</c>); null when this fo-dicom has none.</summary>
    internal static readonly FieldInfo? ReceiveStreamField =
        typeof(DicomService).GetField("_dimseStream", BindingFlags.Instance | BindingFlags.NonPublic) is { } f && f.FieldType == typeof(Stream) ? f : null;

    private CappedMemoryStream? _clinicalStream;
    private int _clinicalImages;
    private readonly HashSet<string> _clinicalSeries = new(StringComparer.Ordinal);

    protected override void CreateCStoreReceiveStream(DicomFile file)
    {
        if (Owner is not { } owner || !owner.IsClinicalAe(Association?.CalledAE))
        {
            base.CreateCStoreReceiveStream(file);
            return;
        }
        if (ReceiveStreamField is null) throw new DicomNetworkException("This fo-dicom cannot receive into memory; the clinical image is refused.");
        var stream = new CappedMemoryStream(MaxClinicalInstanceBytes);
        file.Save(stream);
        ReceiveStreamField.SetValue(this, stream);
        _clinicalStream = stream;
    }

    protected override DicomFile GetCStoreDicomFile()
    {
        if (_clinicalStream is not { } stream) return base.GetCStoreDicomFile();
        _clinicalStream = null;
        stream.Seek(0, SeekOrigin.Begin);
        return DicomFile.Open(stream, FileReadOption.ReadAll);
    }

    /// <summary>Counts one clinical image of this association; false once it has sent more images or series than it may.</summary>
    private bool CountClinical(DicomDataset dataset)
    {
        var series = dataset.GetSingleValueOrDefault(DicomTag.SeriesInstanceUID, string.Empty).Trim();
        if (++_clinicalImages > MaxClinicalImagesPerAssociation) return false;
        return _clinicalSeries.Contains(series) || (_clinicalSeries.Count < MaxClinicalSeriesPerAssociation && _clinicalSeries.Add(series));
    }

    /// <summary>A memory stream that refuses to grow past its cap (a sender cannot fill the computer's memory).</summary>
    internal sealed class CappedMemoryStream(int cap) : MemoryStream
    {
        public override void Write(byte[] buffer, int offset, int count)
        {
            Check(count);
            base.Write(buffer, offset, count);
        }

        public override void Write(ReadOnlySpan<byte> buffer)
        {
            Check(buffer.Length);
            base.Write(buffer);
        }

        public override void WriteByte(byte value)
        {
            Check(1);
            base.WriteByte(value);
        }

        public override System.Threading.Tasks.Task WriteAsync(byte[] buffer, int offset, int count, System.Threading.CancellationToken cancellationToken)
        {
            Check(count);
            return base.WriteAsync(buffer, offset, count, cancellationToken);
        }

        public override System.Threading.Tasks.ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, System.Threading.CancellationToken cancellationToken = default)
        {
            Check(buffer.Length);
            return base.WriteAsync(buffer, cancellationToken);
        }

        private void Check(int count)
        {
            if (Position + count > cap) throw new IOException($"A clinical image is larger than {cap / (1024 * 1024)} MB; it is refused.");
        }
    }
}
