using System;
using System.Text.Json.Nodes;

namespace Olympus_2.Models.Testing.Suites;

/// <summary>Applies override layers to a suite definition (spec §3): base, then make, then make + model.</summary>
public static class SuiteResolver
{
    /// <summary>Resolves for a make and model; matching is trimmed, whitespace-collapsed and case-insensitive.</summary>
    public static ResolvedSuite Resolve(SuiteDefinition definition, string? make, string? model) =>
        throw new NotImplementedException();

    /// <summary>Resolves with explicit layers (used by the validator).</summary>
    public static ResolvedSuite ResolveLayers(SuiteDefinition definition, OverrideLayer? makeLayer, OverrideLayer? modelLayer) =>
        throw new NotImplementedException();

    /// <summary>Applies a JSON Merge Patch to a copy of the test; the original is not changed.</summary>
    public static SuiteTest ApplyMergePatch(SuiteTest test, JsonObject set) => ApplyMergePatch(test, set, out _);

    /// <summary>As above; <paramref name="error"/> is set when the patch result is not a valid test.</summary>
    public static SuiteTest ApplyMergePatch(SuiteTest test, JsonObject set, out string? error) =>
        throw new NotImplementedException();
}
