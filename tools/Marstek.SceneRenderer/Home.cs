using System.Numerics;

namespace Marstek.SceneRenderer;

/// <summary>The modelled scene. Metres, Y up, the camera looks towards -Z.</summary>
public static class Home
{
    public static readonly Vector3 Battery = new(-1.0f, 0.12f, 3.15f);
    private const float BatteryWidth = 1.3f, BatteryHeight = 2.1f, BatteryDepth = 0.55f;
    private const float RouteZ = 4.55f;

    /// <summary>Energy routes along the inlaid channels, and the battery window that shows the charge.</summary>
    public static readonly Vector3[] GridRoute =
        [new(-7.4f, 2.4f, -4.6f), new(-7.4f, 0.1f, -4.6f), new(-7.4f, 0.1f, RouteZ), new(Battery.X - 0.2f, 0.17f, RouteZ), new(Battery.X - 0.2f, 0.17f, Battery.Z + 0.27f)];
    public static readonly Vector3[] HomeRoute =
        [new(Battery.X + 0.2f, 0.17f, Battery.Z + 0.27f), new(Battery.X + 0.2f, 0.17f, RouteZ), new(3.0f, 0.17f, RouteZ), new(3.0f, 0.17f, 3.13f), new(3.0f, 1.5f, 3.13f)];
    public static readonly Vector3[] BatteryWindow =
        [Window(-1, 0), Window(1, 0), Window(1, 1), Window(-1, 1)];

    private static Vector3 Window(int side, int top) =>
        new(Battery.X + side * 0.36f, Battery.Y + 0.4f + top * 1.3f, Battery.Z + BatteryDepth / 2 + 0.012f);

