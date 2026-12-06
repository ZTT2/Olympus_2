using System.Numerics;

namespace Olympus.Simulation.Geometry.Scanner.Room;

/// <summary>A camera on the room: where it is, what it looks at, and a perspective field of view or an orthographic half-height (mm).</summary>
public sealed record RoomCamera(Vector3 Eye, Vector3 Target, Vector3 Up, float FovYDegrees = 32, float OrthoHalfHeightMm = 0)
{
    public bool IsOrtho => OrthoHalfHeightMm > 0;
}

/// <summary>Cuts a part of the room away where <c>dot(Plane.xyz, p) + Plane.W &gt; 0</c> (the side and top views open the gantry).</summary>
public sealed record RoomClip(RoomPart Part, Vector4 Plane);

/// <summary>How to draw the room: its lasers, cut-aways, and the floor's contact shadows (rectangles on the floor, x and z).</summary>
public sealed record RoomRenderOptions(
    IReadOnlyList<LaserPlane> Lasers,
    IReadOnlyList<RoomClip> Clips,
    IReadOnlyList<(Vector2 Min, Vector2 Max)> FloorShadows);

/// <summary>A rendered picture: 32-bit BGRA pixels (opaque), row by row.</summary>
public sealed class RoomImage(int width, int height)
{
    public int Width { get; } = width;
    public int Height { get; } = height;
    public uint[] Pixels { get; } = new uint[width * height];

    public (byte R, byte G, byte B) At(int x, int y)
    {
        var p = Pixels[y * Width + x];
        return ((byte)(p >> 16), (byte)(p >> 8), (byte)p);
    }
}

/// <summary>
/// A small software renderer for the scanner room (D273): triangles with a depth buffer, so whatever is nearer hides what is behind
/// (the table in the bore, the patient under the gantry's covers); smooth shading with a key and a fill light; lasers that land on any
/// surface they cross; optional cut-aways and supersampling. Pure and deterministic; rows are drawn in parallel bands.
/// </summary>
public static class RoomRenderer
{
    private static readonly Vector3 KeyLight = Vector3.Normalize(new Vector3(-0.45f, 0.85f, -0.55f));
    private static readonly Vector3 FillLight = Vector3.Normalize(new Vector3(0.7f, 0.35f, 0.4f));
    private static readonly Vector3 SkyTop = new(0x24 / 255f, 0x2E / 255f, 0x35 / 255f);
    private static readonly Vector3 SkyBottom = new(0x10 / 255f, 0x16 / 255f, 0x1A / 255f);

    private readonly struct View
    {
        public readonly Vector3 Eye, Right, Up, Forward;
        public readonly float Focal, Scale, Cx, Cy;
        public readonly bool Ortho;

        public View(RoomCamera c, int w, int h)
        {
            Eye = c.Eye;
            Forward = Vector3.Normalize(c.Target - c.Eye);
            Right = Vector3.Normalize(Vector3.Cross(Forward, c.Up));
            Up = Vector3.Cross(Right, Forward);
            Ortho = c.IsOrtho;
            Cx = w / 2f;
            Cy = h / 2f;
            Focal = h / 2f / MathF.Tan(c.FovYDegrees * MathF.PI / 360);
            Scale = Ortho ? h / 2f / c.OrthoHalfHeightMm : 0;
        }

        /// <summary>Screen x, y (pixels) and the distance in front of the camera (mm).</summary>
        public Vector3 Project(Vector3 p)
        {
            var d = p - Eye;
            float xv = Vector3.Dot(d, Right), yv = Vector3.Dot(d, Up), zv = Vector3.Dot(d, Forward);
            if (Ortho) return new Vector3(Cx + xv * Scale, Cy - yv * Scale, zv);
            var k = Focal / Math.Max(zv, 1e-3f);
            return new Vector3(Cx + xv * k, Cy - yv * k, zv);
        }

        /// <summary>The size of one pixel at distance <paramref name="zv"/>, mm.</summary>
        public float PixelMm(float zv) => Ortho ? 1 / Scale : zv / Focal;
    }

    /// <summary>Where <paramref name="world"/> lands on a <paramref name="width"/> × <paramref name="height"/> picture: x, y and its distance; null behind the camera.</summary>
    public static Vector3? ToScreen(RoomCamera camera, int width, int height, Vector3 world)
    {
        ArgumentNullException.ThrowIfNull(camera);
        var v = new View(camera, width, height);
        var s = v.Project(world);
        return !v.Ortho && s.Z < NearMm ? null : s;
    }

    private const float NearMm = 40;

