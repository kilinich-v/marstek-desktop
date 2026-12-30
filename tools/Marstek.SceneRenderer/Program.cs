using System.Collections.Concurrent;
using System.Globalization;
using System.Numerics;
using Marstek.SceneRenderer;

// Usage: Marstek.SceneRenderer <output folder> [width] [samples]
// The app uses the result of "<folder> 1600 240", saved as JPEG in src/Marstek.Desktop/Assets.
// Writes scene-off.png (dusk only), scene-on.png (with the house lights) and the screen positions the app needs.
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
var folder = args.Length > 0 ? args[0] : ".";
var width = args.Length > 1 ? int.Parse(args[1]) : 480;
var samples = args.Length > 2 ? int.Parse(args[2]) : 16;
var height = width * 9 / 16;
Directory.CreateDirectory(folder);

var clock = System.Diagnostics.Stopwatch.StartNew();
var mesh = Home.Build();
var tracer = new Tracer(mesh);
Console.WriteLine($"{mesh.Tris.Count} triangles, ready in {clock.Elapsed.TotalSeconds:0.0} s");

var camera = new Camera(new(-5.0f, 4.3f, 18.6f), new(0.35f, 2.95f, 0), 32f, 16f / 9);
var (dusk, lamps) = (new Vector3[width * height], new Vector3[width * height]);
var done = 0;
// Rows cost very different amounts of time, so they are handed out one by one.
Parallel.ForEach(Partitioner.Create(Enumerable.Range(0, height), EnumerablePartitionerOptions.NoBuffering), new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount - 6) }, y =>
{
    for (var x = 0; x < width; x++)
    {
        var rng = new Rng((uint)(y * width + x));
        var (a, b) = (Vector3.Zero, Vector3.Zero);
        for (var s = 0; s < samples; s++)
        {
            var direction = camera.Ray((x + rng.Next()) / width, (y + rng.Next()) / height);
            tracer.Trace(camera.Position, direction, ref rng, out var da, out var db);
            // One undefined sample would spread over the picture through the bloom.
            if (!float.IsFinite(da.X + da.Y + da.Z + db.X + db.Y + db.Z)) continue;
            a += da;
            b += db;
        }
        dusk[y * width + x] = a / samples;
        lamps[y * width + x] = b / samples;
    }
    var n = Interlocked.Increment(ref done);
    if (n % (height / 10) == 0) Console.WriteLine($"{n * 100 / height}% {clock.Elapsed.TotalSeconds:0} s");
});

Picture.Save(Path.Combine(folder, "scene-off.png"), dusk, width, height);
Picture.Save(Path.Combine(folder, "scene-on.png"), [.. dusk.Zip(lamps, (a, b) => a + b)], width, height);

string At(Vector3 p)
{
    var s = camera.Project(p);
    return $"new({s.X:0.0000}, {s.Y:0.0000})";
}
Console.WriteLine("GridRoute: " + string.Join(", ", Home.GridRoute.Select(At)));
Console.WriteLine("HomeRoute: " + string.Join(", ", Home.HomeRoute.Select(At)));
Console.WriteLine("BatteryWindow: " + string.Join(", ", Home.BatteryWindow.Select(At)));
Console.WriteLine($"Tops: pylon {At(new(-7.4f, 6.8f, -5.6f))}, battery {At(Home.Battery + new Vector3(0, 2.1f, 0))}, house {At(new(5.6f, 6.2f, 3.4f))}");
var stars = new Random(5);
Console.WriteLine("Stars: " + string.Join(", ", Enumerable.Range(0, 400)
    .Select(_ => new Vector2(stars.NextSingle(), stars.NextSingle() * 0.45f))
    .Where(p => tracer.IsSky(camera.Position, camera.Ray(p.X, p.Y))).Take(70).Select(p => $"new({p.X:0.000}, {p.Y:0.000})")));
Console.WriteLine($"done in {clock.Elapsed.TotalSeconds:0} s");
