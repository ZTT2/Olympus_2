using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using Olympus.Simulation.Phantoms.Voxel;
using Olympus_2.Data;

namespace Olympus_2.Services.SimRad;

/// <summary>
/// A voxel phantom file Sim Rad uses (D170, D178): its key and version, the file's name, SHA-256 and size, where it is downloaded
/// from, and its source and licence (shown in the findings).
/// </summary>
public sealed record SimRadPhantomFile(string Key, int Version, string FileName, string Sha256, long Bytes, Uri Url, string Source);

/// <summary>
/// Sim Rad's voxel phantoms (D178): kept in the data folder's <c>RealAnatomy/phantoms</c> (per installation, not synced, never in
/// git), downloaded on first use and SHA-256 checked. A study that finds its phantom missing starts the download in the background and
/// is imaged on the mesh anatomy meanwhile, so no order waits on a download. Loaded volumes stay in memory for the session.
/// </summary>
public sealed class SimRadVoxelPhantoms
{
    /// <summary>
    /// CQ500-CT-98's head (0.625 mm, GE, 120 kV), deblurred with the measured GE head MTF (D171), head holder stripped (D179), its own noise removed above the sulcal band (@6, D180, D182).
    /// The file name carries the version, so a newer one never overwrites an older file a test or validation still uses.
    /// </summary>
    public static readonly SimRadPhantomFile Head = new("cq500-ct-98-head", 6, "cq500-ct-98-head-6.ovox",
        "0a7c2ba435a340dd8d156246849e3f8bc95ba000a6154e35baddbb3def5770c0", 24_373_645,
        new Uri("https://github.com/ZTT2/olympus-data/releases/download/phantoms/cq500-ct-98-head-6.ovox"),
        "CQ500 (qure.ai) scan CT-98, CC BY-NC-SA 4.0");

    /// <summary>
    /// RSNA 2023 Abdominal Trauma (RATIC) patient 12358, series 11810 (41 M, 120 kV, portal-venous contrast, 0.8 mm; lower chest to upper
    /// thighs, arms up; no injury in RATIC's labels): supports stripped, NLM h 0.8 above 1.3 px, no deblur (@1, D208). At the hips the body
    /// reaches the source's field of view, so the flanks there are cut flat.
    /// </summary>
    // TODO(D208): upload ratic-12358-body-1.ovox to the ZTT2/olympus-data "phantoms" release (with its README row: source, RSNA
    // non-commercial research licence). Until then this URL answers 404 and the file is copied into <data folder>/RealAnatomy/phantoms by hand.
    public static readonly SimRadPhantomFile Body = new("ratic-12358-body", 1, "ratic-12358-body-1.ovox",
        "33a0ecfd58699cc6398bd1237989bab9a421228715b8ba72addb04a3eff8e852", 111_060_001,
        new Uri("https://github.com/ZTT2/olympus-data/releases/download/phantoms/ratic-12358-body-1.ovox"),
        "RSNA 2023 Abdominal Trauma Detection (RATIC) patient 12358, RSNA research agreement, non-commercial use");

    private static readonly ConcurrentDictionary<string, CtVoxelVolume> Loaded = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, Task<string?>> Downloads = new(StringComparer.OrdinalIgnoreCase); // locked on itself

    private readonly string _folder;
    private readonly HttpMessageHandler? _handler;

    /// <summary>Phantoms kept in <paramref name="folder"/>; <paramref name="handler"/> replaces the network (tests).</summary>
    public SimRadVoxelPhantoms(string folder, HttpMessageHandler? handler = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        _folder = Path.GetFullPath(folder);
        _handler = handler;
    }

    /// <summary>The current data folder's phantoms.</summary>
    public static SimRadVoxelPhantoms ForApp() => new(Path.Combine(GlobalConfig.appFolder, "RealAnatomy", "phantoms"));

    /// <summary>Where <paramref name="file"/> is kept.</summary>
    public string PathOf(SimRadPhantomFile file) => Path.Combine(_folder, file.FileName);