    public static RoomImage Render(IReadOnlyList<RoomMesh> meshes, RoomCamera camera, int width, int height, RoomRenderOptions options, int supersample = 1)
    {
        ArgumentNullException.ThrowIfNull(meshes);
        ArgumentNullException.ThrowIfNull(camera);
        ArgumentNullException.ThrowIfNull(options);
        if (width < 1 || height < 1) throw new ArgumentOutOfRangeException(nameof(width));
        supersample = Math.Clamp(supersample, 1, 3);
        int w = width * supersample, h = height * supersample;
        var view = new View(camera, w, h);
        var color = new Vector3[w * h];
        var depth = new float[w * h];
        for (var y = 0; y < h; y++)
        {
            var sky = Vector3.Lerp(SkyTop, SkyBottom, y / (float)h);
            for (var x = 0; x < w; x++) color[y * w + x] = sky;
        }
        Array.Fill(depth, float.MaxValue);

        // Project every vertex once.
        var projected = meshes.Select(m => m.Positions.Select(view.Project).ToArray()).ToArray();
        var tris = new List<(int Mesh, int A, int B, int C, float MinY, float MaxY)>();
        for (var mi = 0; mi < meshes.Count; mi++)
        {
            var m = meshes[mi];
            var pr = projected[mi];
            for (var i = 0; i < m.Indices.Count; i += 3)
            {
                int a = m.Indices[i], b = m.Indices[i + 1], c = m.Indices[i + 2];
                if (!view.Ortho && (pr[a].Z < NearMm || pr[b].Z < NearMm || pr[c].Z < NearMm)) continue;
                var minY = Math.Min(pr[a].Y, Math.Min(pr[b].Y, pr[c].Y));
                var maxY = Math.Max(pr[a].Y, Math.Max(pr[b].Y, pr[c].Y));
                if (maxY < 0 || minY >= h) continue;
                tris.Add((mi, a, b, c, minY, maxY));
            }
        }

        var bands = Math.Max(1, Math.Min(Environment.ProcessorCount * 2, h / 8));
        var bandHeight = (h + bands - 1) / bands;
        Parallel.For(0, bands, band =>
        {
            int y0 = band * bandHeight, y1 = Math.Min(h, y0 + bandHeight);
            foreach (var t in tris)
            {
                if (t.MaxY < y0 || t.MinY >= y1) continue;
                Raster(meshes[t.Mesh], projected[t.Mesh], t.A, t.B, t.C, y0, y1, w, view, color, depth, options);
            }
        });

        Outline(color, depth, w, h);
        var image = new RoomImage(width, height);
        var n = supersample * supersample;
        for (var y = 0; y < height; y++)
            for (var x = 0; x < width; x++)
            {
                var sum = Vector3.Zero;
                for (var j = 0; j < supersample; j++)
                    for (var i = 0; i < supersample; i++)
                        sum += color[(y * supersample + j) * w + x * supersample + i];
                var c = Vector3.Clamp(sum / n, Vector3.Zero, Vector3.One) * 255;
                image.Pixels[y * width + x] = 0xFF000000u | ((uint)c.X << 16) | ((uint)c.Y << 8) | (uint)c.Z;
            }
        return image;
    }

    private static void Raster(RoomMesh m, Vector3[] pr, int ia, int ib, int ic, int y0, int y1, int w, View view, Vector3[] color, float[] depth,
        RoomRenderOptions o)
    {
        Vector3 a = pr[ia], b = pr[ib], c = pr[ic];
        var area = (b.X - a.X) * (c.Y - a.Y) - (c.X - a.X) * (b.Y - a.Y);
        if (MathF.Abs(area) < 1e-6f) return;
        var minX = Math.Max(0, (int)MathF.Floor(Math.Min(a.X, Math.Min(b.X, c.X))));
        var maxX = Math.Min(w - 1, (int)MathF.Ceiling(Math.Max(a.X, Math.Max(b.X, c.X))));
        var minY = Math.Max(y0, (int)MathF.Floor(Math.Min(a.Y, Math.Min(b.Y, c.Y))));
        var maxY = Math.Min(y1 - 1, (int)MathF.Ceiling(Math.Max(a.Y, Math.Max(b.Y, c.Y))));
        if (minX > maxX || minY > maxY) return;
        var inv = 1 / area;
        float iza = view.Ortho ? 1 : 1 / a.Z, izb = view.Ortho ? 1 : 1 / b.Z, izc = view.Ortho ? 1 : 1 / c.Z;
        for (var y = minY; y <= maxY; y++)
        {
            var py = y + 0.5f;
            for (var x = minX; x <= maxX; x++)
            {
                var px = x + 0.5f;
                var w0 = ((b.X - px) * (c.Y - py) - (c.X - px) * (b.Y - py)) * inv;
                var w1 = ((c.X - px) * (a.Y - py) - (a.X - px) * (c.Y - py)) * inv;
                var w2 = 1 - w0 - w1;
                if (w0 < 0 || w1 < 0 || w2 < 0) continue;
                float ba = w0 * iza, bb = w1 * izb, bc = w2 * izc;
                var s = ba + bb + bc;
                var z = view.Ortho ? w0 * a.Z + w1 * b.Z + w2 * c.Z : 1 / s;
                var idx = y * w + x;
                if (z >= depth[idx]) continue;
                ba /= s; bb /= s; bc /= s;
                var p = m.Positions[ia] * ba + m.Positions[ib] * bb + m.Positions[ic] * bc;
                if (Clipped(m.Part, p, o.Clips)) continue;
                var n = m.Normals[ia] * ba + m.Normals[ib] * bb + m.Normals[ic] * bc;
                depth[idx] = z;
                color[idx] = Shade(m, p, n, z, view, o);
            }
        }
    }

