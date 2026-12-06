using System.Numerics;

namespace Olympus.Simulation.Geometry.Scanner.Room;

/// <summary>A colour as linear 0–1 channels.</summary>
public readonly record struct RoomColor(float R, float G, float B)
{
    /// <summary>A colour from 0–255 channels.</summary>
    public static RoomColor Rgb(byte r, byte g, byte b) => new(r / 255f, g / 255f, b / 255f);

    public Vector3 ToVector() => new(R, G, B);
}

/// <summary>What a surface looks like: its colour and how glossy it is (0 matte, 1 a strong highlight).</summary>
public sealed record RoomMaterial(RoomColor Color, float Gloss = 0.15f, float Shininess = 24);

/// <summary>Which part of the room a mesh belongs to (the views cut some parts away, and the floor takes contact shadows).</summary>
public enum RoomPart { Floor, Gantry, Couch, Patient }

/// <summary>
/// One mesh of the scanner room (D274): triangles with a normal per vertex, in room millimetres (x across the table, y up from the
/// floor, z along the table, + into the gantry, 0 at the scan plane).
/// </summary>
public sealed class RoomMesh(string name, RoomPart part, RoomMaterial material)
{
    public string Name { get; } = name;
    public RoomPart Part { get; } = part;
    public RoomMaterial Material { get; } = material;
    public List<Vector3> Positions { get; } = [];
    public List<Vector3> Normals { get; } = [];
    public List<int> Indices { get; } = [];

    public int TriangleCount => Indices.Count / 3;

    public int Add(Vector3 position, Vector3 normal)
    {
        Positions.Add(position);
        Normals.Add(normal);
        return Positions.Count - 1;
    }

    public void Triangle(int a, int b, int c)
    {
        Indices.Add(a);
        Indices.Add(b);
        Indices.Add(c);
    }

    public void Quad(int a, int b, int c, int d)
    {
        Triangle(a, b, c);
        Triangle(a, c, d);
    }

    /// <summary>Sets each vertex normal to the average of the faces around it (smooth shading), from <paramref name="fromVertex"/> on.</summary>
    public void SmoothNormals(int fromVertex = 0, int fromIndex = 0)
    {
        for (var i = fromVertex; i < Normals.Count; i++) Normals[i] = Vector3.Zero;
        for (var i = fromIndex; i < Indices.Count; i += 3)
        {
            int a = Indices[i], b = Indices[i + 1], c = Indices[i + 2];
            var n = Vector3.Cross(Positions[b] - Positions[a], Positions[c] - Positions[a]);
            if (a >= fromVertex) Normals[a] += n;
            if (b >= fromVertex) Normals[b] += n;
            if (c >= fromVertex) Normals[c] += n;
        }
        for (var i = fromVertex; i < Normals.Count; i++)
            Normals[i] = Normals[i].LengthSquared() > 0 ? Vector3.Normalize(Normals[i]) : Vector3.UnitY;
    }

    /// <summary>The lowest and highest corner of the mesh.</summary>
    public (Vector3 Min, Vector3 Max) Bounds()
    {
        var min = new Vector3(float.MaxValue);
        var max = new Vector3(float.MinValue);
        foreach (var p in Positions)
        {
            min = Vector3.Min(min, p);
            max = Vector3.Max(max, p);
        }
        return (min, max);
    }

    /// <summary>Moves every vertex by <paramref name="offset"/>.</summary>
    public void Translate(Vector3 offset)
    {
        for (var i = 0; i < Positions.Count; i++) Positions[i] += offset;
    }
}

/// <summary>Shapes the room is built from (D274): boxes, ellipsoids, capsules and lofts with superellipse cross-sections.</summary>
public static class RoomShapes
{
    /// <summary>An axis-aligned box with flat faces.</summary>
    public static void Box(RoomMesh m, Vector3 min, Vector3 max)
    {
        void Face(Vector3 n, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            int i = m.Add(a, n), j = m.Add(b, n), k = m.Add(c, n), l = m.Add(d, n);
            m.Quad(i, j, k, l);
        }
        var (x0, y0, z0) = (min.X, min.Y, min.Z);
        var (x1, y1, z1) = (max.X, max.Y, max.Z);
        Face(Vector3.UnitY, new(x0, y1, z0), new(x0, y1, z1), new(x1, y1, z1), new(x1, y1, z0));
        Face(-Vector3.UnitY, new(x0, y0, z0), new(x1, y0, z0), new(x1, y0, z1), new(x0, y0, z1));
        Face(Vector3.UnitX, new(x1, y0, z0), new(x1, y1, z0), new(x1, y1, z1), new(x1, y0, z1));
        Face(-Vector3.UnitX, new(x0, y0, z0), new(x0, y0, z1), new(x0, y1, z1), new(x0, y1, z0));
        Face(Vector3.UnitZ, new(x0, y0, z1), new(x1, y0, z1), new(x1, y1, z1), new(x0, y1, z1));
        Face(-Vector3.UnitZ, new(x0, y0, z0), new(x0, y1, z0), new(x1, y1, z0), new(x1, y0, z0));
    }

