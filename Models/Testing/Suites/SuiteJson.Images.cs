using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using Olympus_2.Models.Testing;

namespace Olympus_2.Models.Testing.Suites;

/// <summary>A suite file opened through the envelope: the strict reading result and the step images the file carries, keyed by stored path.</summary>
/// <param name="Result">The result of reading the file's JSON; an envelope problem is an error with the path <c>file</c>.</param>
/// <param name="Images">Image bytes keyed by stored path; empty when the file has none.</param>
public sealed record SuiteFileRead(SuiteJsonReadResult Result, IReadOnlyDictionary<string, byte[]> Images);

/// <summary>The outcome of storing an imported suite's step images (<see cref="SuiteJson.PrepareImages"/>).</summary>
/// <param name="Warnings">A step whose picture is not in the file was imported without it: one line each, naming the suite test id, the step number and the path.</param>
/// <param name="Errors">A picture whose bytes could not be stored (not a decodable image): one line each, naming its path. Not empty means the import is refused.</param>
public sealed record ImageImportResult(IReadOnlyList<string> Warnings, IReadOnlyList<string> Errors)
{
    /// <summary>True when no picture was refused.</summary>
    public bool Ok => Errors.Count == 0;
}

/// <summary>Step images in suite files: which pictures a definition names, exporting them with the file, and storing them again on import (spec Stage C §2 and §6).</summary>
public static partial class SuiteJson
{
    // ---------------------------------------------------------------- step images in files

    /// <summary>One place in a definition that names a step image: a step of a suite test, of a test an override op adds or replaces, or of an override patch.</summary>
    private sealed record ImageSlot(string TestId, int StepNumber, string Path, Action<string?> Set);

    private static IEnumerable<ImageSlot> ImageSlots(SuiteDefinition d)
    {
        foreach (var test in d.Tests)
            foreach (var slot in StepSlots(test)) yield return slot;

        foreach (var layer in d.Overrides)
            foreach (var op in layer.Ops)
            {
                if (op.Test is { } added)
                    foreach (var slot in StepSlots(added)) yield return slot;

                // A patch replaces walkthrough.steps whole, so its steps are written out in full (spec §1).
                // The keys are found without regard to case, as the resolver's patch merge finds them.
                if (op.Set is { } set && KeyOf(set, "walkthrough") is { } walkthroughKey && set[walkthroughKey] is JsonObject walkthrough &&
                    KeyOf(walkthrough, "steps") is { } stepsKey && walkthrough[stepsKey] is JsonArray steps)
                    for (var i = 0; i < steps.Count; i++)
                    {
                        if (steps[i] is not JsonObject step || KeyOf(step, "image") is not { } imageKey || step[imageKey] is not JsonValue value ||
                            !value.TryGetValue<string>(out var path) || string.IsNullOrWhiteSpace(path)) continue;
                        yield return new ImageSlot(op.Id ?? string.Empty, i + 1, path, newPath =>
                        {
                            if (newPath is null) step.Remove(imageKey);
                            else step[imageKey] = newPath;
                        });
                    }
            }
    }

    private static string? KeyOf(JsonObject obj, string name) =>
        obj.Select(p => p.Key).FirstOrDefault(k => string.Equals(k, name, StringComparison.OrdinalIgnoreCase));

    private static IEnumerable<ImageSlot> StepSlots(SuiteTest test)
    {
        var steps = test.Walkthrough?.Steps;
        if (steps is null) yield break;
        for (var i = 0; i < steps.Count; i++)
        {
            var step = steps[i];
            if (step is null || string.IsNullOrWhiteSpace(step.Image)) continue;
            yield return new ImageSlot(test.Id, i + 1, step.Image, newPath => step.Image = newPath);
        }
    }

    /// <summary>Every step image stored path a definition names: its tests, the tests its override ops add or replace, and the <c>walkthrough.steps</c> of its override patches.</summary>
    public static IReadOnlySet<string> ImagesOf(SuiteDefinition definition) =>
        new HashSet<string>(ImageSlots(definition).Select(s => s.Path), StringComparer.Ordinal);