    private static bool Clipped(RoomPart part, Vector3 p, IReadOnlyList<RoomClip> clips)
    {
        foreach (var c in clips)
            if (c.Part == part && c.Plane.X * p.X + c.Plane.Y * p.Y + c.Plane.Z * p.Z + c.Plane.W > 0) return true;
        return false;
    }

    private static Vector3 Shade(RoomMesh m, Vector3 p, Vector3 n, float z, View view, RoomRenderOptions o)
    {
        n = n.LengthSquared() > 0 ? Vector3.Normalize(n) : Vector3.UnitY;
        var toEye = view.Ortho ? -view.Forward : Vector3.Normalize(view.Eye - p);
        if (Vector3.Dot(n, toEye) < 0) n = -n;
        var mat = m.Material;
        var baseColor = mat.Color.ToVector();
        var light = 0.30f + 0.16f * (n.Y * 0.5f + 0.5f)
                    + 0.62f * Math.Max(0, Vector3.Dot(n, KeyLight))
                    + 0.18f * Math.Max(0, Vector3.Dot(n, FillLight));
        var col = baseColor * light;
        var half = Vector3.Normalize(KeyLight + toEye);
        col += new Vector3(mat.Gloss * MathF.Pow(Math.Max(0, Vector3.Dot(n, half)), mat.Shininess));
        if (m.Part == RoomPart.Floor)
        {
            var shade = 1f;
            foreach (var (min, max) in o.FloorShadows)
            {
                var dx = Math.Max(0, Math.Max(min.X - p.X, p.X - max.X));
                var dz = Math.Max(0, Math.Max(min.Y - p.Z, p.Z - max.Y));
                shade *= 1 - 0.5f * MathF.Exp(-MathF.Sqrt(dx * dx + dz * dz) / 220);
            }
            // Floor tiles, 600 mm.
            var gx = MathF.Abs(p.X / 600 - MathF.Round(p.X / 600));
            var gz = MathF.Abs(p.Z / 600 - MathF.Round(p.Z / 600));
            if (Math.Min(gx, gz) * 600 < view.PixelMm(z) * 0.6f) shade *= 0.88f;
            col *= shade;
        }
        foreach (var l in o.Lasers)
        {
            if (p.X < l.BoxMin.X || p.Y < l.BoxMin.Y || p.Z < l.BoxMin.Z || p.X > l.BoxMax.X || p.Y > l.BoxMax.Y || p.Z > l.BoxMax.Z) continue;
            var d = MathF.Abs(Vector3.Dot(l.Normal, p) + l.Offset);
            var width = Math.Max(l.HalfWidthMm, view.PixelMm(z) * 0.9f);
            if (d >= width) continue;
            var k = 1 - d / width;
            col = Vector3.Lerp(col, l.Color.ToVector() * 1.25f, 0.92f * k);
        }
        return col;
    }

    /// <summary>Darkens pixels where the depth jumps (outlines round each object, like a technical drawing's silhouette).</summary>
    private static void Outline(Vector3[] color, float[] depth, int w, int h)
    {
        var copy = (float[])depth.Clone();
        Parallel.For(1, h - 1, y =>
        {
            for (var x = 1; x < w - 1; x++)
            {
                var i = y * w + x;
                var d = copy[i];
                if (d == float.MaxValue) continue;
                var far = Math.Max(Math.Max(copy[i - 1], copy[i + 1]), Math.Max(copy[i - w], copy[i + w]));
                if (far > d * 1.04f + 20) color[i] *= 0.62f;
            }
        });
    }
}
