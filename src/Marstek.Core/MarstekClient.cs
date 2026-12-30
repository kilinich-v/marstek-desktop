using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Marstek.Core;

/// <summary>
/// Talks to one station over the Local API. Sends one request at a time, with a pause in between,
/// because the station drops requests or hangs when it is flooded.
/// </summary>
public sealed class MarstekClient : IDisposable
{
    public const int DefaultPort = 30000;

    /// <summary>The station echoes only the low 16 bits of an id, so larger ids never match their reply.</summary>
    internal const int MaxId = short.MaxValue;

    private readonly SemaphoreSlim _gate = new(1, 1);
    private DateTime _lastRequest = DateTime.MinValue;
    private int _nextId;

    public MarstekClient(string host, int port = DefaultPort) : this(host, port, Random.Shared.Next(1, MaxId)) { }

    internal MarstekClient(string host, int port, int firstId) => (Host, Port, _nextId) = (host, port, firstId);

    public string Host { get; }
    public int Port { get; }
    public TimeSpan Timeout { get; init; } = TimeSpan.FromSeconds(6);
    public TimeSpan MinGap { get; init; } = TimeSpan.FromSeconds(1);
    public int ReadAttempts { get; init; } = 3;

    public async Task<DeviceInfo> GetDeviceAsync(CancellationToken ct = default) =>
        ParseDevice(await ReadAsync("Marstek.GetDevice", new() { ["ble_mac"] = "0" }, ct), Host, Port);

    public async Task<EnergyStatus> GetEnergyAsync(CancellationToken ct = default)
    {
        var r = await ReadAsync("ES.GetStatus", InstanceParams(), ct);
        return new(Number(r, "bat_soc"), Number(r, "bat_cap"), Number(r, "pv_power"), Number(r, "ongrid_power"),
            Number(r, "offgrid_power"), Number(r, "total_grid_output_energy"), Number(r, "total_grid_input_energy"),
            Number(r, "total_load_energy"));
    }

    public async Task<string?> GetModeAsync(CancellationToken ct = default) =>
        ParseMode((await ReadAsync("ES.GetMode", InstanceParams(), ct))["mode"]);

    public async Task<MeterStatus> GetMeterAsync(CancellationToken ct = default)
    {
        var r = await ReadAsync("EM.GetStatus", InstanceParams(), ct);
        return new(Number(r, "ct_state") == 1, Number(r, "total_power"));
    }

    /// <summary>
    /// Changes the mode. Never retried: after a timeout the station may already have applied the command.
    /// </summary>
    public async Task SetModeAsync(ModeCommand command, CancellationToken ct = default)
    {
        var r = await SendAsync("ES.SetMode", command.ToParams(), ct);
        if (r["set_result"] is not JsonValue v || !v.TryGetValue(out bool ok) || !ok)
            throw new StationException("Станція відхилила команду.");
    }

    public void Dispose() => _gate.Dispose();

    private static JsonObject InstanceParams() => new() { ["id"] = 0 };

    private async Task<JsonObject> ReadAsync(string method, JsonObject parameters, CancellationToken ct)
    {
        for (var attempt = 1; ; attempt++)
        {
            try { return await SendAsync(method, parameters, ct); }
            catch (StationTimeoutException) when (attempt < ReadAttempts) { }
        }
    }

    private async Task<JsonObject> SendAsync(string method, JsonObject parameters, CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            var wait = _lastRequest + MinGap - DateTime.UtcNow;
            if (wait > TimeSpan.Zero) await Task.Delay(wait, ct);
            return await ExchangeAsync(method, parameters, ct);
        }
        finally
        {
            _lastRequest = DateTime.UtcNow;
            _gate.Release();
        }
    }

    private async Task<JsonObject> ExchangeAsync(string method, JsonObject parameters, CancellationToken ct)
    {
        var id = _nextId;
        _nextId = id == MaxId ? 1 : id + 1;
        var request = JsonSerializer.SerializeToUtf8Bytes(new JsonObject
        {
            ["id"] = id, ["method"] = method, ["params"] = parameters.DeepClone(),
        });

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(Timeout);
        try
        {
            // A fresh connected socket only accepts packets from the station itself.
            using var udp = new UdpClient(AddressFamily.InterNetwork);
            var address = (await Dns.GetHostAddressesAsync(Host, AddressFamily.InterNetwork, timeout.Token))
                .FirstOrDefault() ?? throw new StationException($"Не вдалося знайти адресу «{Host}».");
            udp.Connect(address, Port);
            await udp.SendAsync(request, timeout.Token);
            while (true)
            {
                var packet = await udp.ReceiveAsync(timeout.Token);
                if (TryParseReply(packet.Buffer, id, out var result)) return result;
            }
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new StationTimeoutException(method);
        }
        catch (SocketException e)
        {
            throw new StationException("Станція недоступна в мережі.", e);
        }
    }

    private static bool TryParseReply(byte[] packet, int id, out JsonObject result)
    {
        result = null!;
        JsonObject? reply;
        try { reply = JsonNode.Parse(packet) as JsonObject; }
        catch (JsonException) { return false; }

        var replyId = Number(reply, "id");
        // Some firmware answers a rejected request with id 0.
        if (reply?["error"] is JsonObject error && (replyId == id || replyId == 0))
            throw new StationException(DescribeError(error));
        if (replyId != id || reply?["result"] is not JsonObject body) return false;
        result = body;
        return true;
    }

    private static string DescribeError(JsonObject error)
    {
        var code = Number(error, "code");
        var data = Number(error, "data");
        return code == -32601 || data is 424 or 425
            ? "Прошивка станції не підтримує цю команду."
            : $"Станція повернула помилку {code}{(data is null ? "" : $" / {data}")}.";
    }

    internal static DeviceInfo ParseDevice(JsonObject r, string host, int port) =>
        new(r["device"]?.ToString() ?? "Marstek", (int)(Number(r, "ver") ?? 0), host, port);

    private static string? ParseMode(JsonNode? node) => node?.ToString() switch
    {
        "0" => "Auto", "1" => "AI", "2" => "Manual", "3" => "Passive", "4" or "Ups" => "UPS",
        var other => other,
    };

    internal static double? Number(JsonObject? o, string name) =>
        o?[name] is JsonValue v && v.GetValueKind() == JsonValueKind.Number ? v.GetValue<JsonElement>().GetDouble() : null;
}
