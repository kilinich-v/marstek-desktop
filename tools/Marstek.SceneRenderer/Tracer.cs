using System.IO.Compression;
using System.Numerics;

namespace Marstek.SceneRenderer;

public struct Rng(uint seed)
{
    private ulong _state = (seed + 1) * 0x9E3779B97F4A7C15UL;

    public float Next()
    {
        _state = _state * 6364136223846793005UL + 1442695040888963407UL;
        var x = (uint)(((_state >> 18) ^ _state) >> 27);
        var r = (int)(_state >> 59);
        x = (x >> r) | (x << (-r & 31));
        return (x >> 8) * (1f / (1 << 24));
    }
}

public sealed class Camera
{
    private readonly Vector3 _forward, _right, _up;
    private readonly float _tanX, _tanY;

    public Camera(Vector3 position, Vector3 target, float verticalDegrees, float aspect)
    {
        Position = position;
        _forward = Vector3.Normalize(target - position);
        _right = Vector3.Normalize(Vector3.Cross(_forward, Vector3.UnitY));
        _up = Vector3.Cross(_right, _forward);
        _tanY = MathF.Tan(verticalDegrees * MathF.PI / 360);
        _tanX = _tanY * aspect;
    }

    public Vector3 Position { get; }

    /// <param name="u">0 at the left edge, 1 at the right.</param>
    /// <param name="v">0 at the top, 1 at the bottom.</param>
    public Vector3 Ray(float u, float v) =>
        Vector3.Normalize(_forward + _right * ((2 * u - 1) * _tanX) + _up * ((1 - 2 * v) * _tanY));

    public Vector2 Project(Vector3 p)
    {
        var d = p - Position;
        var z = Vector3.Dot(d, _forward);
        return new((Vector3.Dot(d, _right) / z / _tanX + 1) / 2, (1 - Vector3.Dot(d, _up) / z / _tanY) / 2);
    }
}

/// <summary>Path tracer that keeps dusk light and lamp light apart, so that the lamps can be switched in the app.</summary>
public sealed class Tracer(Mesh mesh)
{
    private static readonly Vector3 Moon = Vector3.Normalize(new(-0.62f, 0.62f, 0.5f));
    private static readonly Vector3 MoonLight = new Vector3(0.36f, 0.50f, 0.78f) * 0.34f;
    private static readonly Vector3 Haze = new(0.085f, 0.13f, 0.21f);

    private readonly Bvh _bvh = new(mesh.Tris);
    private readonly Material[] _materials = [.. mesh.Materials];
    private readonly RectLight[] _lights = [.. mesh.Lights];

    public bool IsSky(Vector3 origin, Vector3 direction)
    {
        var distance = float.MaxValue;
        return _bvh.Hit(origin, direction, ref distance, true) < 0;
    }

