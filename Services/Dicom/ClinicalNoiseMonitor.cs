using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using FellowOakDicom;
using Olympus_2.Models;
using Olympus_2.Models.Imaging;

namespace Olympus_2.Services.Dicom;

/// <summary>
/// Phantomless QA (glossary: Clinical image noise, B4.06): measures the global noise level of clinical CT series as the DICOM listener
/// receives them on its clinical AE title. Each image is decoded in memory, its local SDs are added to the series' histogram and the
/// image is dropped: nothing is written to disk. When a series has had no new image for <see cref="SettleDelay"/>, its noise level (the
/// mode of the histogram, Christianson et al. 2015) is stored with the unit, date, protocol, kVp, CTDIvol, slice thickness and kernel.
/// Only units turned on for it are measured (opt-in, off by default); images of any other unit are acknowledged and dropped. Only
/// original axial CT images count (no localiser, no reformat). Thread-safe: images arrive on network threads.
/// </summary>
public sealed class ClinicalNoiseMonitor : IDisposable
{
    /// <summary>How long a series must go without a new image before it is measured.</summary>
    public static readonly TimeSpan DefaultSettleDelay = TimeSpan.FromSeconds(20);

    /// <summary>The fewest images a series needs to be stored (a few slices give too few samples to trust the mode).</summary>
    public const int MinImages = 5;

    /// <summary>The most series waiting to settle at once (all senders); images of a further series are dropped.</summary>
    public const int MaxPendingSeries = 50;

    /// <summary>The most images waiting in unsettled series at once (all senders); further images are dropped.</summary>
    public const int MaxPendingImages = 2000;

    /// <summary>How long the list of monitored units is kept before it is read again.</summary>
    private static readonly TimeSpan UnitCacheTime = TimeSpan.FromSeconds(60);

    private const string CtImageStorage = "1.2.840.10008.5.1.4.1.1.2";
    private const string EnhancedCtImageStorage = "1.2.840.10008.5.1.4.1.1.2.1";

    private readonly Lock _gate = new();
    private readonly Dictionary<string, Pending> _pending = new(StringComparer.Ordinal);
    private readonly Func<string?, string?, int?> _unitFor;
    private readonly Func<ClinicalNoiseSeries, bool> _store;
    private readonly Timer _sweep;
    private List<Units>? _units;
    private DateTime _unitsReadAt;

    /// <summary>The app's monitor, fed by <see cref="DicomListener.Shared"/>.</summary>
    public static ClinicalNoiseMonitor Shared { get; } = new(null, null);

    /// <param name="unitFor">The monitored unit a device serial and station name belong to, or null; null uses the database.</param>
    /// <param name="store">Stores a measured series; null uses <see cref="ClinicalNoiseStore.Add"/>.</param>
    internal ClinicalNoiseMonitor(Func<string?, string?, int?>? unitFor, Func<ClinicalNoiseSeries, bool>? store)
    {
        _unitFor = unitFor ?? MonitoredUnitFor;
        _store = store ?? ClinicalNoiseStore.Add;
        _sweep = new Timer(_ => Sweep(DateTime.UtcNow), null, Timeout.Infinite, Timeout.Infinite);
    }

    /// <summary>How long a series must be quiet before it is measured (tests shorten it).</summary>
    public TimeSpan SettleDelay { get; set; } = DefaultSettleDelay;

    /// <summary>The method every series is measured with.</summary>
    public NoiseMethod Method { get; init; } = NoiseMethod.Default;

    /// <summary>Series measured and stored since the app started.</summary>
    public int SeriesStored => Volatile.Read(ref _seriesStored);

    /// <summary>Images received on the clinical AE title and dropped (not CT, not axial, no monitored unit, not decodable).</summary>
    public int ImagesSkipped => Volatile.Read(ref _imagesSkipped);

    private int _seriesStored, _imagesSkipped, _pendingImages;

    /// <summary>Series waiting to settle.</summary>
    public int PendingSeries
    {
        get { lock (_gate) return _pending.Count; }
    }

