using Marstek.Emulator;

var port = args.Length > 0 ? int.Parse(args[0]) : 30000;
using var station = new FakeStation(port);
Console.WriteLine($"Fake station on 127.0.0.1:{station.Port}. Ctrl+C to stop.");
var seen = 0;
while (true)
{
    await Task.Delay(1000);
    station.Soc = Math.Clamp(station.Soc - (station.GridW + station.BackupW) / 3600d / 5120 * 100, 0, 100);
    foreach (var r in station.Requests.Skip(seen)) { Console.WriteLine(r.ToJsonString()); seen++; }
}
