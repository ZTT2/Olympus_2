namespace Olympus.Simulation.Materials.Tissues;

/// <summary>Where a tissue-library value comes from.</summary>
public enum TissueValueBasis
{
    /// <summary>A compiled reference value (ICRP, ICRU, IT'IS database).</summary>
    Reference,

    /// <summary>A measured value from a primary study or review of measurements.</summary>
    Measured,

    /// <summary>The value of a similar tissue (<see cref="TissueValue.ProxyOf"/>), used because no measurement of this tissue was found.</summary>
    Proxy,

    /// <summary>
    /// A value for a broad class (average soft tissue, water) used because no value specific to this tissue was found;
    /// <see cref="TissueValue.ProxyOf"/> names the class.
    /// </summary>
    Generic,

    /// <summary>Worked out from other library values (the formula is in the note).</summary>
    Computed,

    /// <summary>Set by physiology rather than measured (no blood flow in urine, no protons in air).</summary>
    Physiology,
}

/// <summary>
/// One cited number of the tissue library: the value, the source key (resolved by <see cref="TissueLibrary.Source"/>), where in the
/// source it stands (table, figure, page), its basis, and optionally the range the sources give.
/// </summary>
public sealed record TissueValue(
    double Value,
    string Source,
    string Where,
    TissueValueBasis Basis,
    string? ProxyOf = null,
    double[]? Range = null,
    string? Note = null)
{
    /// <summary>The lower end of <see cref="Range"/>, or null.</summary>
    public double? Low => Range is { Length: 2 } r ? r[0] : null;

    /// <summary>The upper end of <see cref="Range"/>, or null.</summary>
    public double? High => Range is { Length: 2 } r ? r[1] : null;
}

/// <summary>A bibliographic record of the tissue library (the library carries its own list; values refer to it by key).</summary>
public sealed record TissueSource(string Key, string Citation, string Url, string Retrieved);
