namespace Olympus.PhantomQa.Ct;

/// <summary>
/// An exponential fit y = A · exp(b · D) of a CT AEC curve (tube current, or CTDIvol, against water-equivalent diameter D in cm): least
/// squares on ln y. AEC systems raise the tube current roughly exponentially with size, because the transmitted fluence falls as
/// exp(−μ D); a fixed-noise system would need b ≈ μ_water (about 0.2 /cm at CT energies), real systems use a gentler slope by design
/// (AAPM Report 220 §1; McCollough et al., Radiology 2006;241:279; Wilson et al., Med Phys 2013;40:071910 for the tapered-phantom method).
/// </summary>
/// <param name="LnA">ln A (A in the y unit at D = 0).</param>
/// <param name="BPerCm">b, per cm of WED.</param>
/// <param name="RSquared">The fit's R² on ln y (1 when y does not vary).</param>
/// <param name="Points">The number of points fitted.</param>
public sealed record AecFit(double LnA, double BPerCm, double RSquared, int Points)
{
    /// <summary>The fitted y at <paramref name="wedCm"/>.</summary>
    public double At(double wedCm) => Math.Exp(LnA + BPerCm * wedCm);

    /// <summary>The change of y per cm of WED, %: (e^b − 1) · 100.</summary>
    public double PercentPerCm => (Math.Exp(BPerCm) - 1) * 100;

    /// <summary>The WED change that doubles y, cm (ln 2 / b); null when y does not rise with size.</summary>
    public double? DoublingCm => BPerCm > 1e-9 ? Math.Log(2) / BPerCm : null;

    /// <summary>The least-squares fit of ln y on x; null with fewer than two points or no spread in x. Points with y ≤ 0 are left out.</summary>
    public static AecFit? Of(IReadOnlyList<double> wedCm, IReadOnlyList<double> y)
    {
        ArgumentNullException.ThrowIfNull(wedCm);
        ArgumentNullException.ThrowIfNull(y);
        var pts = wedCm.Zip(y).Where(p => p.Second > 0 && double.IsFinite(p.First) && double.IsFinite(p.Second))
            .Select(p => (X: p.First, Y: Math.Log(p.Second))).ToList();
        if (pts.Count < 2) return null;
        double mx = pts.Average(p => p.X), my = pts.Average(p => p.Y);
        double sxx = pts.Sum(p => (p.X - mx) * (p.X - mx)), sxy = pts.Sum(p => (p.X - mx) * (p.Y - my)), syy = pts.Sum(p => (p.Y - my) * (p.Y - my));
        if (!(sxx > 1e-12)) return null;
        double b = sxy / sxx, a = my - b * mx;
        double r2 = syy < 1e-15 ? 1 : sxy * sxy / (sxx * syy);
        return new AecFit(a, b, r2, pts.Count);
    }
}
