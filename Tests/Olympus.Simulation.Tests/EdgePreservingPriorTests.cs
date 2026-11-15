using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Rng;

namespace Olympus.Simulation.Tests;

/// <summary>
/// Step 5.9a: the Huber prior's neighbourhoods (N8 and N26, weights 1/distance), its gradient convention (∂R/∂x_i = 2Σ_j w ψ'/σ_ij,
/// which matches a finite difference of R and sums to zero over the volume) and its edge-preserving cap.
/// </summary>
public class EdgePreservingPriorTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private const double Amplitude = 0.25; // an impulse inside the quadratic zone (|t| ≤ δ = 1.5 at σ = 1)

    private static (float[] Image, float[] Variance) Volume(int nx, int ny, int nz, ulong seed, double spread)
    {
        var rng = new PhiloxStream(seed, 0);
        var image = new float[nx * ny * nz];
        var variance = new float[image.Length];
        for (int i = 0; i < image.Length; i++)
        {
            image[i] = (float)(spread * (rng.NextDouble() - 0.5));
            variance[i] = (float)(0.2 + rng.NextDouble());
        }
        return (image, variance);
    }

    [Theory]
    [InlineData(PriorNeighbourhood.InPlane8, 8)]
    [InlineData(PriorNeighbourhood.Volume26, 26)]
    public void An_impulse_has_its_neighbours_each_weighted_one_over_distance(PriorNeighbourhood neighbourhood, int expected)
    {
        const int n = 7, c = 3;
        var prior = new EdgePreservingPrior(neighbourhood);
        var image = new float[n * n * n];
        var variance = Enumerable.Repeat(1f, image.Length).ToArray();
        int centre = (c * n + c) * n + c;
        image[centre] = (float)Amplitude;
        var gradient = new double[image.Length];
        prior.Gradient(image, variance, n, n, n, gradient, cancellationToken: Ct);
        int touched = 0;
        for (int z = 0; z < n; z++)
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    int i = (z * n + y) * n + x;
                    if (i == centre || gradient[i] == 0.0) continue;
                    touched++;
                    double distance = Math.Sqrt((x - c) * (x - c) + (y - c) * (y - c) + (z - c) * (z - c));
                    Assert.Equal(-2.0 * Amplitude / distance, gradient[i], 12); // 2·w·ψ'(−a)/σ with w = 1/distance
                }
        Assert.Equal(expected, touched);
        Assert.Equal(expected, prior.Neighbours.Count);
        Assert.Equal(prior.Neighbours.Sum(p => p.Weight), prior.WeightSum, 12);
        Assert.Equal(2.0 * Amplitude * prior.WeightSum, gradient[centre], 12);
        double[] expectedWeights = neighbourhood == PriorNeighbourhood.InPlane8
            ? [1.0, 1.0 / Math.Sqrt(2.0)]
            : [1.0, 1.0 / Math.Sqrt(2.0), 1.0 / Math.Sqrt(3.0)];
        Assert.Equal(expectedWeights, prior.Neighbours.Select(p => p.Weight).Distinct().OrderDescending().ToArray());
    }

    [Theory]
    [InlineData(PriorNeighbourhood.InPlane8)]
    [InlineData(PriorNeighbourhood.Volume26)]
    public void The_gradient_sums_to_zero(PriorNeighbourhood neighbourhood)
    {
        // Large differences put most pairs in Huber's linear zone too; edges and corners of the volume are included.
        (float[] image, float[] variance) = Volume(13, 11, 5, 3, 20.0);
        var gradient = new double[image.Length];
        new EdgePreservingPrior(neighbourhood).Gradient(image, variance, 13, 11, 5, gradient, cancellationToken: Ct);
        double sum = gradient.Sum(), scale = gradient.Sum(Math.Abs);
        Assert.True(scale > 1.0);
        Assert.True(Math.Abs(sum) < 1e-12 * scale, $"Σ∇R = {sum:E3} against Σ|∇R| = {scale:E3}");
    }

    [Theory]
    [InlineData(PriorNeighbourhood.InPlane8)]
    [InlineData(PriorNeighbourhood.Volume26)]
    public void The_gradient_is_the_derivative_of_the_prior(PriorNeighbourhood neighbourhood)
    {
        (float[] image, float[] variance) = Volume(6, 5, 4, 9, 6.0);
        var prior = new EdgePreservingPrior(neighbourhood);
        var gradient = new double[image.Length];
        prior.Gradient(image, variance, 6, 5, 4, gradient, cancellationToken: Ct);
        const float h = 1e-3f;
        foreach (int i in new[] { 0, 7, 33, 61, 119 })
        {
            float keep = image[i];
            image[i] = keep + h;
            double up = prior.Value(image, variance, 6, 5, 4, cancellationToken: Ct);
            image[i] = keep - h;
            double down = prior.Value(image, variance, 6, 5, 4, cancellationToken: Ct);
            image[i] = keep;
            double numeric = (up - down) / ((double)(keep + h) - (keep - h));
            Assert.True(Math.Abs(numeric - gradient[i]) < 5e-3 * (1.0 + Math.Abs(gradient[i])), $"voxel {i}: numeric {numeric:F5}, analytic {gradient[i]:F5}");
        }
    }

    [Fact]
    public void An_edge_beyond_delta_noise_sds_is_pulled_with_a_capped_force()
    {
        var prior = new EdgePreservingPrior(PriorNeighbourhood.InPlane8);
        double Force(double step, double sigma)
        {
            var image = new float[16];
            for (int i = 0; i < 16; i++) image[i] = i % 4 >= 2 ? (float)step : 0f; // a vertical step edge, 4 × 4
            var gradient = new double[16];
            prior.Gradient(image, Enumerable.Repeat((float)(sigma * sigma), 16).ToArray(), 4, 4, 1, gradient, cancellationToken: Ct);
            return gradient[5]; // left of the edge, interior row
        }
        Assert.Equal(Force(1.0, 1.0), 2.0 * Force(0.5, 1.0), 12);   // quadratic zone: proportional to the step
        Assert.Equal(Force(3.0, 1.0), Force(30.0, 1.0), 12);  // linear zone: capped at δ
        Assert.Equal(Force(1.0, 1.0), 2.0 * Force(2.0, 2.0), 12); // noise-normalised: ψ'(t)/σ with t = step/σ
        Assert.True(Force(30.0, 1.0) < 0.0);
    }

    [Fact]
    public void The_result_is_the_same_for_any_thread_count()
    {
        (float[] image, float[] variance) = Volume(17, 9, 6, 21, 4.0);
        var prior = new EdgePreservingPrior(PriorNeighbourhood.Volume26);
        var one = new double[image.Length];
        var many = new double[image.Length];
        prior.Gradient(image, variance, 17, 9, 6, one, 1, Ct);
        prior.Gradient(image, variance, 17, 9, 6, many, 8, Ct);
        Assert.Equal(one, many);
        Assert.Equal(prior.Value(image, variance, 17, 9, 6, 1, Ct), prior.Value(image, variance, 17, 9, 6, 8, Ct));
    }

    [Fact]
    public void Huber_is_quadratic_then_linear_and_bad_input_is_refused()
    {
        Assert.Equal(0.5, EdgePreservingPrior.Huber(1.0, 1.5), 12);
        Assert.Equal(1.5 * 4.0 - 0.5 * 1.5 * 1.5, EdgePreservingPrior.Huber(-4.0, 1.5), 12);
        Assert.Equal(-1.5, EdgePreservingPrior.HuberDerivative(-4.0, 1.5));
        Assert.Equal(0.7, EdgePreservingPrior.HuberDerivative(0.7, 1.5));
        var prior = new EdgePreservingPrior(PriorNeighbourhood.InPlane8);
        var gradient = new double[4];
        Assert.Throws<ArgumentException>(() => prior.Gradient(new float[4], [1f, 0f, 1f, 1f], 2, 2, 1, gradient, cancellationToken: Ct));
        Assert.Throws<ArgumentException>(() => prior.Gradient(new float[4], [1f, 1f, 1f], 2, 2, 1, gradient, cancellationToken: Ct));
        Assert.Throws<ArgumentOutOfRangeException>(() => new EdgePreservingPrior(PriorNeighbourhood.InPlane8, 0.0));
    }
}
