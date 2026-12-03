using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using Olympus.Simulation.Physics.Mr;
using Olympus_2.Data;

namespace Olympus_2.Services.SimRad;

/// <summary>
/// The brain Sim Rad MR images (D183): BrainWeb's anatomical model of normal subject 04 (Aubert-Broche et al., IEEE Trans Med Imaging
/// 2006;25:1410-1416), eleven fuzzy tissue files kept in the data folder's <c>RealAnatomy/brain</c> (per installation, not synced,
/// never in git). Missing files are downloaded on first use from BrainWeb itself (McGill BIC, the files' own source, so Olympus hosts
/// nothing) and SHA-256 checked; until they are all here an MR order has no images, and a later order gets them.
/// </summary>
public sealed class SimRadBrainWeb
{
    /// <summary>The subject imaged (the one the MR physics tests use).</summary>
    public const string Subject = "04";

    /// <summary>Shown in the findings.</summary>
    public const string Source = "BrainWeb normal subject 04 (McGill BIC; Aubert-Broche et al. 2006)";

    /// <summary>BrainWeb's download address for one file (raw 16-bit, gzip'd), as BrainWeb's own download form builds it.</summary>
    public static Uri UrlOf(string fileStem) => new(
        "https://brainweb.bic.mni.mcgill.ca/cgi/brainweb1/?do_download_alias=" + fileStem +
        "&format_value=raw_short&zip_value=gnuzip&download_for_real=%5BStart+download%21%5D");

    /// <summary>Subject 04's class files, SHA-256 and size as downloaded from BrainWeb on 2026-12-03 (a re-download gave the same bytes).</summary>
    public static IReadOnlyList<SimRadPhantomFile> SubjectFiles { get; } = new (string Class, long Bytes, string Sha256)[]
    {
        ("csf", 9_671_367, "d0e4caab31561b8af3dd943f4591148b853f0c7fd54ad2ed9767e8f6d5e57250"),
        ("gry", 14_848_789, "8e2b0fd17e7cba1d04fd345664514f0e6fe5c43f1485e64a4d2e6425f98a0361"),
        ("wht", 11_384_214, "d9c07607b7b2522edae7da50ffe1b24ac4357eab45ef86edd920cde3e48d314f"),
        ("fat", 1_619_945, "769d538955b3e9078487a21bfb408f8a91b6d232778cdfbdcfc7bdf1feb0fe09"),
        ("fat2", 3_030_398, "9665940c74290e314b79a2b5e79dc7354df3d8d4c254dbafd543b7b3d5ae4cbf"),
        ("mus", 6_489_251, "a5563db9ca5ba278ef2e1e72d48135158123627bde1a9f428a7d3a05c6df9359"),
        ("m-s", 7_366_329, "973a55e26984a925570e774c8b99ff459da5956bbc6ef14b926b4ab4b268b619"),
        ("skl", 2_692_267, "e20240e0c7b5a4b12e7e0b11ecb32a4adb363799473c8910781d03c6ef0ce68d"),
        ("ves", 3_054_696, "64e0ffdfedc27ae22b3d50c2669935a1d311971f9b538963cac056e7bbd4646c"),
        ("dura", 983_677, "c1859ed978915084b7cfdff8596e34c574dd699c17391747fbbf243c36e309d2"),
        ("mrw", 2_366_988, "673b94ddca3077250c090b36ce0573c05922bdb14f61dd46f010fb4034a5fa54"),
    }.Select(f => new SimRadPhantomFile("brainweb-subject" + Subject + "-" + f.Class, 1, BrainWebModel.FileName(Subject, f.Class), f.Sha256, f.Bytes,
        UrlOf($"subject{Subject}_{f.Class}"), Source)).ToArray();

    private static readonly Dictionary<string, Task<string?>> Downloads = new(StringComparer.OrdinalIgnoreCase); // locked on itself

    private readonly string _folder;
    private readonly IReadOnlyList<SimRadPhantomFile> _files;
    private readonly HttpMessageHandler? _handler;

    /// <summary>
    /// The brain's files in <paramref name="folder"/>: <paramref name="files"/> (subject 04's by default) and <paramref name="handler"/> in
    /// place of the network are for tests.
    /// </summary>
    public SimRadBrainWeb(string folder, IReadOnlyList<SimRadPhantomFile>? files = null, HttpMessageHandler? handler = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        _folder = Path.GetFullPath(folder);
        _files = files ?? SubjectFiles;
        _handler = handler;
    }

    /// <summary>The current data folder's brain files.</summary>
    public static SimRadBrainWeb ForApp() => new(Path.Combine(GlobalConfig.appFolder, "RealAnatomy", "brain"));

    /// <summary>Where the files are kept.</summary>
    public string Folder => _folder;

    /// <summary>The files that are missing or do not match (size, then SHA-256).</summary>
    public IReadOnlyList<SimRadPhantomFile> Missing() => _files.Where(f => !Intact(f)).ToArray();

    /// <summary>
    /// The brain model when every file is here and intact, else null after starting the download of the missing ones in the background
    /// (once at a time).
    /// </summary>
    public MrHeadModel? LoadOrStartDownload(CancellationToken cancellationToken = default)
    {
        if (Missing().Count > 0)
        {
            StartDownload();
            return null;
        }
        return BrainWebModel.Load(_folder, Subject, cancellationToken: cancellationToken);
    }

    /// <summary>The running or new download of the missing files; a finished one is forgotten so a failure is retried next time.</summary>
    public Task<string?> StartDownload()
    {
        lock (Downloads)
        {
            if (Downloads.TryGetValue(_folder, out Task<string?>? running) && !running.IsCompleted) return running;
            Task<string?> task = Task.Run(async () =>
            {
                string? error = await DownloadAsync(CancellationToken.None).ConfigureAwait(false);
                if (error is null) LogService.Info("Sim Rad: the BrainWeb brain for MR is downloaded to " + _folder);
                else LogService.Warn("Sim Rad could not get the BrainWeb brain for MR: " + error);
                return error;
            });
            Downloads[_folder] = task;
            return task;
        }
    }

    /// <summary>Downloads every missing file in turn, each SHA-256 checked. Returns null when all are here, else the first problem.</summary>
    public async Task<string?> DownloadAsync(CancellationToken cancellationToken)
    {
        var files = new SimRadVoxelPhantoms(_folder, _handler); // the same checked download as the voxel phantoms
        foreach (SimRadPhantomFile file in Missing())
        {
            string? error = await files.DownloadAsync(file, cancellationToken).ConfigureAwait(false);
            if (error is not null) return file.FileName + ": " + error;
        }
        return null;
    }

    private bool Intact(SimRadPhantomFile file)
    {
        string path = Path.Combine(_folder, file.FileName);
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists || info.Length != file.Bytes) return false;
            using FileStream stream = info.OpenRead();
            return Convert.ToHexStringLower(SHA256.HashData(stream)).Equals(file.Sha256, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
