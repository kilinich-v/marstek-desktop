using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json.Nodes;

namespace Marstek.Emulator;

/// <summary>Imitates the replies of a Venus E 3.0 with firmware 148, including the fields it leaves out.</summary>
public sealed class FakeStation : IDisposable
{
    private readonly UdpClient _udp;
    private readonly CancellationTokenSource _stop = new();
    private readonly List<JsonObject> _requests = [];

    public FakeStation(int port = 0)
    {
        _udp = new UdpClient(new IPEndPoint(IPAddress.Loopback, port));
        _ = Task.Run(RunAsync);
    }

    public int Port => ((IPEndPoint)_udp.Client.LocalEndPoint!).Port;
    public int Firmware { get; set; } = 148;
    public double Soc { get; set; } = 41;
    public int GridW { get; set; }
    public int BackupW { get; set; } = 206;
    public string Mode { get; private set; } = "Manual";

    /// <summary>Replaces the reply to a request; return null to stay silent.</summary>
    public Func<JsonObject, IEnumerable<string>?>? Override { get; set; }

    public IReadOnlyList<JsonObject> Requests { get { lock (_requests) return [.. _requests]; } }

    public void Dispose()
    {
        _stop.Cancel();
        _udp.Dispose();
    }

    private async Task RunAsync()
    {
        while (!_stop.IsCancellationRequested)
        {
            try
            {
                var packet = await _udp.ReceiveAsync(_stop.Token);
                var request = JsonNode.Parse(packet.Buffer)!.AsObject();
                lock (_requests) _requests.Add(request);
                var replies = Override is null ? [Reply(request)] : Override(request) ?? [];
                foreach (var reply in replies)
                    await _udp.SendAsync(Encoding.UTF8.GetBytes(reply), packet.RemoteEndPoint, _stop.Token);
            }
            catch (SocketException) { }
            catch (Exception e) when (e is OperationCanceledException or ObjectDisposedException) { return; }
        }
    }

    public string Reply(JsonObject request)
    {
        JsonObject? result = request["method"]!.ToString() switch
        {
            "Marstek.GetDevice" => new() { ["device"] = "VenusE 3.0", ["ver"] = Firmware, ["ip"] = "127.0.0.1" },
            "ES.GetStatus" => new()
            {
                ["id"] = 0, ["bat_soc"] = Math.Round(Soc), ["bat_cap"] = 5120, ["pv_power"] = 0, ["ongrid_power"] = GridW,
                ["offgrid_power"] = BackupW, ["total_pv_energy"] = 0, ["total_grid_output_energy"] = 0,
                ["total_grid_input_energy"] = 0, ["total_load_energy"] = 0,
            },
            "ES.GetMode" => new() { ["id"] = 0, ["mode"] = Mode, ["ongrid_power"] = GridW, ["offgrid_power"] = BackupW, ["bat_soc"] = Math.Round(Soc) },
            "EM.GetStatus" => new() { ["id"] = 0, ["ct_state"] = 0, ["total_power"] = 0 },
            "ES.SetMode" => SetMode(request["params"]!["config"]!.AsObject()),
            _ => null,
        };
        // Real firmware keeps only the low 16 bits of the request id.
        var reply = new JsonObject { ["id"] = (int)request["id"]! & 0xFFFF, ["src"] = "VenusE 3.0-emulator" };
        if (result is null) reply["error"] = new JsonObject { ["code"] = -32601, ["message"] = "Method not found", ["data"] = 425 };
        else reply["result"] = result;
        return reply.ToJsonString();
    }

    private JsonObject SetMode(JsonObject config)
    {
        Mode = config["mode"]!.ToString();
        if (Mode == "Passive") GridW = (int)config["passive_cfg"]!["power"]!;
        return new() { ["id"] = 0, ["set_result"] = true };
    }
}
