using Olympus.Simulation.Reference;

namespace Olympus.Simulation.Materials;

/// <summary>Elemental mass fractions from chemical formulas and mass-weighted mixtures (XCOM 3.1 atomic weights).</summary>
public static class Stoichiometry
{
    /// <summary>Mass fractions (Z → w, Σw = 1) of a formula given as (Z, atoms per formula unit), e.g. WC = (74, 1), (6, 1).</summary>
    public static IReadOnlyDictionary<int, double> MassFractions(params (int Z, double Atoms)[] formula)
    {
        ArgumentNullException.ThrowIfNull(formula);
        if (formula.Length == 0) throw new ArgumentException("A formula needs at least one element.", nameof(formula));
        CrossSectionTables tables = CrossSectionTables.Load();
        var masses = new SortedDictionary<int, double>();
        foreach (var (z, atoms) in formula)
        {
            if (!(atoms > 0.0)) throw new ArgumentOutOfRangeException(nameof(formula), atoms, $"Atom count of Z={z} must be positive.");
            masses[z] = masses.GetValueOrDefault(z) + atoms * tables.Element(z).AtomicWeight;
        }
        double total = masses.Values.Sum();
        return masses.ToDictionary(p => p.Key, p => p.Value / total);
    }

    /// <summary>Mass fractions of a mixture of parts, each given with its mass fraction of the mixture (the part fractions sum to 1).</summary>
    public static IReadOnlyDictionary<int, double> Mix(params (IReadOnlyDictionary<int, double> Fractions, double MassFraction)[] parts)
    {
        ArgumentNullException.ThrowIfNull(parts);
        double sum = parts.Sum(p => p.MassFraction);
        if (parts.Length == 0 || Math.Abs(sum - 1.0) > PhantomMaterial.FractionSumTolerance)
            throw new ArgumentException($"Part mass fractions sum to {sum:R}, not 1.", nameof(parts));
        var result = new SortedDictionary<int, double>();
        foreach (var (fractions, w) in parts)
            foreach (var (z, f) in fractions)
                result[z] = result.GetValueOrDefault(z) + w * f;
        return result;
    }
}