    public static Mesh Build()
    {
        var m = new Mesh();
        var random = new Random(11);
        float R(float a, float b) => a + (b - a) * random.NextSingle();

        var stucco = m.Add(new(Kind.Stucco, new(0.80f, 0.79f, 0.76f), 0.9f));
        var roof = m.Add(new(Kind.Matte, new(0.055f, 0.062f, 0.072f), 0.38f, 0.06f));
        var metal = m.Add(new(Kind.Matte, new(0.035f, 0.038f, 0.043f), 0.35f, 0.05f));
        var steel = m.Add(new(Kind.Matte, new(0.55f, 0.58f, 0.62f), 0.35f, 0.6f, true));
        var wood = m.Add(new(Kind.Wood, new(0.46f, 0.25f, 0.12f), 0.55f));
        var darkWood = m.Add(new(Kind.Wood, new(0.20f, 0.11f, 0.06f), 0.5f));
        var concrete = m.Add(new(Kind.Concrete, new(0.36f, 0.37f, 0.38f), 0.22f, 0.05f));
        var lawn = m.Add(new(Kind.Lawn, new(0.035f, 0.075f, 0.022f), 1));
        var glass = m.Add(new(Kind.Glass, new(0.94f, 0.97f, 0.96f), 0));
        var floor = m.Add(new(Kind.Floor, new(0.42f, 0.27f, 0.15f), 0.3f));
        var white = m.Add(new(Kind.Matte, new(0.78f, 0.75f, 0.70f), 0.8f));
        var fabric = m.Add(new(Kind.Matte, new(0.22f, 0.27f, 0.31f), 0.95f));
        var cushion = m.Add(new(Kind.Matte, new(0.70f, 0.36f, 0.12f), 0.95f));
        var rug = m.Add(new(Kind.Matte, new(0.60f, 0.55f, 0.47f), 1));
        var glow = m.Add(new(Kind.Glow, new Vector3(1f, 0.72f, 0.38f) * 9));
        var body = m.Add(new(Kind.Matte, new(0.115f, 0.125f, 0.14f), 0.32f, 0.06f));
        var panel = m.Add(new(Kind.Matte, new(0.012f, 0.014f, 0.017f), 0.08f, 0.06f));
        var warm = new Vector3(1f, 0.66f, 0.34f);

        // Ground
        m.Quad(new(-160, 0, 60), new(160, 0, 60), new(160, 0, -160), new(-160, 0, -160), lawn);
        for (var x = -3.6f; x < 9.3f; x += 1.29f)
            for (var z = 2.0f; z < 5.5f; z += 1.2f)
                m.Box(x, -0.1f, z, x + 1.27f, 0.12f, z + 1.18f, concrete, 0.015f);
        for (var i = 0; i < 5; i++)
            m.Box(4.0f + i % 2 * 0.25f, -0.1f, 6.1f + i * 1.15f, 6.4f + i % 2 * 0.25f, 0.05f, 6.95f + i * 1.15f, concrete, 0.03f);

        // Main gabled volume, glazed towards the garden
        const float left = 2.5f, right = 8.7f, eaves = 3.05f, ridge = 6.0f, middle = (left + right) / 2, front = 3.0f, rear = -4f;
        m.Box(left, 0, rear, left + 0.3f, eaves, front, stucco);
        m.Box(right - 0.3f, 0, rear, right, eaves, front, stucco);
        m.Box(left, 0, front - 0.35f, left + 0.95f, eaves, front, stucco);
        m.Box(right - 0.95f, 0, front - 0.35f, right, eaves, front, stucco);
        m.Box(left, 0, rear, right, eaves, rear + 0.3f, stucco);
        m.Triangle(new(left, eaves, rear + 0.3f), new(right, eaves, rear + 0.3f), new(middle, ridge, rear + 0.3f), white);
        m.Box(left + 0.3f, 0, rear, right - 0.3f, 0.13f, front - 0.1f, floor);
        m.Box(left + 0.3f, eaves - 0.05f, front - 0.3f, right - 0.3f, eaves + 0.17f, front - 0.08f, metal);

        var slope = Vector3.Normalize(new Vector3(middle - left, ridge - eaves, 0));
        var length = (new Vector3(middle - left, ridge - eaves, 0)).Length() + 0.45f;
        for (var side = -1; side <= 1; side += 2)
        {
            var along = new Vector3(side * slope.X, -slope.Y, 0);
            var up = new Vector3(side * slope.Y, slope.X, 0);
            var center = new Vector3(middle, ridge + 0.12f, (front + rear) / 2 + 0.15f) + along * length / 2;
            m.Box(center, new(length / 2, 0.10f, (front - rear) / 2 + 0.55f), roof, 0.02f, along * side, up);
            for (var z = rear - 0.3f; z < front + 0.65f; z += 0.42f)
                m.Box(center + up * 0.115f + new Vector3(0, 0, z - center.Z), new(length / 2, 0.028f, 0.014f), roof, 0.004f, along * side, up);
            // White soffit board that frames the gable
            m.Box(center - up * 0.13f + new Vector3(0, 0, 0.02f), new(length / 2 - 0.1f, 0.03f, (front - rear) / 2 + 0.45f), white, 0.005f, along * side, up);
        }
        m.Box(7.1f, 4.2f, -2.2f, 7.8f, 6.6f, -1.4f, stucco);
        m.Box(7.02f, 6.6f, -2.28f, 7.88f, 6.72f, -1.32f, metal);

        // Glazing and frames
        var glassZ = front - 0.16f;
        m.Quad(new(left + 0.9f, 0.1f, glassZ), new(right - 0.9f, 0.1f, glassZ), new(right - 0.9f, eaves, glassZ), new(left + 0.9f, eaves, glassZ), glass);
        m.Triangle(new(left + 0.1f, eaves, glassZ), new(right - 0.1f, eaves, glassZ), new(middle, ridge, glassZ), glass);
        for (var i = 0; i <= 4; i++)
        {
            var x = left + 0.95f + (right - left - 1.9f) * i / 4;
            m.Box(x - 0.035f, 0.1f, glassZ - 0.05f, x + 0.035f, eaves, glassZ + 0.05f, metal, 0.006f);
            var top = ridge - MathF.Abs(x - middle) / (middle - left) * (ridge - eaves);
            m.Box(x - 0.03f, eaves, glassZ - 0.05f, x + 0.03f, top, glassZ + 0.05f, metal, 0.006f);
        }

        // Living room
        m.Box(left + 0.3f, 2.72f, rear, right - 0.3f, 2.86f, -0.6f, white);
        m.Panel(new(3.6f, 2.71f, -3.2f), new(4, 0, 0), new(0, 0, 1.6f), -Vector3.UnitY, warm * 5.2f);
        m.Panel(new(4.4f, 5.05f, -2.6f), new(2.4f, 0, 0), new(0, 0, 2.2f), -Vector3.UnitY, warm * 6f);
        m.Box(3.7f, 0.13f, -1.4f, 7.3f, 0.16f, 1.6f, rug, 0.01f);
        m.Box(4.1f, 0.25f, -1.6f, 7.0f, 0.62f, -0.6f, fabric, 0.07f);
        m.Box(4.1f, 0.3f, -1.95f, 7.0f, 1.12f, -1.6f, fabric, 0.09f);
        m.Box(3.85f, 0.25f, -1.9f, 4.15f, 0.82f, -0.6f, fabric, 0.08f);
        m.Box(6.95f, 0.25f, -1.9f, 7.25f, 0.82f, -0.6f, fabric, 0.08f);
        m.Box(4.3f, 0.62f, -1.6f, 4.8f, 1.05f, -1.4f, cushion, 0.08f);
        m.Box(6.25f, 0.62f, -1.6f, 6.75f, 1.05f, -1.4f, cushion, 0.08f);
        m.Box(4.8f, 0.48f, 0.2f, 6.3f, 0.55f, 0.95f, darkWood, 0.02f);
        foreach (var (x, z) in new[] { (4.9f, 0.3f), (6.2f, 0.3f), (4.9f, 0.85f), (6.2f, 0.85f) })
            m.Rod(new(x, 0.13f, z), new(x, 0.48f, z), 0.025f, metal);
        for (var shelf = 0; shelf < 5; shelf++)
        {
            var y = 0.35f + shelf * 0.47f;
            m.Box(7.1f, y, -3.7f, 8.35f, y + 0.04f, -3.35f, darkWood, 0.005f);
            for (var x = 7.15f; x < 8.2f; x += R(0.05f, 0.11f))
            {
                var book = m.Add(new(Kind.Matte, new Vector3(R(0.1f, 0.7f), R(0.1f, 0.5f), R(0.08f, 0.45f)), 0.8f));
                m.Box(x, y + 0.04f, -3.68f, x + 0.045f, y + R(0.24f, 0.38f), -3.42f, book, 0.004f);
            }
        }
        var art = m.Add(new(Kind.Matte, new(0.09f, 0.28f, 0.34f), 0.7f));
        m.Box(4.3f, 1.35f, -3.7f, 6.0f, 2.45f, -3.64f, metal, 0.01f);
        m.Box(4.37f, 1.42f, -3.64f, 5.93f, 2.38f, -3.62f, art, 0.004f);
        m.Box(5.2f, 1.5f, -3.62f, 5.75f, 2.1f, -3.605f, cushion, 0.004f);
        m.Rod(new(3.45f, 0.13f, -0.9f), new(3.45f, 1.7f, -0.9f), 0.02f, metal);
        m.Rod(new(3.45f, 1.62f, -0.9f), new(3.45f, 1.98f, -0.9f), 0.2f, glow, 20, 0.13f);
        foreach (var (x, y) in new[] { (4.75f, 3.75f), (5.6f, 3.45f), (6.45f, 3.85f) })
        {
            var top = ridge - MathF.Abs(x - middle) / (middle - left) * (ridge - eaves);
            m.Rod(new(x, y, 1.2f), new(x, top, 1.2f), 0.008f, metal, 5);
            m.Ball(new(x, y, 1.2f), 0.14f, glow);
        }

        // Timber annex, with the battery in front of it
        m.Box(-2.7f, 0, -2.6f, 2.5f, 2.72f, 1.93f, darkWood);
        for (var x = -2.68f; x < 2.45f; x += 0.125f)
            if (x is < 0.62f or > 1.72f)
                m.Box(x, 0.12f, 1.93f, x + 0.098f, 2.72f, 1.985f, wood, 0.008f);
        for (var z = -2.6f; z < 1.9f; z += 0.125f)
            m.Box(-2.755f, 0.12f, z, -2.7f, 2.72f, z + 0.098f, wood, 0.008f);
        m.Box(-3.15f, 2.72f, -2.9f, 2.5f, 2.96f, 2.75f, metal, 0.02f);
        m.Box(0.7f, 0.12f, 1.93f, 1.7f, 2.4f, 1.99f, metal, 0.01f);
        m.Box(0.8f, 0.2f, 1.99f, 1.6f, 2.32f, 2.01f, darkWood, 0.01f);
        m.Rod(new(0.9f, 0.8f, 2.05f), new(0.9f, 1.7f, 2.05f), 0.018f, steel);
        foreach (var x in new[] { -2.1f, -0.2f, 1.2f })
            m.Panel(new(x - 0.09f, 2.715f, 2.3f), new(0.18f, 0, 0), new(0, 0, 0.18f), -Vector3.UnitY, warm * 62);

        // Battery
        var b = Battery;
        var (hw, d) = (BatteryWidth / 2, BatteryDepth / 2);
        m.Box(b.X - hw, b.Y + 0.07f, b.Z - d, b.X + hw, b.Y + BatteryHeight, b.Z + d, body, 0.045f);
        m.Box(b.X - hw + 0.08f, b.Y, b.Z - d + 0.06f, b.X + hw - 0.08f, b.Y + 0.08f, b.Z + d - 0.06f, metal);
        m.Box(b.X - hw + 0.1f, b.Y + 0.18f, b.Z + d - 0.01f, b.X + hw - 0.1f, b.Y + BatteryHeight - 0.12f, b.Z + d + 0.008f, panel, 0.004f);
        for (var i = 0; i < 9; i++)
            m.Box(b.X - hw - 0.012f, b.Y + 0.4f + i * 0.12f, b.Z - 0.17f, b.X - hw + 0.02f, b.Y + 0.44f + i * 0.12f, b.Z + 0.17f, metal, 0.004f);

        // Inlaid energy channels
        void Channel(float x0, float z0, float x1, float z1, float y) =>
            m.Box(MathF.Min(x0, x1) - 0.045f, y - 0.05f, MathF.Min(z0, z1) - 0.045f, MathF.Max(x0, x1) + 0.045f, y + 0.012f, MathF.Max(z0, z1) + 0.045f, metal, 0.008f);
        Channel(-7.4f, -4.6f, -7.4f, RouteZ, 0.05f);
        Channel(-7.4f, RouteZ, -3.6f, RouteZ, 0.05f);
        Channel(-3.6f, RouteZ, b.X - 0.2f, RouteZ, 0.125f);
        Channel(b.X - 0.2f, b.Z + d, b.X - 0.2f, RouteZ, 0.125f);
        Channel(b.X + 0.2f, b.Z + d, b.X + 0.2f, RouteZ, 0.125f);
        Channel(b.X + 0.2f, RouteZ, 3.0f, RouteZ, 0.125f);
        Channel(3.0f, front, 3.0f, RouteZ, 0.125f);
        m.Box(2.955f, 0.12f, front, 3.045f, 1.45f, front + 0.05f, metal, 0.008f);
        m.Box(2.86f, 1.4f, front, 3.14f, 1.8f, front + 0.09f, body, 0.02f);

        // Garden
        m.Box(-3.3f, 0.12f, 2.35f, -2.3f, 0.6f, 2.95f, concrete, 0.02f);
        Leaves(new(-2.8f, 0.95f, 2.65f), new(0.52f, 0.45f, 0.36f), 5200, 0.05f, new(0.06f, 0.13f, 0.04f));
        m.Box(1.85f, 0.12f, 2.2f, 2.4f, 0.62f, 2.75f, concrete, 0.02f);
        Leaves(new(2.12f, 1.1f, 2.47f), new(0.3f, 0.55f, 0.3f), 3600, 0.05f, new(0.05f, 0.12f, 0.05f));
        foreach (var (x, z) in new[] { (-6.5f, 5.6f), (-4.4f, 6.2f), (2.6f, 6.6f), (7.6f, 6.6f) })
        {
            m.Rod(new(x, 0, z), new(x, 0.55f, z), 0.045f, metal, 12);
            m.Box(x - 0.075f, 0.55f, z - 0.075f, x + 0.075f, 0.58f, z + 0.075f, metal, 0.005f);
            m.Rod(new(x, 0.46f, z), new(x, 0.55f, z), 0.05f, glow, 12);
            m.Lights.Add(new(new(x - 0.09f, 0.5f, z - 0.09f), new(0.18f, 0, 0), new(0, 0, 0.18f), -Vector3.UnitY, warm * 22));
        }
        Tree(new(-4.6f, 0, -7.5f), 5.4f, 1.8f, 26000);
        Tree(new(11.2f, 0, -1.5f), 6.4f, 2.2f, 30000);
        Tree(new(0.2f, 0, -7.5f), 7.2f, 2.3f, 24000);
        for (var i = 0; i < 26; i++)
            Leaves(new(-44 + i * 3.7f + R(-1, 1), R(1.2f, 2.4f), R(-34, -27)), new(R(2.2f, 3.4f), R(2.4f, 4.6f), 2), 2600, 0.42f, new(0.025f, 0.055f, 0.025f));
        for (var x = 9.8f; x < 16; x += 0.8f) Leaves(new(x, 0.55f, 3.2f), new(0.55f, 0.6f, 0.45f), 2600, 0.06f, new(0.05f, 0.11f, 0.035f));

        // Pylon: four legs, lattice, three cross-arms, wires
        const float Squat = 0.62f;
        Vector3 Leg(int i, float y)
        {
            var w = y < 6 ? 1.05f - 0.75f * y / 6 : 0.30f - 0.18f * (y - 6) / 5;
            return new(-7.4f + (i is 0 or 3 ? -w : w), y * Squat, -5.6f + (i < 2 ? w : -w));
        }
        float[] levels = [0, 1.7f, 3.2f, 4.5f, 5.5f, 6.4f, 7.3f, 8.2f, 9.1f, 10, 11];
        for (var l = 0; l + 1 < levels.Length; l++)
            for (var i = 0; i < 4; i++)
            {
                m.Rod(Leg(i, levels[l]), Leg(i, levels[l + 1]), 0.05f, steel, 6);
                m.Rod(Leg(i, levels[l]), Leg((i + 1) % 4, levels[l + 1]), 0.024f, steel, 5);
                m.Rod(Leg((i + 1) % 4, levels[l]), Leg(i, levels[l + 1]), 0.024f, steel, 5);
                m.Rod(Leg(i, levels[l + 1]), Leg((i + 1) % 4, levels[l + 1]), 0.022f, steel, 5);
            }
        foreach (var (y, reach) in new[] { (6.9f, 2.3f), (8.5f, 1.9f), (10f, 1.4f) })
            for (var side = -1; side <= 1; side += 2)
            {
                var tip = new Vector3(-7.4f + side * reach, y * Squat, -5.6f);
                m.Rod(Leg(side < 0 ? 0 : 1, y), tip, 0.03f, steel, 5);
                m.Rod(Leg(side < 0 ? 3 : 2, y), tip, 0.03f, steel, 5);
                m.Rod(new(-7.4f, (y + 0.75f) * Squat, -5.6f), tip, 0.024f, steel, 5);
                m.Rod(tip, tip - new Vector3(0, 0.42f, 0), 0.05f, metal, 6);
                var start = tip - new Vector3(0, 0.42f, 0);
                var end = new Vector3(-46 + side * reach, y * Squat + 2, -26);
                var previous = start;
                for (var i = 1; i <= 14; i++)
                {
                    var t = i / 14f;
                    var next = Vector3.Lerp(start, end, t) - new Vector3(0, 4 * 1.8f * t * (1 - t), 0);
                    m.Rod(previous, next, 0.016f, metal, 4);
                    previous = next;
                }
            }

        Grass();
        return m;

        void Grass()
        {
            var blades = Enumerable.Range(0, 6).Select(i => m.Add(new(Kind.Leaf,
                new Vector3(0.045f + 0.012f * i, 0.11f + 0.014f * i, 0.022f + 0.004f * i), 0.7f))).ToArray();
            for (var i = 0; i < 420_000; i++)
            {
                var (x, z) = (R(-17, 15), R(-9, 14));
                if (x is > -3.65f and < 9.35f && z is > -4.2f and < 5.65f) continue;
                if (x is > 3.9f and < 6.8f && z is > 6 and < 11.6f) continue;
                if (MathF.Abs(x + 7.4f) < 0.08f && z is > -4.7f and < RouteZ + 0.1f) continue;
                if (MathF.Abs(z - RouteZ) < 0.08f && x is > -7.5f and < -3.5f) continue;
                var (h, w, a) = (R(0.05f, 0.13f), R(0.008f, 0.016f), R(0, MathF.Tau));
                var side = new Vector3(MathF.Cos(a), 0, MathF.Sin(a)) * w;
                m.Triangle(new Vector3(x, 0, z) - side, new Vector3(x, 0, z) + side, new(x + R(-0.05f, 0.05f), h, z + R(-0.05f, 0.05f)), blades[random.Next(6)]);
            }
        }

        void Leaves(Vector3 center, Vector3 radius, int count, float size, Vector3 color)
        {
            var shades = Enumerable.Range(0, 4).Select(i => m.Add(new(Kind.Leaf, color * (0.75f + 0.25f * i), 0.5f))).ToArray();
            for (var i = 0; i < count; i++)
            {
                var direction = Vector3.Normalize(new(R(-1, 1), R(-1, 1), R(-1, 1)));
                var p = center + direction * radius * MathF.Pow(R(0.15f, 1), 0.4f) * R(0.88f, 1.08f);
                if (p.Y < 0.03f) continue;
                var u = Vector3.Normalize(new(R(-1, 1), R(-1, 1), R(-1, 1))) * size;
                var v = Vector3.Normalize(Vector3.Cross(u, new(R(-1, 1), R(-1, 1), R(-1, 1)))) * size * 0.55f;
                m.Quad(p - u, p + v, p + u, p - v, shades[random.Next(4)]);
            }
        }

        void Tree(Vector3 root, float height, float spread, int count)
        {
            var bark = m.Add(new(Kind.Matte, new(0.13f, 0.095f, 0.07f), 0.95f));
            var fork = root + new Vector3(0.1f, height * 0.42f, 0);
            m.Rod(root, fork, 0.14f, bark, 9, 0.09f);
            const int clumps = 13;
            for (var i = 0; i < clumps; i++)
            {
                var a = i * 2.4f;
                var level = (i + 0.5f) / clumps;
                var reach = spread * MathF.Sqrt(MathF.Sin(MathF.PI * (0.12f + 0.8f * level))) * R(0.55f, 0.85f);
                var c = root + new Vector3(MathF.Cos(a) * reach, height * (0.42f + 0.52f * level), MathF.Sin(a) * reach);
                m.Rod(fork, c, 0.045f, bark, 5, 0.012f);
                Leaves(c, new Vector3(0.95f, 0.72f, 0.95f) * spread * R(0.42f, 0.58f), count / clumps, 0.075f, new(0.045f, 0.105f, 0.03f));
            }
        }
    }
}
