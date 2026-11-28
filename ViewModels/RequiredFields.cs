using System;
using System.Collections.Generic;
using System.Linq;

namespace Olympus_2.ViewModels;

/// <summary>
/// An editor's required-field check (the site and unit editors): the footer message names every blank field in form order
/// ("Required: Site Name, City"), and each blank field gets "Required: &lt;label&gt;" under it.
/// </summary>
internal sealed class RequiredFields
{
    private readonly List<(string Label, Action<string> ShowError)> _missing = new();

    /// <summary>Notes <paramref name="label"/> as missing when <paramref name="value"/> is blank.</summary>
    public RequiredFields Need(string label, string? value, Action<string> showError)
    {
        if (string.IsNullOrWhiteSpace(value)) _missing.Add((label, showError));
        return this;
    }

    /// <summary>"Required: " and the blank fields' labels; null when none is blank.</summary>
    public string? Message => _missing.Count == 0 ? null : "Required: " + string.Join(", ", _missing.Select(m => m.Label));

    /// <summary>Puts "Required: &lt;label&gt;" under each blank field (after the footer message is set).</summary>
    public void ShowFieldErrors()
    {
        foreach (var (label, showError) in _missing) showError("Required: " + label);
    }
}
