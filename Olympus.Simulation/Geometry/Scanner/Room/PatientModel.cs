using System.Numerics;

namespace Olympus.Simulation.Geometry.Scanner.Room;

/// <summary>
/// The patient on the table as a person (D274): head with hair, nose and ears, neck, a trunk in a hospital gown, arms at the sides (head
/// and neck scans) or above the head (body scans), legs and feet. Sized from the <see cref="PatientBodyProfile"/>, so the centring the
/// console measures is the body drawn. Built lying supine in a body frame (u across to the patient's left, w up from the table, d from
/// the vertex to the heels), then turned to the patient position and placed on the table.
/// </summary>
public static class PatientModel
{
    public static IReadOnlyList<RoomMesh> Build(CtRoomInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        var p = input.Profile;
        var l = (float)p.HeightMm;
        (float W, float T) At(float f)
        {
            var (w, t) = p.At(f * l);
            return ((float)w, (float)t);
        }
        var skin = new RoomMesh("Patient skin", RoomPart.Patient, CtRoomScene.Skin);
        var gown = new RoomMesh("Patient gown", RoomPart.Patient, CtRoomScene.Gown);
        var hair = new RoomMesh("Patient hair", RoomPart.Patient, CtRoomScene.Hair);
        var build = At(0.33f).T / (0.064f * l);   // 1 at a BMI of 22
        var armsUp = input.ArmsUp;
        // Body frame helper: (u, w, d).
        static Vector3 B(float u, float w, float d) => new(u, w, d);

        // Head, hair, face.
        var (hw, ht) = At(0.07f);
        hw *= 0.9f;
        var hc = 0.066f * l;
        RoomShapes.Ellipsoid(skin, B(0, ht, hc), new Vector3(hw, ht, 0.068f * l), 28, 18);
        RoomShapes.Ellipsoid(hair, B(0, ht * 0.97f, hc - 0.010f * l), new Vector3(hw * 1.045f, ht * 0.97f, 0.064f * l), 28, 18);
        RoomShapes.Ellipsoid(skin, B(0, 2 * ht - 0.004f * l, hc + 0.014f * l), new Vector3(0.009f * l, 0.012f * l, 0.017f * l), 12, 8);
        foreach (var s in new[] { -1f, 1f })
            RoomShapes.Ellipsoid(skin, B(s * hw * 0.98f, ht * 0.95f, hc + 0.004f * l), new Vector3(0.006f * l, 0.016f * l, 0.019f * l), 12, 8);

        // Neck.
        var (nw, nt) = At(0.145f);
        RoomShapes.Loft(skin,
        [
            Ring(0, ht * 0.9f, 0.112f * l, nw * 0.9f, nt * 0.95f),
            Ring(0, ht * 0.85f, 0.145f * l, nw * 0.88f, nt * 0.92f),
            Ring(0, At(0.18f).T * 0.95f, 0.178f * l, nw * 1.1f, nt * 1.1f),
        ], 24);

        // Trunk in a gown: narrower than the profile, whose width includes the arms.
        var share = armsUp ? 0.84f : 0.74f;
        var trunk = new List<RoomShapes.Section>();
        foreach (var f in new[] { 0.165f, 0.18f, 0.20f, 0.24f, 0.29f, 0.34f, 0.39f, 0.44f, 0.48f, 0.515f, 0.54f })
        {
            var (w, t) = At(f);
            var shoulder = f < 0.2f ? 0.55f + (f - 0.165f) / 0.035f * 0.45f : 1f;
            trunk.Add(Ring(0, t, f * l, w * share * shoulder, t * (f < 0.18f ? 0.85f : 1f), 2.6f));
        }
        RoomShapes.Loft(gown, trunk, 32);
        var trunkHalf = At(0.3f).W * share;

        // Arms.
        var upper = 0.026f * l * build;
        var fore = 0.020f * l * Math.Max(0.85f, build);
        foreach (var s in new[] { -1f, 1f })
        {
            var shoulder = B(s * (trunkHalf - 0.03f * l), At(0.2f).T * 1.1f, 0.195f * l);
            Vector3 elbow, wrist, hand;
            if (armsUp)
            {
                elbow = B(s * 0.125f * l, 0.10f * l, 0.03f * l);
                wrist = B(s * 0.045f * l, 0.14f * l, -0.015f * l);
                hand = B(s * 0.012f * l, 0.145f * l, -0.03f * l);
            }
            else
            {
                elbow = B(s * (trunkHalf + upper * 0.9f), upper * 1.1f, 0.33f * l);
                wrist = B(s * (trunkHalf + fore * 0.8f), fore * 1.2f, 0.455f * l);
                hand = B(s * (trunkHalf + fore * 0.6f), fore * 1.1f, 0.5f * l);
            }
            RoomShapes.Capsule(gown, shoulder, shoulder + (elbow - shoulder) * 0.3f, upper * 1.12f, upper * 1.08f);
            RoomShapes.Capsule(skin, shoulder, elbow, upper, fore * 1.05f);
            RoomShapes.Capsule(skin, elbow, wrist, fore * 1.05f, fore * 0.75f);
            RoomShapes.Ellipsoid(skin, hand, new Vector3(0.016f * l, 0.012f * l, 0.04f * l), 14, 10);
        }

        // Legs: one tube each from the hip to the ankle, gown shorts over the thighs, feet pointing up.
        foreach (var s in new[] { -1f, 1f })
        {
            var leg = new List<RoomShapes.Section>();
            var shorts = new List<RoomShapes.Section>();
            for (var f = 0.5f; f <= 0.9601f; f += 0.035f)
            {
                var (w, t) = At(f);
                var ru = w * 0.5f;
                var u = s * w * 0.5f;
                var rv = Math.Min(t, ru * 1.15f);
                leg.Add(Ring(u, rv, f * l, ru, rv));
                if (f < 0.62f) shorts.Add(Ring(u, rv, f * l, ru * 1.05f, rv * 1.05f));
            }
            RoomShapes.Loft(skin, leg, 24);
            RoomShapes.Loft(gown, shorts, 24);
            var (aw, _) = At(0.96f);
            RoomShapes.Ellipsoid(skin, B(s * aw * 0.5f, 0.05f * l, 0.972f * l), new Vector3(0.022f * l, 0.05f * l, 0.026f * l), 16, 10);
        }

        Place(input, [skin, gown, hair]);
        return [skin, gown, hair];
    }

