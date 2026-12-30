using System.Numerics;

namespace Marstek.SceneRenderer;

/// <summary>Bounding volume hierarchy with binned surface-area splits.</summary>
public sealed class Bvh
{
    private struct Node
    {
        public Vector3 Min, Max;
        public int First, Count; // Count == 0: inner node, First is the left child
    }

    private readonly Tri[] _tris;
    private readonly Node[] _nodes;
    private int _used = 1;

    public Bvh(List<Tri> source)
    {
        _tris = [.. source];
        _nodes = new Node[_tris.Length * 2];
        _nodes[0] = new Node { First = 0, Count = _tris.Length };
        Split(0, 0);
    }

    public ref readonly Tri this[int i] => ref _tris[i];

    private static Vector3 Center(in Tri t) => t.A + (t.E1 + t.E2) / 3;

    private static void Grow(ref Vector3 min, ref Vector3 max, in Tri t)
    {
        var (b, c) = (t.A + t.E1, t.A + t.E2);
        min = Vector3.Min(min, Vector3.Min(t.A, Vector3.Min(b, c)));
        max = Vector3.Max(max, Vector3.Max(t.A, Vector3.Max(b, c)));
    }

    private static float HalfArea(Vector3 min, Vector3 max)
    {
        var d = max - min;
        return d.X < 0 ? 0 : d.X * d.Y + d.Y * d.Z + d.Z * d.X;
    }

    private void Split(int index, int depth)
    {
        ref var node = ref _nodes[index];
        var (min, max) = (new Vector3(float.MaxValue), new Vector3(float.MinValue));
        var (cmin, cmax) = (min, max);
        for (var i = node.First; i < node.First + node.Count; i++)
        {
            Grow(ref min, ref max, _tris[i]);
            var c = Center(_tris[i]);
            cmin = Vector3.Min(cmin, c);
            cmax = Vector3.Max(cmax, c);
        }
        (node.Min, node.Max) = (min, max);
        if (node.Count <= 3 || depth > 50) return;

        const int bins = 12;
        var (best, bestAxis, bestBin) = (node.Count * HalfArea(min, max), -1, 0);
        var counts = new int[bins];
        var (lo, hi) = (new Vector3[bins], new Vector3[bins]);
        for (var axis = 0; axis < 3; axis++)
        {
            var extent = cmax[axis] - cmin[axis];
            if (extent < 1e-6f) continue;
            Array.Clear(counts);
            Array.Fill(lo, new(float.MaxValue));
            Array.Fill(hi, new(float.MinValue));
            for (var i = node.First; i < node.First + node.Count; i++)
            {
                var b = Math.Min(bins - 1, (int)((Center(_tris[i])[axis] - cmin[axis]) / extent * bins));
                counts[b]++;
                Grow(ref lo[b], ref hi[b], _tris[i]);
            }
            var right = new float[bins];
            var (rmin, rmax, n) = (new Vector3(float.MaxValue), new Vector3(float.MinValue), 0);
            for (var b = bins - 1; b > 0; b--)
            {
                (rmin, rmax, n) = (Vector3.Min(rmin, lo[b]), Vector3.Max(rmax, hi[b]), n + counts[b]);
                right[b] = n * HalfArea(rmin, rmax);
            }
            var (lmin, lmax, m) = (new Vector3(float.MaxValue), new Vector3(float.MinValue), 0);
            for (var b = 0; b < bins - 1; b++)
            {
                (lmin, lmax, m) = (Vector3.Min(lmin, lo[b]), Vector3.Max(lmax, hi[b]), m + counts[b]);
                var cost = m * HalfArea(lmin, lmax) + right[b + 1];
                if (m > 0 && m < node.Count && cost < best) (best, bestAxis, bestBin) = (cost, axis, b);
            }
        }
        if (bestAxis < 0) return;

        var (left, end) = (node.First, node.First + node.Count - 1);
        var size = cmax[bestAxis] - cmin[bestAxis];
        while (left <= end)
        {
            if (Math.Min(bins - 1, (int)((Center(_tris[left])[bestAxis] - cmin[bestAxis]) / size * bins)) <= bestBin) left++;
            else (_tris[left], _tris[end]) = (_tris[end--], _tris[left]);
        }
        var leftCount = left - node.First;
        var child = _used;
        _used += 2;
        _nodes[child] = new Node { First = node.First, Count = leftCount };
        _nodes[child + 1] = new Node { First = left, Count = node.Count - leftCount };
        (node.First, node.Count) = (child, 0);
        Split(child, depth + 1);
        Split(child + 1, depth + 1);
    }

    /// <summary>Index of the nearest triangle, or -1. With <paramref name="any"/> the first one found.</summary>
    public int Hit(Vector3 origin, Vector3 dir, ref float distance, bool any = false)
    {
        var inverse = new Vector3(1 / dir.X, 1 / dir.Y, 1 / dir.Z);
        Span<int> stack = stackalloc int[64];
        var (top, current, found) = (0, 0, -1);
        while (true)
        {
            ref readonly var node = ref _nodes[current];
            if (node.Count > 0)
            {
                for (var i = node.First; i < node.First + node.Count; i++)
                {
                    ref readonly var t = ref _tris[i];
                    var p = Vector3.Cross(dir, t.E2);
                    var det = Vector3.Dot(t.E1, p);
                    if (MathF.Abs(det) < 1e-12f) continue;
                    var inv = 1 / det;
                    var s = origin - t.A;
                    var u = Vector3.Dot(s, p) * inv;
                    if (u is < 0 or > 1) continue;
                    var q = Vector3.Cross(s, t.E1);
                    var v = Vector3.Dot(dir, q) * inv;
                    if (v < 0 || u + v > 1) continue;
                    var d = Vector3.Dot(t.E2, q) * inv;
                    if (d < 1e-4f || d >= distance) continue;
                    (distance, found) = (d, i);
                    if (any) return found;
                }
            }
            else
            {
                var (a, b) = (node.First, node.First + 1);
                var (da, db) = (Enter(_nodes[a], origin, inverse, distance), Enter(_nodes[b], origin, inverse, distance));
                if (da > db) (a, b, da, db) = (b, a, db, da);
                if (da < float.MaxValue)
                {
                    if (db < float.MaxValue) stack[top++] = b;
                    current = a;
                    continue;
                }
            }
            if (top == 0) return found;
            current = stack[--top];
        }
    }

    private static float Enter(in Node node, Vector3 origin, Vector3 inverse, float limit)
    {
        var (t0, t1) = ((node.Min - origin) * inverse, (node.Max - origin) * inverse);
        var (lo, hi) = (Vector3.Min(t0, t1), Vector3.Max(t0, t1));
        var near = MathF.Max(MathF.Max(lo.X, lo.Y), MathF.Max(lo.Z, 0));
        var far = MathF.Min(MathF.Min(hi.X, hi.Y), MathF.Min(hi.Z, limit));
        return near <= far ? near : float.MaxValue;
    }
}
