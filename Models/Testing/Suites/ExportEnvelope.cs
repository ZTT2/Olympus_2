using System;
using System.Collections.Generic;

namespace Olympus_2.Models.Testing.Suites;

/// <summary>What an export or import file holds once opened: the JSON text and the images it carries.</summary>
/// <param name="Json">The JSON document (a test suite or a test report template file).</param>
/// <param name="Images">Image bytes keyed by stored path, for example <c>TestSuites/images/&lt;name&gt;.png</c>; empty for a plain JSON file.</param>
public sealed record ExportEnvelopeContent(string Json, IReadOnlyDictionary<string, byte[]> Images);

/// <summary>
/// The file wrapper for exported test suites: a plain <c>.json</c> file when the JSON is small and carries no images,
/// otherwise a ZIP holding the JSON and its images. Pure data handling: no Avalonia, no database.
/// </summary>
public static class ExportEnvelope
{
    /// <summary>The largest JSON text written as a plain file (20 MB); a bigger one, or one with images, becomes a ZIP.</summary>
    public const int MaxJsonBytes = 20 * 1024 * 1024;

    /// <summary>The format name written into an export file.</summary>
    public const string FormatName = "olympus-test-suite";

    /// <summary>The file schema version written by this build (the same number as <see cref="SuiteDefinition.CurrentSchemaVersion"/>).</summary>
    public const int SchemaVersion = SuiteDefinition.CurrentSchemaVersion;

    /// <summary>Builds the file bytes: the JSON as is when it has no images and fits in <see cref="MaxJsonBytes"/>, otherwise a ZIP of the JSON and its images.</summary>
    /// <param name="json">The JSON document.</param>
    /// <param name="images">Image bytes keyed by stored path.</param>
    /// <param name="baseName">The file name without extension, used for the JSON entry inside a ZIP.</param>
    /// <param name="isZip">True when the result is a ZIP and the file should end in <c>.zip</c>.</param>
    public static byte[] Write(string json, IReadOnlyDictionary<string, byte[]> images, string baseName, out bool isZip)
        => throw new NotImplementedException();

    /// <summary>Opens a file written by <see cref="Write"/> (plain JSON or ZIP) and returns its JSON and images; throws <see cref="FormatException"/> when it is neither.</summary>
    public static ExportEnvelopeContent Read(byte[] fileBytes) => throw new NotImplementedException();
}