    public void Trace(Vector3 origin, Vector3 dir, ref Rng rng, out Vector3 dusk, out Vector3 lamps)
    {
        dusk = lamps = Vector3.Zero;
        Span<float> weights = stackalloc float[_lights.Length];
        var through = Vector3.One;
        var (mirrorLike, primary, panes) = (true, true, 0);
        for (var depth = 0; depth < 7; depth++)
        {
            var distance = float.MaxValue;
            var hit = _bvh.Hit(origin, dir, ref distance);
            if (hit < 0)
            {
                dusk += through * Sky(dir);
                break;
            }
            ref readonly var tri = ref _bvh[hit];
            var material = _materials[tri.Material];
            var point = origin + dir * distance;
            var normal = Vector3.Dot(tri.N, dir) > 0 ? -tri.N : tri.N;

            if (primary && distance > 26)
            {
                var clear = MathF.Exp(-(distance - 26) * 0.022f);
                dusk += through * Haze * (1 - clear);
                through *= clear;
            }

            if (material.Kind is Kind.Lamp or Kind.Glow)
            {
                // Diffuse surfaces already sampled the lamps directly.
                if (mirrorLike) lamps += Limit(through * material.Albedo, primary ? 40 : 3);
                break;
            }
            if (material.Kind == Kind.Glass)
            {
                if (++panes > 8) break;
                var f = Schlick(0.04f, -Vector3.Dot(normal, dir));
                f = 2 * f / (1 + f);
                if (rng.Next() < f)
                {
                    dir = Vector3.Reflect(dir, normal);
                    origin = point + normal * 1e-3f;
                }
                else
                {
                    through *= material.Albedo;
                    origin = point - normal * 1e-3f;
                }
                depth--;
                continue;
            }
            primary = false;

            var (albedo, roughness) = Surface(material, point, normal);
            var fresnel = material.Metal ? 0.92f : Schlick(material.F0, -Vector3.Dot(normal, dir)) * (1 - 0.75f * roughness);
            if (material.Kind != Kind.Leaf && rng.Next() < fresnel)
            {
                var half = SampleHalf(normal, roughness, ref rng);
                var next = Vector3.Reflect(dir, half);
                if (Vector3.Dot(next, normal) <= 0) break;
                if (material.Metal) through *= albedo;
                (dir, origin, mirrorLike) = (next, point + normal * 1e-3f, true);
                continue;
            }

            through *= albedo;
            // Light also passes through leaves and grass.
            if (material.Kind == Kind.Leaf && rng.Next() < 0.4f) normal = -normal;
            origin = point + normal * 1.5e-3f;
            mirrorLike = false;

            var facing = Vector3.Dot(normal, Moon);
            if (facing > 0)
            {
                var toward = Vector3.Normalize(Moon + 0.035f * new Vector3(rng.Next() - 0.5f, rng.Next() - 0.5f, rng.Next() - 0.5f));
                dusk += through * MoonLight * facing * Visibility(origin, toward, float.MaxValue);
            }
            // Nearby bright lamps are picked more often: this removes most of the grain.
            var total = 0f;
            for (var i = 0; i < _lights.Length; i++) total += weights[i] = Weight(_lights[i], origin, normal);
            if (total <= 0) goto bounce;
            var pick = rng.Next() * total;
            var chosen = 0;
            while (chosen < _lights.Length - 1 && (pick -= weights[chosen]) > 0) chosen++;
            if (weights[chosen] <= 0) goto bounce;
            var light = _lights[chosen];
            var to = light.Corner + light.U * rng.Next() + light.V * rng.Next() - origin;
            var squared = to.LengthSquared();
            var far = MathF.Sqrt(squared);
            to /= far;
            var (cos, cosLight) = (Vector3.Dot(normal, to), -Vector3.Dot(light.Normal, to));
            if (cos > 0 && cosLight > 0)
            {
                var strength = cos * cosLight * light.Area * total / weights[chosen] / (MathF.PI * MathF.Max(squared, 0.02f));
                lamps += Limit(through * light.Radiance * strength * Visibility(origin, to, far - 0.01f), 4);
            }

        bounce:
            if (depth > 2)
            {
                var keep = MathF.Min(0.95f, MathF.Max(through.X, MathF.Max(through.Y, through.Z)) * 1.4f);
                if (rng.Next() > keep) break;
                through /= keep;
            }
            dir = SampleCosine(normal, ref rng);
        }
    }

    private static float Weight(RectLight light, Vector3 origin, Vector3 normal)
    {
        var to = light.Corner + (light.U + light.V) / 2 - origin;
        var reach = (light.U.Length() + light.V.Length()) / 2;
        if (Vector3.Dot(to, light.Normal) >= 0 || Vector3.Dot(to, normal) <= -reach) return 0;
        return light.Radiance.X * light.Area / (to.LengthSquared() + light.Area);
    }

    private float Visibility(Vector3 origin, Vector3 dir, float distance)
    {
        var clear = 1f;
        for (var i = 0; i < 5; i++)
        {
            var d = distance;
            var hit = _bvh.Hit(origin, dir, ref d);
            if (hit < 0) return clear;
            if (_materials[_bvh[hit].Material].Kind != Kind.Glass) return 0;
            clear *= 0.86f;
            origin += dir * (d + 1e-3f);
            distance -= d + 1e-3f;
        }
        return 0;
    }