    /// <summary>
    /// Adds one received image. Returns true when it was measured (its series is waiting to settle), false when it was dropped. Never
    /// throws on a bad image: the sender is always answered Success, because the image is not wanted for anything else.
    /// </summary>
    public bool Receive(DicomDataset dataset)
    {
        ArgumentNullException.ThrowIfNull(dataset);
        try
        {
            if (Skip(dataset) is not null) return Dropped();
            var seriesUid = dataset.GetSingleValueOrDefault(DicomTag.SeriesInstanceUID, string.Empty).Trim();
            if (seriesUid.Length == 0) return Dropped();
            Pending? entry;
            lock (_gate) _pending.TryGetValue(seriesUid, out entry);
            if (entry is null)
            {
                var unit = _unitFor(Text(dataset, DicomTag.DeviceSerialNumber), Text(dataset, DicomTag.StationName));
                if (unit is null) return Dropped();
                entry = new Pending(unit.Value, Header(dataset), new NoiseHistogram(Method.BinHu));
            }
            var frame = DicomPixelLoader.LoadFromDataset(dataset);
            if (frame.Units != "HU" || frame.Rgb is not null) return Dropped();
            double pixel = ((frame.RowSpacingMm ?? 0) + (frame.ColumnSpacingMm ?? 0)) / 2;
            lock (_gate)
            {
                if (_pendingImages >= MaxPendingImages || (!_pending.ContainsKey(seriesUid) && _pending.Count >= MaxPendingSeries)) return Dropped();
                entry = _pending.TryAdd(seriesUid, entry) ? entry : _pending[seriesUid];
                _pendingImages++;
                GlobalNoiseLevel.AddImage(frame.Values, frame.Width, frame.Height, pixel, Method, entry.Histogram);
                entry.Images++;
                entry.LastAt = DateTime.UtcNow;
                if (_pending.Count == 1) _sweep.Change(TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1));
            }
            return true;
        }
        catch (Exception e) when (e is DicomException or DicomPixelException or InvalidOperationException or ArgumentException
                                       or IndexOutOfRangeException or OverflowException or FormatException or NotSupportedException)
        {
            LogService.Warn("Clinical image noise: an image could not be measured", e);
            return Dropped();
        }
    }

    /// <summary>Why an image is not measured, or null when it is: CT, original, axial, one frame.</summary>
    internal static string? Skip(DicomDataset dataset)
    {
        var sopClass = dataset.GetSingleValueOrDefault(DicomTag.SOPClassUID, string.Empty).Trim();
        if (sopClass is not (CtImageStorage or EnhancedCtImageStorage) && !string.Equals(Text(dataset, DicomTag.Modality), "CT", StringComparison.OrdinalIgnoreCase))
            return "not CT";
        if (dataset.TryGetValues<string>(DicomTag.ImageType, out var type) && type is { Length: > 0 })
        {
            var values = type.Select(t => (t ?? string.Empty).Trim().ToUpperInvariant()).ToArray();
            if (values[0] != "ORIGINAL") return "derived";
            if (values.Contains("LOCALIZER")) return "localiser";
        }
        if (!dataset.TryGetValues<double>(DicomTag.ImageOrientationPatient, out var o) || o is not { Length: 6 }) return "no orientation";
        double nz = o[0] * o[4] - o[1] * o[3];
        if (Math.Abs(nz) < 0.95) return "not axial";
        if (dataset.GetSingleValueOrDefault(DicomTag.NumberOfFrames, 1) > 1) return "multi-frame";
        return null;
    }

    /// <summary>Measures and stores every series quiet for <see cref="SettleDelay"/>; <paramref name="all"/> measures every waiting series.</summary>
    internal void Sweep(DateTime nowUtc, bool all = false)
    {
        List<Pending> due;
        lock (_gate)
        {
            var keys = _pending.Where(p => all || nowUtc - p.Value.LastAt >= SettleDelay).Select(p => p.Key).ToList();
            due = keys.Select(k => _pending[k] with { SeriesUid = k }).ToList();
            foreach (var k in keys) _pending.Remove(k);
            _pendingImages -= due.Sum(p => p.Images);
            if (_pending.Count == 0) _sweep.Change(Timeout.Infinite, Timeout.Infinite);
        }
        foreach (var series in due)
        {
            if (Measure(series, Method, DateTime.UtcNow) is not { } row) continue;
            try
            {
                if (_store(row)) Interlocked.Increment(ref _seriesStored);
            }
            catch (Exception e) when (e is Microsoft.Data.Sqlite.SqliteException or InvalidOperationException or UnauthorizedAccessException)
            {
                LogService.Error("Clinical image noise: a measured series could not be stored", e);
            }
        }
    }

    /// <summary>Measures every waiting series now (the listener stops, the app exits).</summary>
    public void Flush() => Sweep(DateTime.UtcNow, all: true);

    public void Dispose()
    {
        Flush();
        _sweep.Dispose();
    }

    /// <summary>The stored row of a settled series, or null when it has too few images or too few soft-tissue samples.</summary>
    internal static ClinicalNoiseSeries? Measure(Pending series, NoiseMethod method, DateTime receivedUtc)
    {
        if (series.Images < MinImages || series.Histogram.Mode() is not { } noise) return null;
        var h = series.Header;
        return new ClinicalNoiseSeries
        {
            UnitId = series.UnitId, SeriesDate = h.Date ?? receivedUtc.ToLocalTime().Date, SeriesUidHash = ClinicalNoiseStore.Hash(series.SeriesUid)!,
            Protocol = h.Protocol, Kvp = h.Kvp, CtdivolMgy = h.Ctdivol, SliceThicknessMm = h.Thickness, Kernel = h.Kernel,
            ImageCount = series.Images, NoiseHu = Math.Round(noise, 2), Method = method.Key, ReceivedDate = receivedUtc,
        };
    }

    private bool Dropped()
    {
        Interlocked.Increment(ref _imagesSkipped);
        return false;
    }

    /// <summary>The header values kept with a series: never the patient's name, ID, birth date or accession number.</summary>
    internal static SeriesHeader Header(DicomDataset ds)
    {
        // Protocol Name only: a Series Description is free text that sites sometimes fill with patient details.
        var protocol = Cap(Text(ds, DicomTag.ProtocolName));
        var date = Text(ds, DicomTag.SeriesDate) ?? Text(ds, DicomTag.StudyDate);
        DateTime? day = DateTime.TryParseExact(date, "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;
        string? kernel = ds.TryGetValues<string>(DicomTag.ConvolutionKernel, out var k) && k is { Length: > 0 }
            ? string.Join(" ", k.Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x.Trim()))
            : null;
        return new SeriesHeader(day, protocol, Number(ds, DicomTag.KVP), Number(ds, DicomTag.CTDIvol), Number(ds, DicomTag.SliceThickness),
            string.IsNullOrEmpty(kernel) ? null : Cap(kernel));
    }

    private static string? Cap(string? text) => text is { Length: > 64 } ? text[..64] : text;

    private static string? Text(DicomDataset ds, DicomTag tag) =>
        ds.TryGetString(tag, out var s) && !string.IsNullOrWhiteSpace(s) ? s.Trim() : null;

    private static double? Number(DicomDataset ds, DicomTag tag) =>
        double.TryParse(Text(ds, tag), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && double.IsFinite(v) ? v : null;

    /// <summary>The monitored unit a series comes from (Device Serial Number, then Station Name; <see cref="SeriesUnitCheck.BestMatch"/>).</summary>
    private int? MonitoredUnitFor(string? serial, string? station)
    {
        List<Units> units;
        lock (_gate)
        {
            if (_units is null || DateTime.UtcNow - _unitsReadAt > UnitCacheTime)
            {
                _units = ClinicalNoiseStore.MonitoredUnits().Select(EquipmentManager.GetUnit).OfType<Units>().ToList();
                _unitsReadAt = DateTime.UtcNow;
            }
            units = _units;
        }
        return SeriesUnitCheck.BestMatch(serial, station, units)?.id;
    }

    /// <summary>Forgets the cached list of monitored units (a unit was turned on or off).</summary>
    public void UnitsChanged()
    {
        lock (_gate) _units = null;
    }

    internal sealed record SeriesHeader(DateTime? Date, string? Protocol, double? Kvp, double? Ctdivol, double? Thickness, string? Kernel);

    internal sealed record Pending(int UnitId, SeriesHeader Header, NoiseHistogram Histogram)
    {
        public int Images { get; set; }
        public DateTime LastAt { get; set; }
        public string SeriesUid { get; init; } = string.Empty;
    }
}
