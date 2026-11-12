using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Models;

namespace Olympus_2.ViewModels;

/// <summary>
/// The makes and models a suite screen offers in its Make and Model dropdowns: the Resources page's reference models of
/// the suite's modality (Scope layers, manufacturer notes, unit attribute samples). A make or model that is not a reference
/// model is added on the Resources page first ("Add to Resources").
/// </summary>
public sealed class MakeModelChoices
{
    /// <summary>The model value that means "every model of the make" (a make layer, a note for all models).</summary>
    public const string AllModels = "All models";

    private readonly IReadOnlyList<(string Make, string Model)> _pairs;

    /// <summary>Choices from <paramref name="pairs"/> (make and model), trimmed, empty ones skipped, duplicates removed.</summary>
    public MakeModelChoices(IEnumerable<(string Make, string Model)> pairs)
    {
        _pairs = pairs
            .Select(p => (Make: p.Make.Trim(), Model: p.Model.Trim()))
            .Where(p => p.Make.Length > 0)
            .Distinct()
            .OrderBy(p => p.Make, StringComparer.OrdinalIgnoreCase)
            .ThenBy(p => p.Model, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>
    /// Reads the reference models of <paramref name="modality"/> (a unit modality such as "CT" or "X-Ray (Room)"): the models
    /// of its modality group whose unit type is that modality or not set.
    /// </summary>
    public static MakeModelChoices ForModality(string? modality)
    {
        var group = ModalityGroup.ForModality(modality)?.Name;
        if (group is null) return new MakeModelChoices(Array.Empty<(string, string)>());
        var models = ReferenceDataManager.GetReferenceModels(group)
            .Where(m => string.IsNullOrWhiteSpace(m.UnitType) || string.Equals(m.UnitType, modality, StringComparison.OrdinalIgnoreCase));
        return new MakeModelChoices(models.Select(m => (m.Make ?? string.Empty, m.Model ?? string.Empty)));
    }

    /// <summary>The makes, in alphabetical order.</summary>
    public IReadOnlyList<string> Makes => _pairs.Select(p => p.Make).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

    /// <summary>The models of <paramref name="make"/>, in alphabetical order; none for an unknown or empty make.</summary>
    public IReadOnlyList<string> ModelsOf(string? make) =>
        string.IsNullOrWhiteSpace(make)
            ? Array.Empty<string>()
            : _pairs.Where(p => string.Equals(p.Make, make.Trim(), StringComparison.OrdinalIgnoreCase) && p.Model.Length > 0)
                .Select(p => p.Model).ToList();

    /// <summary><see cref="AllModels"/> followed by the models of <paramref name="make"/> (for a layer or a note that may cover every model).</summary>
    public IReadOnlyList<string> ModelsOfWithAll(string? make) => new[] { AllModels }.Concat(ModelsOf(make)).ToList();

    /// <summary>True when <paramref name="make"/> is one of the makes (ignoring case).</summary>
    public bool HasMake(string? make) => !string.IsNullOrWhiteSpace(make) && Makes.Contains(make.Trim(), StringComparer.OrdinalIgnoreCase);
}
