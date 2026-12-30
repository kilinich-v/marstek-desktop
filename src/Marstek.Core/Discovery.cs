using System.Collections.Concurrent;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Marstek.Core;

public static class Discovery
{
    private const int Rounds = 4;
    private static readonly TimeSpan RoundTime = TimeSpan.FromSeconds(2);
    private static readonly byte[] Request =
        Encoding.UTF8.GetBytes("""{"id":1,"method":"Marstek.GetDevice","params":{"ble_mac":"0"}}""");

    /// <summary>Finds stations on every local IPv4 network this PC is connected to.</summary>
    public static async Task<IReadOnlyList<DeviceInfo>> FindAsync(
        int port = MarstekClient.DefaultPort, CancellationToken ct = default)
    {
        var networks = NetworkInterface.GetAllNetworkInterfaces()
            .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
            .SelectMany(n => n.GetIPProperties().UnicastAddresses)
            .Where(a => a.Address.AddressFamily == AddressFamily.InterNetwork && a.PrefixLength <= 30);
        var found = await Task.WhenAll(networks.Select(a =>
            ScanAsync(a.Address, a.PrefixLength, port, ct)));
        return [.. found.SelectMany(d => d).DistinctBy(d => d.Host)];
    }

    /// <summary>Broadcast plus, on networks up to /24, one packet per address: some routers drop broadcasts to Wi-Fi.</summary>
    internal static IEnumerable<IPAddress> Targets(IPAddress local, int prefix)
    {
        var own = ToUInt(local);
        var hostMask = uint.MaxValue >> prefix;
        var network = own & ~hostMask;
        yield return ToAddress(network | hostMask);
        if (prefix < 24) yield break;
        for (var i = 1u; i < hostMask; i++)
            if ((network | i) != own) yield return ToAddress(network | i);
    }

    private static async Task<IEnumerable<DeviceInfo>> ScanAsync(
        IPAddress local, int prefix, int port, CancellationToken ct)
    {
        var devices = new ConcurrentBag<DeviceInfo>();
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
        try
        {
            using var udp = new UdpClient(new IPEndPoint(local, 0)) { EnableBroadcast = true };
            IgnorePortUnreachable(udp);
            var receive = ReceiveAsync(udp, port, devices, stop.Token);
            // The station misses some packets, so ask again until something answers.
            for (var round = 0; round < Rounds && devices.IsEmpty; round++)
            {
                foreach (var target in Targets(local, prefix))
                {
                    try { await udp.SendAsync(Request, new IPEndPoint(target, port), ct); }
                    catch (SocketException) { }
                }
                await Task.Delay(RoundTime, ct);
            }
            stop.Cancel();
            await receive;
        }
        catch (SocketException) { }
        ct.ThrowIfCancellationRequested();
        return devices;
    }

    private static async Task ReceiveAsync(UdpClient udp, int port, ConcurrentBag<DeviceInfo> devices, CancellationToken ct)
    {
        while (true)
        {
            try
            {
                var packet = await udp.ReceiveAsync(ct);
                if (JsonNode.Parse(packet.Buffer) is JsonObject o && o["result"] is JsonObject r && r["device"] is not null)
                    devices.Add(MarstekClient.ParseDevice(r, packet.RemoteEndPoint.Address.ToString(), port));
            }
            catch (OperationCanceledException) { return; }
            catch (JsonException) { }
        }
    }

    // Without this, Windows fails the next receive when any scanned host refuses the packet.
    private static void IgnorePortUnreachable(UdpClient udp)
    {
        const int SioUdpConnReset = -1744830452;
        if (OperatingSystem.IsWindows()) udp.Client.IOControl(SioUdpConnReset, [0], null);
    }

    private static uint ToUInt(IPAddress a)
    {
        var b = a.GetAddressBytes();
        return (uint)(b[0] << 24 | b[1] << 16 | b[2] << 8 | b[3]);
    }

    private static IPAddress ToAddress(uint v) => new([(byte)(v >> 24), (byte)(v >> 16), (byte)(v >> 8), (byte)v]);
}