    private static RoomShapes.Section Ring(float u, float w, float d, float ru, float rv, float power = 2) =>
        new(new Vector3(u, w, d), Vector3.UnitX, Vector3.UnitY, ru, rv, power);

    /// <summary>Turns the body to the patient position and lays it on the table, its head at the vertex's z.</summary>
    private static void Place(CtRoomInput input, IReadOnlyList<RoomMesh> meshes)
    {
        var angle = input.Position switch
        {
            ScannerPatientPosition.Hfp or ScannerPatientPosition.Ffp => MathF.PI,
            ScannerPatientPosition.Hfdl => -MathF.PI / 2,
            ScannerPatientPosition.Hfdr => MathF.PI / 2,
            _ => 0f,
        };
        var headFirst = ScannerPatientPositions.IsHeadFirst(input.Position);
        var along = headFirst ? -1f : 1f;      // z of a point d from the vertex: vertex + along · d
        var across = headFirst ? 1f : -1f;     // the patient's left is +x head first, −x feet first
        var (cos, sin) = (MathF.Cos(angle), MathF.Sin(angle));
        var pivot = (float)input.Profile.At(0.3 * input.Profile.HeightMm).HalfThicknessMm;
        Vector3 Turn(Vector3 v, bool direction)
        {
            var w = direction ? v.Y : v.Y - pivot;
            var u = v.X * cos - w * sin;
            var w2 = v.X * sin + w * cos;
            return new Vector3(across * u, direction ? w2 : w2 + pivot, along * v.Z);
        }
        var minY = float.MaxValue;
        foreach (var m in meshes)
        {
            for (var i = 0; i < m.Positions.Count; i++)
            {
                m.Positions[i] = Turn(m.Positions[i], false);
                m.Normals[i] = Turn(m.Normals[i], true);
                minY = Math.Min(minY, m.Positions[i].Y);
            }
        }
        var offset = new Vector3(0, (float)input.State.HeightMm - minY, (float)input.VertexZ);
        foreach (var m in meshes) m.Translate(offset);
    }
}