    private static Vector3 Sky(Vector3 d)
    {
        var y = MathF.Max(d.Y, 0);
        var zenith = new Vector3(0.010f, 0.022f, 0.058f);
        var middle = new Vector3(0.030f, 0.072f, 0.155f);
        var horizon = new Vector3(0.115f, 0.175f, 0.265f);
        var sky = Vector3.Lerp(horizon, middle, MathF.Min(1, MathF.Pow(y * 4.2f, 0.7f)));
        sky = Vector3.Lerp(sky, zenith, MathF.Min(1, MathF.Pow(y * 1.5f, 0.9f)));
        // Last light of the sunset behind the house
        var west = MathF.Max(0, Vector3.Dot(Vector3.Normalize(new Vector3(d.X, 0, d.Z)), Vector3.Normalize(new(0.45f, 0, -1))));
        return sky + new Vector3(0.36f, 0.165f, 0.075f) * MathF.Pow(west, 5) * MathF.Exp(-y * 9);
    }

    private static (Vector3 Albedo, float Roughness) Surface(Material m, Vector3 p, Vector3 n)
    {
        switch (m.Kind)
        {
            case Kind.Stucco:
                return (m.Albedo * (0.94f + 0.08f * Noise(p * 9)), m.Roughness);
            case Kind.Wood:
                var board = Hash((int)MathF.Floor((MathF.Abs(n.X) > 0.5f ? p.Z : p.X) * 8), 3, 1);
                return (m.Albedo * (0.62f + 0.35f * board + 0.3f * Noise(new(p.X * 38, p.Y * 2.2f, p.Z * 38))), m.Roughness);
            case Kind.Floor:
                var plank = Hash((int)MathF.Floor(p.X * 6), (int)MathF.Floor(p.Z * 0.7f + Hash((int)MathF.Floor(p.X * 6), 0, 0) * 3), 2);
                return (m.Albedo * (0.7f + 0.3f * plank + 0.2f * Noise(new(p.X * 40, 0, p.Z * 3))), m.Roughness);
            case Kind.Concrete:
                var stain = Noise(p * 1.7f) * 0.6f + Noise(p * 7) * 0.4f;
                return (m.Albedo * (0.72f + 0.42f * stain), Math.Clamp(m.Roughness + 0.4f * (stain - 0.35f), 0.08f, 0.8f));
            case Kind.Lawn:
                return (m.Albedo * (0.6f + 0.7f * Noise(p * 0.6f)), 1);
            default:
                return (m.Albedo, m.Roughness);
        }
    }

    private static float Schlick(float f0, float cos)
    {
        var x = 1 - Math.Clamp(cos, 0, 1);
        return f0 + (1 - f0) * x * x * x * x * x;
    }

    private static Vector3 Limit(Vector3 v, float max)
    {
        var peak = MathF.Max(v.X, MathF.Max(v.Y, v.Z));
        return peak > max ? v * (max / peak) : v;
    }

    private static (Vector3 U, Vector3 V) Basis(Vector3 n)
    {
        var u = Vector3.Normalize(Vector3.Cross(MathF.Abs(n.Y) > 0.9f ? Vector3.UnitX : Vector3.UnitY, n));
        return (u, Vector3.Cross(n, u));
    }

    private static Vector3 SampleCosine(Vector3 n, ref Rng rng)
    {
        var (u, v) = Basis(n);
        var r = rng.Next();
        var (s, c) = MathF.SinCos(MathF.Tau * rng.Next());
        return Vector3.Normalize((u * c + v * s) * MathF.Sqrt(r) + n * MathF.Sqrt(1 - r));
    }

    private static Vector3 SampleHalf(Vector3 n, float roughness, ref Rng rng)
    {
        var a = roughness * roughness;
        var r = rng.Next();
        var cos = MathF.Sqrt((1 - r) / (1 + (a * a - 1) * r));
        var sin = MathF.Sqrt(MathF.Max(0, 1 - cos * cos));
        var (u, v) = Basis(n);
        var (s, c) = MathF.SinCos(MathF.Tau * rng.Next());
        return Vector3.Normalize((u * c + v * s) * sin + n * cos);
    }

