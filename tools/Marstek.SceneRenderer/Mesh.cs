using System.Numerics;

namespace Marstek.SceneRenderer;

public enum Kind { Matte, Leaf, Glass, Lamp, Glow, Stucco, Wood, Concrete, Lawn, Floor }

/// <param name="Albedo">Diffuse colour, or emitted radiance for lamps.</param>
/// <param name="F0">Reflectance at normal incidence. Metals tint it with the albedo.</param>
public sealed record Material(Kind Kind, Vector3 Albedo, float Roughness = 0.6f, float F0 = 0.04f, bool Metal = false);

public struct Tri
{
    public Vector3 A, E1, E2, N;
    public int Material;
}

public sealed record RectLight(Vector3 Corner, Vector3 U, Vector3 V, Vector3 Normal, Vector3 Radiance)
{
    public float Area { get; } = Vector3.Cross(U, V).Length();
}

public sealed class Mesh
{
    public List<Tri> Tris { get; } = [];
    public List<Material> Materials { get; } = [];
    public List<RectLight> Lights { get; } = [];

    public int Add(Material m)
    {
        Materials.Add(m);
        return Materials.Count - 1;
    }

    public void Triangle(Vector3 a, Vector3 b, Vector3 c, int m)
    {
        var n = Vector3.Cross(b - a, c - a);
        if (n.LengthSquared() < 1e-14f) return;
        Tris.Add(new Tri { A = a, E1 = b - a, E2 = c - a, N = Vector3.Normalize(n), Material = m });
    }

    public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, int m)
    {
        Triangle(a, b, c, m);
        Triangle(a, c, d, m);
    }

    public void Box(float x0, float y0, float z0, float x1, float y1, float z1, int m, float bevel = 0.012f) =>
        Box(new((x0 + x1) / 2, (y0 + y1) / 2, (z0 + z1) / 2), new((x1 - x0) / 2, (y1 - y0) / 2, (z1 - z0) / 2), m, bevel, Vector3.UnitX, Vector3.UnitY);

    /// <summary>Box with chamfered edges: the chamfers catch the highlights that real edges have.</summary>
    public void Box(Vector3 center, Vector3 half, int m, float bevel, Vector3 right, Vector3 up)
    {
        var back = Vector3.Cross(right, up);
        bevel = MathF.Min(bevel, MathF.Min(half.X, MathF.Min(half.Y, half.Z)) * 0.5f);
        Vector3 P(float x, float y, float z) => center + right * x + up * y + back * z;
        void Face(Vector3 a, Vector3 b, Vector3 c, Vector3 d) => Quad(a, b, c, d, m);
        var (h, i) = (half, half - new Vector3(bevel));
        for (var s = -1; s <= 1; s += 2)
        {
            Face(P(s * h.X, -i.Y, -i.Z), P(s * h.X, i.Y, -i.Z), P(s * h.X, i.Y, i.Z), P(s * h.X, -i.Y, i.Z));
            Face(P(-i.X, s * h.Y, -i.Z), P(i.X, s * h.Y, -i.Z), P(i.X, s * h.Y, i.Z), P(-i.X, s * h.Y, i.Z));
            Face(P(-i.X, -i.Y, s * h.Z), P(i.X, -i.Y, s * h.Z), P(i.X, i.Y, s * h.Z), P(-i.X, i.Y, s * h.Z));
            for (var t = -1; t <= 1; t += 2)
            {
                Face(P(s * h.X, t * i.Y, -i.Z), P(s * h.X, t * i.Y, i.Z), P(s * i.X, t * h.Y, i.Z), P(s * i.X, t * h.Y, -i.Z));
                Face(P(s * h.X, -i.Y, t * i.Z), P(s * h.X, i.Y, t * i.Z), P(s * i.X, i.Y, t * h.Z), P(s * i.X, -i.Y, t * h.Z));
                Face(P(-i.X, s * h.Y, t * i.Z), P(i.X, s * h.Y, t * i.Z), P(i.X, s * i.Y, t * h.Z), P(-i.X, s * i.Y, t * h.Z));
                for (var u = -1; u <= 1; u += 2)
                    Triangle(P(s * h.X, t * i.Y, u * i.Z), P(s * i.X, t * h.Y, u * i.Z), P(s * i.X, t * i.Y, u * h.Z), m);
            }
        }
    }

    public void Rod(Vector3 from, Vector3 to, float radius, int m, int sides = 8, float endRadius = -1)
    {
        if (endRadius < 0) endRadius = radius;
        var axis = Vector3.Normalize(to - from);
        var u = Vector3.Normalize(Vector3.Cross(axis, MathF.Abs(axis.Y) > 0.9f ? Vector3.UnitX : Vector3.UnitY));
        var v = Vector3.Cross(axis, u);
        for (var i = 0; i < sides; i++)
        {
            var (s0, c0) = MathF.SinCos(MathF.Tau * i / sides);
            var (s1, c1) = MathF.SinCos(MathF.Tau * (i + 1) / sides);
            var d0 = u * c0 + v * s0;
            var d1 = u * c1 + v * s1;
            Quad(from + d0 * radius, from + d1 * radius, to + d1 * endRadius, to + d0 * endRadius, m);
            Triangle(to, to + d0 * endRadius, to + d1 * endRadius, m);
        }
    }

    public void Ball(Vector3 center, float radius, int m, int rings = 12)
    {
        Vector3 P(int i, int j)
        {
            var (st, ct) = MathF.SinCos(MathF.PI * i / rings);
            var (sp, cp) = MathF.SinCos(MathF.Tau * j / (rings * 2));
            return center + radius * new Vector3(st * cp, ct, st * sp);
        }
        for (var i = 0; i < rings; i++)
            for (var j = 0; j < rings * 2; j++)
                Quad(P(i, j), P(i + 1, j), P(i + 1, j + 1), P(i, j + 1), m);
    }

    /// <summary>A lamp panel that lights the scene and is visible itself.</summary>
    public void Panel(Vector3 corner, Vector3 u, Vector3 v, Vector3 normal, Vector3 radiance)
    {
        Lights.Add(new(corner, u, v, normal, radiance));
        Quad(corner, corner + u, corner + u + v, corner + v, Add(new(Kind.Lamp, radiance)));
    }
}
