using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using FellowOakDicom;
using FellowOakDicom.Network;

namespace Olympus_2.Services.Dicom;

/// <summary>The listener's storing of received images and the "series settled" timers.</summary>
public sealed partial class DicomListener
{
    /// <summary>The longest file or folder name made from a UID (a UID has at most 64 characters).</summary>
    private const int MaximumNameLength = 64;

    /// <summary>
    /// Stores one received image: written to a temporary file in the import folder's <see cref="IncomingFolderName"/> folder, then
    /// moved to <c>&lt;series UID&gt;/&lt;SOP instance UID&gt;.dcm</c> (an image sent again replaces the earlier copy). Returns the
    /// status for the C-STORE response: Success, or ProcessingFailure when the file could not be written (logged).
    /// </summary>
    internal async Task<DicomStatus> StoreAsync(DicomFile file, string? requestSopInstanceUid, string? callingAe)
    {
        var root = ImportFolder;
        var dataset = file.Dataset;
        var seriesUid = dataset.GetSingleValueOrDefault(DicomTag.SeriesInstanceUID, string.Empty).Trim();
        var sopUid = dataset.GetSingleValueOrDefault(DicomTag.SOPInstanceUID, requestSopInstanceUid ?? string.Empty).Trim();
        var seriesFolder = Path.Combine(root, SafeName(seriesUid, "Unknown series"));
        var target = Path.Combine(seriesFolder, SafeName(sopUid, Guid.NewGuid().ToString("N")) + ".dcm");
        var incoming = Path.Combine(root, IncomingFolderName);
        var temp = Path.Combine(incoming, Guid.NewGuid().ToString("N") + ".part");
        try
        {
            Directory.CreateDirectory(incoming);
            Directory.CreateDirectory(seriesFolder);
            await file.SaveAsync(temp).ConfigureAwait(false);
            File.Move(temp, target, overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or DicomException or NotSupportedException)
        {
            Interlocked.Increment(ref _instancesFailed);
            LogService.Error($"DICOM listener: could not store an image of series {seriesUid} in {root}", e);
            Cleanup.TryDeleteFile(temp, "a DICOM listener temporary file");
            RaiseStateChanged();
            return DicomStatus.ProcessingFailure;
        }

        Interlocked.Increment(ref _instancesReceived);
        lock (_gate) _lastReceivedAt = DateTime.Now;
        var received = new DicomInstanceReceived(target, seriesUid, seriesFolder, (callingAe ?? string.Empty).Trim());
        Raise(InstanceReceived, h => h(received));
        RaiseStateChanged();
        Touch(seriesFolder, seriesUid);
        return DicomStatus.Success;
    }

    /// <summary>
    /// A file or folder name made from a UID: letters, digits, '.', '-' and '_' are kept, anything else becomes '_'; names that are
    /// empty, only dots, or reserved fall back to <paramref name="fallback"/>; at most 64 characters.
    /// </summary>
    internal static string SafeName(string? value, string fallback)
    {
        var text = (value ?? string.Empty).Trim();
        var builder = new StringBuilder(Math.Min(text.Length, MaximumNameLength));
        foreach (var c in text)
        {
            if (builder.Length == MaximumNameLength) break;
            builder.Append(char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '_' ? c : '_');
        }
        var name = builder.ToString().TrimEnd('.', ' ');
        if (name.Length == 0 || name.All(c => c == '.' || c == '_') || IsReserved(name)) return fallback;
        return name;
    }

    private static readonly HashSet<string> ReservedNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
    };

    private static bool IsReserved(string name) => ReservedNames.Contains(name.Split('.')[0]) || name == IncomingFolderName;

    /// <summary>A new image of the series: (re)starts its quiet-time timer.</summary>
    private void Touch(string seriesFolder, string seriesUid)
    {
        lock (_settling)
        {
            if (!_settling.TryGetValue(seriesFolder, out var entry))
            {
                entry = new Settling(seriesFolder, seriesUid);
                _settling[seriesFolder] = entry;
                entry.Timer = new Timer(OnSettleTimer, entry, Timeout.Infinite, Timeout.Infinite);
            }
            entry.Count++;
            entry.LastTicks = Stopwatch.GetTimestamp();
            entry.Timer?.Change(SettleDelay, Timeout.InfiniteTimeSpan);
        }
    }

    private void OnSettleTimer(object? state)
    {
        if (state is not Settling entry) return;
        lock (_settling)
        {
            if (!_settling.TryGetValue(entry.Folder, out var current) || !ReferenceEquals(current, entry)) return;
            // An image that arrived just as the timer fired: wait out the rest of the quiet time.
            var quiet = Stopwatch.GetElapsedTime(entry.LastTicks);
            if (quiet < SettleDelay)
            {
                entry.Timer?.Change(SettleDelay - quiet, Timeout.InfiniteTimeSpan);
                return;
            }
            _settling.Remove(entry.Folder);
            entry.Timer?.Dispose();
        }
        RaiseSettled(entry);
    }

    /// <summary>Settles every series still waiting (the listener stopped or restarted).</summary>
    private void FlushSettling()
    {
        List<Settling> pending;
        lock (_settling)
        {
            pending = _settling.Values.ToList();
            _settling.Clear();
            foreach (var entry in pending) entry.Timer?.Dispose();
        }
        foreach (var entry in pending) RaiseSettled(entry);
    }

    private void RaiseSettled(Settling entry)
    {
        var settled = new DicomSeriesSettled(entry.Folder, entry.SeriesUid, entry.Count);
        LogService.Info($"DICOM listener: series {entry.SeriesUid} settled with {entry.Count} image(s) in {entry.Folder}");
        Raise(SeriesSettled, h => h(settled));
    }
}