    /// <summary>An ellipsoid with radii along x, y and z.</summary>
    public static void Ellipsoid(RoomMesh m, Vector3 centre, Vector3 radii, int segments = 24, int rings = 14)
    {
        var start = m.Positions.Count;
        for (var r = 0; r <= rings; r++)
        {
            var phi = MathF.PI * r / rings;
            for (var s = 0; s <= segments; s++)
            {
                var th = 2 * MathF.PI * s / segments;
                var unit = new Vector3(MathF.Sin(phi) * MathF.Cos(th), MathF.Cos(phi), MathF.Sin(phi) * MathF.Sin(th));
                var n = Vector3.Normalize(unit / radii);
                m.Add(centre + unit * radii, n);
            }
        }
        for (var r = 0; r < rings; r++)
            for (var s = 0; s < segments; s++)
            {
                int a = start + r * (segments + 1) + s, b = a + segments + 1;
                m.Quad(a, a + 1, b + 1, b);
            }
    }

    /// <summary>A rounded rod from <paramref name="a"/> to <paramref name="b"/>, radius <paramref name="ra"/> to <paramref name="rb"/>.</summary>
    public static void Capsule(RoomMesh m, Vector3 a, Vector3 b, float ra, float rb, int segments = 18)
    {
        Ellipsoid(m, a, new Vector3(ra), segments, 10);
        Ellipsoid(m, b, new Vector3(rb), segments, 10);
        var axis = b - a;
        if (axis.LengthSquared() < 1e-6f) return;
        var w = Vector3.Normalize(axis);
        var u = Vector3.Normalize(Vector3.Cross(MathF.Abs(w.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX, w));
        var v = Vector3.Cross(w, u);
        var start = m.Positions.Count;
        for (var s = 0; s <= segments; s++)
        {
            var th = 2 * MathF.PI * s / segments;
            var dir = u * MathF.Cos(th) + v * MathF.Sin(th);
            m.Add(a + dir * ra, dir);
            m.Add(b + dir * rb, dir);
        }
        for (var s = 0; s < segments; s++)
        {
            int i = start + 2 * s;
            m.Quad(i, i + 2, i + 3, i + 1);
        }
    }

    /// <summary>One cross-section of a loft: its centre, the two axes of the section, the radii along them and the superellipse power (2 an ellipse, larger squarer).</summary>
    public readonly record struct Section(Vector3 Centre, Vector3 U, Vector3 V, float Ru, float Rv, float Power = 2);

    /// <summary>A smooth tube through <paramref name="sections"/>, closed at both ends.</summary>
    public static void Loft(RoomMesh m, IReadOnlyList<Section> sections, int segments = 28)
    {
        if (sections.Count < 2) return;
        var startV = m.Positions.Count;
        var startI = m.Indices.Count;
        foreach (var s in sections)
            for (var k = 0; k < segments; k++)
            {
                var th = 2 * MathF.PI * k / segments;
                var (c, sn) = (MathF.Cos(th), MathF.Sin(th));
                var e = 2 / s.Power;
                var x = MathF.Sign(c) * MathF.Pow(MathF.Abs(c), e) * s.Ru;
                var y = MathF.Sign(sn) * MathF.Pow(MathF.Abs(sn), e) * s.Rv;
                m.Add(s.Centre + s.U * x + s.V * y, Vector3.Zero);
            }
        for (var r = 0; r < sections.Count - 1; r++)
            for (var k = 0; k < segments; k++)
            {
                int a = startV + r * segments + k, b = startV + r * segments + (k + 1) % segments;
                m.Quad(a, b, b + segments, a + segments);
            }
        // End caps: fans to the centres.
        var first = m.Add(sections[0].Centre, Vector3.Zero);
        var last = m.Add(sections[^1].Centre, Vector3.Zero);
        var lastRing = startV + (sections.Count - 1) * segments;
        for (var k = 0; k < segments; k++)
        {
            m.Triangle(first, startV + (k + 1) % segments, startV + k);
            m.Triangle(last, lastRing + k, lastRing + (k + 1) % segments);
        }
        m.SmoothNormals(startV, startI);
    }
}