    private static float Hash(int x, int y, int z)
    {
        var h = (uint)(x * 374761393 + y * 668265263 + z * 2147483647);
        h = (h ^ (h >> 13)) * 1274126177;
        return ((h ^ (h >> 16)) & 0xFFFFFF) / 16777216f;
    }

    private static float Noise(Vector3 p)
    {
        var (x, y, z) = ((int)MathF.Floor(p.X), (int)MathF.Floor(p.Y), (int)MathF.Floor(p.Z));
        var f = p - new Vector3(x, y, z);
        f = f * f * (new Vector3(3) - 2 * f);
        float L(float a, float b, float t) => a + (b - a) * t;
        float Plane(int k) => L(L(Hash(x, y, k), Hash(x + 1, y, k), f.X), L(Hash(x, y + 1, k), Hash(x + 1, y + 1, k), f.X), f.Y);
        return L(Plane(z), Plane(z + 1), f.Z);
    }
}

public static class Picture
{
    /// <summary>Bloom, filmic tone curve and a light vignette, saved as an 8-bit PNG.</summary>
    public static void Save(string path, Vector3[] light, int width, int height)
    {
        var bloom = Blur([.. light.Select(c => Vector3.Max(c - new Vector3(0.8f), Vector3.Zero))], width, height, Math.Max(1, width / 110));
        var raw = new byte[height * (1 + width * 3)];
        Parallel.For(0, height, y =>
        {
            var o = y * (1 + width * 3) + 1;
            for (var x = 0; x < width; x++)
            {
                var (dx, dy) = (2f * x / width - 1, 2f * y / height - 1);
                var c = (light[y * width + x] + bloom[y * width + x] * 0.35f) * 2.1f * (1 - 0.16f * (dx * dx + dy * dy));
                c = c * (2.51f * c + new Vector3(0.03f)) / (c * (2.43f * c + new Vector3(0.59f)) + new Vector3(0.14f));
                for (var k = 0; k < 3; k++)
                    raw[o++] = (byte)(MathF.Pow(Math.Clamp(c[k], 0, 1), 1 / 2.2f) * 255 + 0.5f);
            }
        });
        using var file = File.Create(path);
        file.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        Chunk(file, "IHDR", [.. Big(width), .. Big(height), 8, 2, 0, 0, 0]);
        using var packed = new MemoryStream();
        using (var z = new ZLibStream(packed, CompressionLevel.Optimal, true)) z.Write(raw);
        Chunk(file, "IDAT", packed.ToArray());
        Chunk(file, "IEND", []);
    }

    private static Vector3[] Blur(Vector3[] source, int width, int height, int radius)
    {
        for (var pass = 0; pass < 3; pass++)
        {
            var (input, across) = (source, new Vector3[source.Length]);
            Parallel.For(0, height, y =>
            {
                for (var x = 0; x < width; x++)
                {
                    var sum = Vector3.Zero;
                    for (var k = -radius; k <= radius; k++) sum += input[y * width + Math.Clamp(x + k, 0, width - 1)];
                    across[y * width + x] = sum / (2 * radius + 1);
                }
            });
            var down = new Vector3[source.Length];
            Parallel.For(0, height, y =>
            {
                for (var x = 0; x < width; x++)
                {
                    var sum = Vector3.Zero;
                    for (var k = -radius; k <= radius; k++) sum += across[Math.Clamp(y + k, 0, height - 1) * width + x];
                    down[y * width + x] = sum / (2 * radius + 1);
                }
            });
            source = down;
        }
        return source;
    }

    private static byte[] Big(int v) => [(byte)(v >> 24), (byte)(v >> 16), (byte)(v >> 8), (byte)v];

    private static void Chunk(Stream s, string type, byte[] data)
    {
        byte[] body = [.. System.Text.Encoding.ASCII.GetBytes(type), .. data];
        s.Write(Big(data.Length));
        s.Write(body);
        var crc = 0xFFFFFFFFu;
        foreach (var b in body)
        {
            crc ^= b;
            for (var k = 0; k < 8; k++) crc = (crc & 1) != 0 ? 0xEDB88320u ^ (crc >> 1) : crc >> 1;
        }
        s.Write(Big((int)~crc));
    }
}
