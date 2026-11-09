using System;
using System.Collections.Generic;

namespace Olympus_2.Models.Testing.Suites;

/// <summary>A problem found while reading a suite file; <paramref name="Path"/> is the JSON path.</summary>
public sealed record SuiteJsonIssue(string Path, string Message);

/// <summary>The outcome of reading a suite file: the definition (when readable) and the envelope details.</summary>
public sealed class SuiteJsonReadResult
{
    /// <summary>The definition, or null when <see cref="Errors"/> is not empty.</summary>
    public SuiteDefinition? Definition { get; init; }

    public IReadOnlyList<SuiteJsonIssue> Errors { get; init; } = Array.Empty<SuiteJsonIssue>();
    public IReadOnlyList<string> Warnings { get; init; } = Array.Empty<string>();
    public bool Ok => Errors.Count == 0 && Definition is not null;

    public string? Format { get; init; }
    public int? SchemaVersion { get; init; }
    public string? Modality { get; init; }
    public string? SuiteName { get; init; }
    public string? SuiteDescription { get; init; }
    public int? VersionNumber { get; init; }
    public string? State { get; init; }
    public string? ChangeNote { get; init; }
    public string? ContentHash { get; init; }

    /// <summary>True when the file is an old test protocol file, not a suite file.</summary>
    public bool IsLegacyProtocol { get; init; }

    /// <summary>Whether the file's content hash matches its definition; null when the file has no hash.</summary>
    public bool? HashMatches { get; init; }
}

/// <summary>Canonical form, hashing, strict reading and export of suite files (spec §8).</summary>
public static class SuiteJson
{
    /// <summary>The definition format written by this build.</summary>
    public const int SchemaVersion = SuiteDefinition.CurrentSchemaVersion;

    /// <summary>The refusal text for a file with a newer schema version.</summary>
    public const string NewerSchemaMessage = "This file was made by a newer Olympus and cannot be read by this version.";

    /// <summary>Schema property order, no whitespace, invariant numbers.</summary>
    public static string Canonical(SuiteDefinition definition) => throw new NotImplementedException();

    /// <summary>Canonicalises stored definition text at its own schema version.</summary>
    public static string CanonicalOfStored(string storedJson) => throw new NotImplementedException();

    /// <summary>SHA-256 of the canonical text, lower-case hex.</summary>
    public static string ComputeHash(string canonical) => throw new NotImplementedException();

    /// <summary>Strictly reads a suite file or legacy protocol file.</summary>
    public static SuiteJsonReadResult Read(string json) => throw new NotImplementedException();

    /// <summary>The file text for one suite version.</summary>
    public static string Export(TestSuite suite, SuiteVersion version, string exportedBy) => throw new NotImplementedException();
}