    /// <summary>The same set for a stored definition text; throws <see cref="JsonException"/> when the text is not a definition.</summary>
    public static IReadOnlySet<string> ImagesOf(string storedDefinitionJson) => ImagesOf(SuiteDefinition.FromJson(storedDefinitionJson));

    /// <summary>
    /// Stores the pictures of an imported definition. For each distinct picture path a step names, in definition order, the file's bytes
    /// go to <paramref name="store"/> (which writes them through the content image store and returns the stored path computed from them,
    /// or null when they do not decode); every step that named the old path is pointed at the returned path, so a hand-edited name is
    /// corrected. A picture the file does not carry is cleared from its steps and listed as a warning. The definition is changed in place.
    /// </summary>
    /// <param name="definition">The imported definition.</param>
    /// <param name="imagesInFile">Picture bytes from the file, keyed by stored path.</param>
    /// <param name="store">Stores PNG bytes and returns the stored path, or null when they are not an image.</param>
    public static ImageImportResult PrepareImages(SuiteDefinition definition, IReadOnlyDictionary<string, byte[]> imagesInFile,
        Func<byte[], string?> store)
    {
        var slots = ImageSlots(definition).ToList();
        var stored = new Dictionary<string, string?>(StringComparer.Ordinal);
        var errors = new List<string>();
        foreach (var path in slots.Select(s => s.Path).Distinct(StringComparer.Ordinal))
        {
            if (!imagesInFile.TryGetValue(path, out var bytes)) continue;
            var computed = store(bytes);
            stored[path] = computed;
            if (computed is null) errors.Add($"The picture '{path}' could not be read as an image.");
        }

        var warnings = new List<string>();
        foreach (var slot in slots)
        {
            if (!imagesInFile.ContainsKey(slot.Path))
            {
                slot.Set(null);
                warnings.Add($"Test '{slot.TestId}', step {slot.StepNumber}: the picture '{slot.Path}' is not in the file; the step was imported without it.");
            }
            else if (stored[slot.Path] is { } computed)
                slot.Set(computed);
        }

        return new ImageImportResult(warnings, errors);
    }

    /// <summary>
    /// The export file for one suite version: its JSON with the step pictures it names embedded (or a ZIP when that is over
    /// <see cref="ExportEnvelope.MaxJsonBytes"/>). A picture <paramref name="readImage"/> cannot supply (returns null) is left out and
    /// listed in <paramref name="missingImages"/>; the step keeps naming it.
    /// </summary>
    /// <param name="suite">The suite.</param>
    /// <param name="version">The version to export.</param>
    /// <param name="exportedBy">The user name written into the file.</param>
    /// <param name="readImage">Reads a stored picture's bytes (for example through the content image store); null when it is missing.</param>
    /// <param name="isZip">True when the result is a ZIP (<c>.olympus-suite.zip</c>) rather than JSON (<c>.olympus-suite.json</c>).</param>
    /// <param name="missingImages">The stored paths that could not be read.</param>
    public static byte[] ExportFile(TestSuite suite, SuiteVersion version, string exportedBy, Func<string, byte[]?> readImage,
        out bool isZip, out IReadOnlyList<string> missingImages)
    {
        var json = Export(suite, version, exportedBy);
        var found = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        var missing = new List<string>();
        foreach (var path in ImagesOf(version.Definition))
        {
            var bytes = readImage(path);
            if (bytes is null) missing.Add(path);
            else found[path] = bytes;
        }

        missingImages = missing;
        return ExportEnvelope.Write(json, found, suite.Name, out isZip);
    }

    /// <summary>
    /// Opens a suite file (plain JSON with embedded pictures, or a ZIP) and reads it strictly. The envelope removes the <c>images</c>
    /// property before <see cref="Read"/> sees the text; an envelope problem is an error with the path <c>file</c>.
    /// </summary>
    public static SuiteFileRead ReadFile(byte[] fileBytes)
    {
        var envelope = ExportEnvelope.Read(fileBytes);
        if (envelope.Error is not null)
            return new SuiteFileRead(Failed("file", envelope.Error), envelope.Images);
        return new SuiteFileRead(Read(envelope.Json), envelope.Images);
    }

}