    /// <summary>
    /// The phantom if its file is here and intact, else null after starting its download in the background (once at a time), so a later
    /// study gets it.
    /// </summary>
    public CtVoxelVolume? LoadOrStartDownload(SimRadPhantomFile file)
    {
        CtVoxelVolume? volume = TryLoad(file);
        if (volume is null) StartDownload(file);
        return volume;
    }

    /// <summary>The phantom if its file is here and intact (a damaged or wrong file is ignored and logged), else null.</summary>
    public CtVoxelVolume? TryLoad(SimRadPhantomFile file)
    {
        ArgumentNullException.ThrowIfNull(file);
        string path = PathOf(file);
        if (Loaded.TryGetValue(path, out CtVoxelVolume? cached)) return cached;
        if (!File.Exists(path)) return null;
        try
        {
            using FileStream stream = File.OpenRead(path);
            if (!Convert.ToHexStringLower(SHA256.HashData(stream)).Equals(file.Sha256, StringComparison.OrdinalIgnoreCase))
            {
                LogService.Warn($"Sim Rad phantom {path} does not match {file.Key}@{file.Version}; it will be downloaded again");
                return null;
            }
            stream.Position = 0;
            CtVoxelVolume volume = OvoxFormat.Read(stream).Volume;
            if (volume.Key != file.Key || volume.Version != file.Version)
            {
                LogService.Warn($"Sim Rad phantom {path} holds {volume.KeyAtVersion}, not {file.Key}@{file.Version}");
                return null;
            }
            return Loaded.GetOrAdd(path, volume);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or System.Text.Json.JsonException)
        {
            LogService.Warn($"Sim Rad could not read the phantom {path}", e);
            return null;
        }
    }

    /// <summary>The running or new download of <paramref name="file"/>; a finished one is forgotten so a failure is retried next time.</summary>
    public Task<string?> StartDownload(SimRadPhantomFile file)
    {
        ArgumentNullException.ThrowIfNull(file);
        string path = PathOf(file);
        lock (Downloads)
        {
            if (Downloads.TryGetValue(path, out Task<string?>? running) && !running.IsCompleted) return running;
            Task<string?> task = Task.Run(async () =>
            {
                string? error = await DownloadAsync(file, CancellationToken.None).ConfigureAwait(false);
                if (error is not null) LogService.Warn($"Sim Rad phantom {file.Key}@{file.Version}: {error}");
                return error;
            });
            Downloads[path] = task;
            return task;
        }
    }

    /// <summary>
    /// Downloads <paramref name="file"/> to <see cref="PathOf"/>, checking its SHA-256. Returns null when done, else what went wrong
    /// (nothing is left half-written).
    /// </summary>
    public async Task<string?> DownloadAsync(SimRadPhantomFile file, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(file);
        string target = PathOf(file), part = target + ".part";
        try
        {
            Directory.CreateDirectory(_folder);
            using HttpClient http = _handler is null ? new HttpClient() : new HttpClient(_handler, disposeHandler: false);
            http.Timeout = TimeSpan.FromMinutes(30);
            using HttpResponseMessage response = await http.GetAsync(file.Url, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            await using (Stream source = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false))
            await using (FileStream output = File.Create(part))
            {
                var buffer = new byte[81920];
                int read;
                while ((read = await source.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
                {
                    await output.WriteAsync(buffer.AsMemory(0, read), ct).ConfigureAwait(false);
                    sha.AppendData(buffer, 0, read);
                }
            }
            if (!Convert.ToHexStringLower(sha.GetHashAndReset()).Equals(file.Sha256, StringComparison.OrdinalIgnoreCase))
            {
                TryDelete(part);
                return "the download did not match the expected phantom, so it was not kept";
            }
            File.Move(part, target, overwrite: true);
            Loaded.TryRemove(target, out _);
            return null;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            TryDelete(part);
            return "download stopped";
        }
        catch (Exception e) when (e is HttpRequestException or IOException or UnauthorizedAccessException or TaskCanceledException)
        {
            TryDelete(part);
            return "could not download the phantom: " + e.Message;
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path)) File.Delete(path);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
