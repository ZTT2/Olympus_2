namespace Olympus.PhantomQa.Mr;

/// <summary>
/// One MR image for the ACR MRI measures: its signal values row by row, the grid, the patient-frame (x, y) of the first pixel centre and
/// the spacing between columns (<see cref="ColumnSpacingMm"/>, along a row) and between rows. Axial slices are in the patient frame;
/// the sagittal localizer is measured in its own rows and columns.
/// </summary>
public sealed class MrPlane(float[] values, int rows, int columns, double rowSpacingMm, double columnSpacingMm, double x0Mm = 0, double y0Mm = 0)
{
    public float[] Values { get; } = values;
    public int Rows { get; } = rows;
    public int Columns { get; } = columns;
    public double RowSpacingMm { get; } = rowSpacingMm;
    public double ColumnSpacingMm { get; } = columnSpacingMm;
    public double X0Mm { get; } = x0Mm;
    public double Y0Mm { get; } = y0Mm;

    private double? _water;
    private (double Col, double Row)? _centre;
    private float[]? _smoothed;

    /// <summary>The water (bulk) signal: the median of the pixels above half the 99th percentile.</summary>
    public double Water => _water ??= ComputeWater();

    /// <summary>The phantom's centre (column, row): the centroid of its filled outline at half the water signal.</summary>
    public (double Col, double Row) Centre => _centre ??= ComputeCentre();

    /// <summary>The image smoothed along rows and columns over 3 pixels (the profiles read it).</summary>
    public float[] Smoothed => _smoothed ??= Box3(Values, Rows, Columns);

    public float At(int row, int col) => Values[row * Columns + col];

    /// <summary>Bilinear sample of <paramref name="image"/> (one of this plane's arrays) at (col, row); NaN outside.</summary>
    public double Sample(float[] image, double col, double row)
    {
        if (col < 0 || row < 0 || col > Columns - 1 || row > Rows - 1) return double.NaN;
        int c0 = Math.Min((int)col, Columns - 2), r0 = Math.Min((int)row, Rows - 2);
        double fc = col - c0, fr = row - r0;
        int i = r0 * Columns + c0;
        return (image[i] * (1 - fc) + image[i + 1] * fc) * (1 - fr) + (image[i + Columns] * (1 - fc) + image[i + Columns + 1] * fc) * fr;
    }

    /// <summary>The patient-frame (x, y) of (col, row), mm.</summary>
    public (double X, double Y) ToMm(double col, double row) => (X0Mm + col * ColumnSpacingMm, Y0Mm + row * RowSpacingMm);

    private double ComputeWater()
    {
        var sorted = (float[])Values.Clone();
        Array.Sort(sorted);
        double p99 = sorted[(int)(0.99 * (sorted.Length - 1))];
        var bright = Values.Where(v => v > 0.5 * p99).ToArray();
        if (bright.Length == 0) return 0;
        Array.Sort(bright);
        return bright[bright.Length / 2];
    }

    private (double, double) ComputeCentre()
    {
        // inside = above half water; holes (dark inserts) are filled by flooding the outside from the border
        var outside = new bool[Values.Length];
        var stack = new Stack<int>();
        float threshold = (float)(Water / 2);
        void Push(int r, int c)
        {
            int i = r * Columns + c;
            if (!outside[i] && Values[i] < threshold)
            {
                outside[i] = true;
                stack.Push(i);
            }
        }
        for (int c = 0; c < Columns; c++) { Push(0, c); Push(Rows - 1, c); }
        for (int r = 0; r < Rows; r++) { Push(r, 0); Push(r, Columns - 1); }
        while (stack.Count > 0)
        {
            int i = stack.Pop(), r = i / Columns, c = i % Columns;
            if (r > 0) Push(r - 1, c);
            if (r < Rows - 1) Push(r + 1, c);
            if (c > 0) Push(r, c - 1);
            if (c < Columns - 1) Push(r, c + 1);
        }
        double sc = 0, sr = 0;
        long n = 0;
        for (int i = 0; i < outside.Length; i++)
            if (!outside[i])
            {
                sc += i % Columns;
                sr += i / Columns;
                n++;
            }
        return n == 0 ? ((Columns - 1) / 2.0, (Rows - 1) / 2.0) : (sc / n, sr / n);
    }

    private static float[] Box3(float[] v, int rows, int cols)
    {
        var tmp = new float[v.Length];
        var result = new float[v.Length];
        for (int r = 0; r < rows; r++)
            for (int c = 0; c < cols; c++)
            {
                int a = Math.Max(0, c - 1), b = Math.Min(cols - 1, c + 1);
                float s = 0;
                for (int k = a; k <= b; k++) s += v[r * cols + k];
                tmp[r * cols + c] = s / (b - a + 1);
            }
        for (int r = 0; r < rows; r++)
            for (int c = 0; c < cols; c++)
            {
                int a = Math.Max(0, r - 1), b = Math.Min(rows - 1, r + 1);
                float s = 0;
                for (int k = a; k <= b; k++) s += tmp[k * cols + c];
                result[r * cols + c] = s / (b - a + 1);
            }
        return result;
    }
}
