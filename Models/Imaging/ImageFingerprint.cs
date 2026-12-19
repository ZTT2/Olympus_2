using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using FellowOakDicom;
using FellowOakDicom.Imaging;

namespace Olympus_2.Models.Imaging;

/// <summary>
/// What identifies one DICOM image file for the recycled image guard (B4.13): a SHA-256 of its pixel data and a SHA-256 of its
/// SOP Instance UID (the UID itself is never stored, like <c>SourceUidHash</c>). Exact matches only: no perceptual hashing, so a
/// re-windowed, resized or re-compressed copy is not found. The pixel hash covers the frames as stored in the file (compressed
/// bytes stay compressed), taken from the original before any black-out.
/// </summary>
/// <param name="PixelSha256">Lower-case hex SHA-256 of the pixel data; null when the file has none.</param>
/// <param name="SopUidHash">Lower-case hex SHA-256 of the SOP Instance UID; null when the file has none.</param>
public sealed record ImageFingerprint(string? PixelSha256, string? SopUidHash)
{
    public bool IsEmpty => PixelSha256 is null && SopUidHash is null;

    /// <summary>The fingerprint of an opened dataset; never throws for a dataset without pixel data.</summary>
    public static ImageFingerprint Of(DicomDataset dataset)
    {
        string? pixel = null;
        if (dataset.Contains(DicomTag.PixelData))
        {
            try
            {
                var data = DicomPixelData.Create(dataset);
                using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                for (var i = 0; i < data.NumberOfFrames; i++) sha.AppendData(data.GetFrame(i).Data);
                pixel = Convert.ToHexString(sha.GetHashAndReset()).ToLowerInvariant();
            }
            catch (Exception e) when (e is DicomDataException or InvalidOperationException or ArgumentException)
            {
                pixel = null;   // unreadable pixel data: the SOP UID can still match
            }
        }
        var uid = dataset.TryGetSingleValue(DicomTag.SOPInstanceUID, out string sop) ? sop : null;
        return new ImageFingerprint(pixel, HashUid(uid));
    }

    /// <summary>The fingerprint of a DICOM file on disk; an empty one when it can't be read (the guard is a hint, never a reason to stop a save).</summary>
    public static ImageFingerprint OfFile(string path)
    {
        try { return Of(DicomFile.Open(path, FileReadOption.ReadAll).Dataset); }
        catch (Exception e) when (e is IOException or DicomFileException or UnauthorizedAccessException)
        {
            return new ImageFingerprint(null, null);
        }
    }

    /// <summary>SHA-256 (lower-case hex) of a SOP Instance UID; null when blank.</summary>
    public static string? HashUid(string? uid) =>
        string.IsNullOrWhiteSpace(uid) ? null : Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(uid.Trim()))).ToLowerInvariant();
}
