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

/// <summary>A real-anatomy phantom as the app lists it (D259): its file, its name and what Sim Rad images on it.</summary>
public sealed record SimRadRealPhantom(SimRadPhantomFile File, string Name, string UsedFor);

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
    /// reaches the source's field of view, so the flanks there are cut flat. @2 (D215, user's choice "brighten its liver" so AAST I-III
    /// show): @1 with +48 HU inside the labelled liver (soft 1.5 mm edge, voxels -50..300 HU only): liver median 51 → 98 HU, intrahepatic
    /// vessels 135 → 182, like RATIC's injured livers (96-103); everything else as @1, same grid, so <see cref="BodyOrganLabels"/> still fit.
    /// </summary>
    // TODO(D208): upload ratic-12358-body-2.ovox to the ZTT2/olympus-data "phantoms" release (with its README row: source, RSNA
    // non-commercial research licence). Until then this URL answers 404 and the file is copied into <data folder>/RealAnatomy/phantoms by hand.
    public static readonly SimRadPhantomFile Body = new("ratic-12358-body", 2, "ratic-12358-body-2.ovox",
        "9b1df93b49635c93cbfe87a9f423b251628c31bc4838dd90933219eab2b0cfa5", 111_304_379,
        new Uri("https://github.com/ZTT2/olympus-data/releases/download/phantoms/ratic-12358-body-2.ovox"),
        "RSNA 2023 Abdominal Trauma Detection (RATIC) patient 12358, RSNA research agreement, non-commercial use");

    /// <summary>
    /// <see cref="Body"/>'s organ labels (D209, D215): TotalSegmentator v2 "total" classes on a 1.5 mm grid from the body's first voxel, uint8
    /// NIfTI. Read with its class names (<see cref="BodyOrganClasses"/>, which must sit beside it) to paint Sim Med's liver injuries.
    /// </summary>
    // TODO(D208): upload both label files to the ZTT2/olympus-data "phantoms" release with the body. Until then they are copied by hand.
    public static readonly SimRadPhantomFile BodyOrganLabels = new("ratic-12358-body-labels", 1, "ratic-12358-body-1.labels15.nii.gz",
        "0f9ee69c3277f92436fe4d3bf4b0a88c1696f6c30652a9c64f2dbb853e558bd2", 575_197,
        new Uri("https://github.com/ZTT2/olympus-data/releases/download/phantoms/ratic-12358-body-1.labels15.nii.gz"),
        "TotalSegmentator v2 organ labels of " + Body.Source);

    /// <summary>The class names of <see cref="BodyOrganLabels"/> ({"5": "liver", …}).</summary>
    public static readonly SimRadPhantomFile BodyOrganClasses = new("ratic-12358-body-labels-classes", 1, "ratic-12358-body-1.labels15.classes.json",
        "253e91856c15f6a787578f693382a620190b795f8013d54c441f261c860ceeb7", 2_746,
        new Uri("https://github.com/ZTT2/olympus-data/releases/download/phantoms/ratic-12358-body-1.labels15.classes.json"),
        BodyOrganLabels.Source);

    /// <summary>
    /// The female whole-body phantom (D231), vertex to mid-thigh (42 × 27 × 105 cm, 0.832 × 0.832 × 0.7 mm, 120 kV): head, face and neck down
    /// to T5 from CQ500 CT-6 (thin plain, non-contrast), thoracic inlet to mid-thigh from RATIC patient 60724 (50 F, healthy, portal venous,
    /// arms up), joined rigidly on T3-T6 with a 15 mm blend at the thoracic inlet; supports stripped, NLM h 0.8 above 1.3 px. @2: @1 cut the head to the neck's width (65 mm either side of the spine), so its right side was flat; the allowed width now widens 1:1 above C6 to 120 mm. @3 (D233): the arms-up torso's shoulders, axillae and upper-arm stumps, cut flat at its top and at its source's field edge, are clipped to the rib cage + 30 mm per side with an elliptical outline, sloping 25° up to the neck (75 mm from the spine) at the torso's top; no shoulder cap. @4 (D234): one smooth outline over torso and head scan alike (rib cage + 30 mm smoothed over ~70 mm; width and depth narrowing 1.35 mm per mm to the neck, 75 and 60 mm from its centre, at the torso's top, opening 1:1 above mid-neck), so films show no step at the neck and no jagged chest wall; tissue it cuts gets a 1.5 mm skin over fat. @5 (D235): the outline stays 25 mm clear of every lung (on @4 it cut the head scan's lung apices, which sit 26 mm lateral of the torso's, open to the air: dark lines across the upper left lung on films); one shoulder line from mid-neck (58 mm from the spine at z 20) down to the chest at 0.77 mm per mm, inside the head scan's field; a 50 mm torso/head-scan blend (z −100 to −50) and no arm removal. @6 (D272): rebuilt like the man (D261): the two outlines morph through the blend, the shoulders carry up from the torso's top slice inside a rounded outline (smoothed in-plane, bone fading over 70 mm), her lungs go on as narrowing domes, the head scan's own neck is never cut by the outline, and the shoulder line runs 3 mm per mm; @5 had a hard step at her torso's top on films and notches in her neck. A female
    /// patient's CT studies all take their range from it.
    /// </summary>
    // TODO(D231): host female-whole-6.ovox and its two label files to the ZTT2/olympus-data "phantoms" release (with README rows: CQ500
    // CC BY-NC-SA 4.0, RSNA non-commercial research licence). Until then the URLs answer 404 and the files are copied in by hand.
    public static readonly SimRadPhantomFile Person = new("female-whole-60724-cq6", 6, "female-whole-6.ovox",
        "0e7aee9e2d8bfa821dd78ffae56e2db502d9201f51ff0be311eac6a4c95acced", 101_302_012,
        new Uri("https://github.com/ZTT2/olympus-data/releases/download/phantoms/female-whole-6.ovox"),
        "CQ500 (qure.ai) scan CT-6, CC BY-NC-SA 4.0 (head and neck), and RSNA 2023 Abdominal Trauma Detection (RATIC) patient 60724, "
        + "RSNA research agreement, non-commercial use (chest, abdomen, pelvis and thighs)");

    /// <summary><see cref="Person"/>'s organ labels (D231): 114 TotalSegmentator v2 "total" classes on the 1.5 mm grid, as <see cref="BodyOrganLabels"/>.</summary>
    public static readonly SimRadPhantomFile PersonOrganLabels = new("female-whole-6-labels", 1, "female-whole-6.labels15.nii.gz",
        "725154cad54c160dafcb54a40534e9fefe0221e2e0c706ed79c3b7fb0c814cb8", 993_293,
        new Uri("https://github.com/ZTT2/olympus-data/releases/download/phantoms/female-whole-6.labels15.nii.gz"),
        "TotalSegmentator v2 organ labels of " + Person.Source);

    /// <summary>The class names of <see cref="PersonOrganLabels"/>.</summary>
    public static readonly SimRadPhantomFile PersonOrganClasses = new("female-whole-6-labels-classes", 1, "female-whole-6.labels15.classes.json",
        "c7fbb62777d34f72d9399a4f3842e5224719bd115d8ea2eda2722e3315e854a0", 2_855,
        new Uri("https://github.com/ZTT2/olympus-data/releases/download/phantoms/female-whole-6.labels15.classes.json"),
        PersonOrganLabels.Source);

    /// <summary>
    /// The male whole-body phantom (D261), vertex to mid-thigh, built as <see cref="Person"/>@5 was: head, face and neck down to T6 from the
    /// same CQ500 CT-6 (thin plain, non-contrast), T4 to mid-thigh from RATIC patient 23275 series 36770 (54 M, healthy, 0.7 mm, portal
    /// venous, arms up; the longest healthy male series 57905 was rejected: arms down, one cut by its field), joined rigidly on T5-T6 (the
    /// torso starts at T4) with a 44 mm blend (the two outlines morph through it: blended signed distances, no half-faded tissue) ending 10 mm under the torso's top slice; above it the top slice's footprint is carried up
    /// inside a rounded outline (a superellipse whose half-width falls from his 215 mm to the neck's 60 mm over 70 mm), its bone fading to
    /// muscle over the same rise; his lungs outside the head scan's field go on above the torso's top as domes that narrow 1 mm per mm of rise (the lateral apices end first); no rib-cage clamp (no arms in the scan to clip), the lung-safe outline with a 3 mm per mm shoulder line;
    /// the two slice steps the join leaves (mid-blend and the torso's top) softened with a 1.75 mm blur along z, so films show no line there.
    /// @1 carried the shoulders up flat and clipped them to the rib cage + 30 mm: boxy shoulders and a step on films. @3 (D272): the head scan's own neck is never cut by the outline (@2 cut his jaw flat and notched his neck), and the shoulder cap is smoothed in-plane (5 mm, bone 2.5 mm) so films show fewer vertical streaks. A male patient's CT,
    /// films and body MR all come from it.
    /// </summary>
    // TODO(D261): host male-whole-3.ovox and its two label files to the ZTT2/olympus-data "phantoms" release, as for the female one.
    public static readonly SimRadPhantomFile Man = new("male-whole-23275-cq6", 3, "male-whole-3.ovox",
        "1c6a051f3abe9192f7443cdbe9477600a9a3bdda25d2aafc3571b0fa59a50312", 132_290_555,
        new Uri("https://github.com/ZTT2/olympus-data/releases/download/phantoms/male-whole-3.ovox"),
        "CQ500 (qure.ai) scan CT-6, CC BY-NC-SA 4.0 (head and neck), and RSNA 2023 Abdominal Trauma Detection (RATIC) patient 23275, "
        + "RSNA research agreement, non-commercial use (chest, abdomen, pelvis and thighs)");

    /// <summary><see cref="Man"/>'s organ labels (D261): 114 TotalSegmentator v2 "total" classes on the 1.5 mm grid, as <see cref="PersonOrganLabels"/>.</summary>
    public static readonly SimRadPhantomFile ManOrganLabels = new("male-whole-3-labels", 1, "male-whole-3.labels15.nii.gz",
        "080b03aa8507136e34f1551a332d21234eb6a14acd976da35f398fcf909512df", 1_344_260,
        new Uri("https://github.com/ZTT2/olympus-data/releases/download/phantoms/male-whole-3.labels15.nii.gz"),
        "TotalSegmentator v2 organ labels of " + Man.Source);

    /// <summary>The class names of <see cref="ManOrganLabels"/>.</summary>
    public static readonly SimRadPhantomFile ManOrganClasses = new("male-whole-3-labels-classes", 1, "male-whole-3.labels15.classes.json",
        "3e8dc3ebbafec52664320c6a00312a7fbb93eb2c6fdf43f1809fca255ddb42ee", 2_900,
        new Uri("https://github.com/ZTT2/olympus-data/releases/download/phantoms/male-whole-3.labels15.classes.json"),
        ManOrganLabels.Source);

    /// <summary>
    /// The real-anatomy phantoms the app uses (D259), as the Simulation page lists them: each file, its name in the list and what images it.
    /// </summary>
    public static IReadOnlyList<SimRadRealPhantom> RealPhantoms { get; } =
    [
        new(Head, "Real head (CQ500 CT-98)", "Sim Rad's CT head of an intersex patient, and of a man until the real man is here (with the brain bleeds Sim Med causes)."),
        new(Body, "Real body (RATIC 12358)", "Sim Rad's CT abdomen and pelvis and the trauma CT's body of an intersex patient, and of a man until the real man is here (with liver injuries and contrast phases)."),
        new(Person, "Real woman, whole body", "Every Sim Rad CT, X-ray film and body MR of a woman: head to mid-thigh from one phantom."),
        new(Man, "Real man, whole body", "Every Sim Rad CT, X-ray film and body MR of a man: head to mid-thigh from one phantom."),
    ];

    private static readonly ConcurrentDictionary<string, CtVoxelVolume> Loaded = new(StringComparer.OrdinalIgnoreCase);
    private static readonly ConcurrentDictionary<string, (DateTime Stamp, long Bytes)> Intact = new(StringComparer.OrdinalIgnoreCase);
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
    /// The header of <paramref name="file"/> when it is here (D259; the header only, so a listing never decompresses 100 MB), else null;
    /// a file that can't be read is logged and gives null too.
    /// </summary>
    public OvoxFormat.HeaderInfo? HeaderOf(SimRadPhantomFile file)
    {
        var path = PathOf(file);
        if (!File.Exists(path)) return null;
        try
        {
            using var stream = File.OpenRead(path);
            return OvoxFormat.ReadHeader(stream);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or System.Text.Json.JsonException)
        {
            LogService.Warn($"Could not read the voxel phantom {path}", e);
            return null;
        }
    }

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

    /// <summary>
    /// The body's organ labels (<see cref="BodyOrganLabels"/> with <see cref="BodyOrganClasses"/>) if both files are here and intact, else
    /// null after starting the download of whichever is missing or damaged. Loaded once per process (<see cref="Olympus.Simulation.Phantoms.Voxel.BodyLabels.Load"/>).
    /// </summary>
    public Olympus.Simulation.Phantoms.Voxel.BodyLabels? LoadBodyLabelsOrStartDownload() => LoadLabelsOrStartDownload(BodyOrganLabels, BodyOrganClasses);

    /// <summary>The male whole-body phantom's organ labels (<see cref="ManOrganLabels"/> with <see cref="ManOrganClasses"/>, D261).</summary>
    public Olympus.Simulation.Phantoms.Voxel.BodyLabels? LoadManLabelsOrStartDownload() => LoadLabelsOrStartDownload(ManOrganLabels, ManOrganClasses);

    /// <summary>The whole-body phantom's organ labels (<see cref="PersonOrganLabels"/> with <see cref="PersonOrganClasses"/>, D231), as <see cref="LoadBodyLabelsOrStartDownload"/>.</summary>
    public Olympus.Simulation.Phantoms.Voxel.BodyLabels? LoadPersonLabelsOrStartDownload() => LoadLabelsOrStartDownload(PersonOrganLabels, PersonOrganClasses);

    private Olympus.Simulation.Phantoms.Voxel.BodyLabels? LoadLabelsOrStartDownload(SimRadPhantomFile labelsFile, SimRadPhantomFile classesFile)
    {
        bool labels = IsIntact(labelsFile), classes = IsIntact(classesFile);
        if (!labels) StartDownload(labelsFile);
        if (!classes) StartDownload(classesFile);
        if (!labels || !classes) return null;
        try
        {
            return Olympus.Simulation.Phantoms.Voxel.BodyLabels.Load(PathOf(labelsFile));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or System.Text.Json.JsonException or FormatException)
        {
            LogService.Warn($"Sim Rad could not read the body labels {PathOf(labelsFile)}", e);
            return null;
        }
    }

    /// <summary>True when <paramref name="file"/> is here with its SHA-256 (checked once per file until it changes).</summary>
    public bool IsIntact(SimRadPhantomFile file)
    {
        ArgumentNullException.ThrowIfNull(file);
        string path = PathOf(file);
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists) return false;
            if (Intact.TryGetValue(path, out var seen) && seen.Stamp == info.LastWriteTimeUtc && seen.Bytes == info.Length) return true;
            using FileStream stream = File.OpenRead(path);
            if (!Convert.ToHexStringLower(SHA256.HashData(stream)).Equals(file.Sha256, StringComparison.OrdinalIgnoreCase))
            {
                LogService.Warn($"Sim Rad phantom file {path} does not match {file.Key}@{file.Version}; it will be downloaded again");
                return false;
            }
            Intact[path] = (info.LastWriteTimeUtc, info.Length);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            LogService.Warn($"Sim Rad could not read the phantom file {path}", e);
            return false;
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
            Intact.TryRemove(target, out _);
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
