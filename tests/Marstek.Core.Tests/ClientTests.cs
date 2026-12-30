using System.Net;
using Marstek.Core;
using Marstek.Emulator;

namespace Marstek.Core.Tests;

public class ClientTests
{
    private static MarstekClient Client(FakeStation s) => new("127.0.0.1", s.Port)
    {
        Timeout = TimeSpan.FromMilliseconds(300), MinGap = TimeSpan.Zero,
    };

    [Fact]
    public async Task Reads_everything()
    {
        using var station = new FakeStation();
        using var client = Client(station);
        var device = await client.GetDeviceAsync();
        Assert.Equal(("VenusE 3.0", 148, false), (device.Model, device.Firmware, device.SupportsUps));
        var energy = await client.GetEnergyAsync();
        Assert.Equal((41d, 5120d, 206d), (energy.Soc, energy.CapacityWh, energy.BatteryOutW));
        Assert.Equal("Manual", await client.GetModeAsync());
        Assert.False((await client.GetMeterAsync()).Connected);
    }

    [Fact]
    public async Task Request_ids_survive_the_16_bit_limit_of_the_station()
    {
        using var station = new FakeStation();
        using var client = new MarstekClient("127.0.0.1", station.Port, firstId: MarstekClient.MaxId - 1)
        {
            Timeout = TimeSpan.FromMilliseconds(300), MinGap = TimeSpan.Zero, ReadAttempts = 1,
        };
        for (var i = 0; i < 4; i++) await client.GetModeAsync();
        Assert.Equal([MarstekClient.MaxId - 1, MarstekClient.MaxId, 1, 2], station.Requests.Select(r => (int)r["id"]!));
    }

    [Fact]
    public async Task Writes_the_mode()
    {
        using var station = new FakeStation();
        using var client = Client(station);
        await client.SetModeAsync(ModeCommand.Passive(-800, TimeSpan.FromHours(1)));
        Assert.Equal("Passive", await client.GetModeAsync());
        Assert.Equal(-800, station.GridW);
    }

    [Fact]
    public async Task Ignores_garbage_and_replies_to_other_requests()
    {
        using var station = new FakeStation();
        station.Override = r => ["not json", """{"id":1,"result":{"mode":"AI"}}""", "[]", station.Reply(r)];
        using var client = Client(station);
        Assert.Equal("Manual", await client.GetModeAsync());
    }

    [Fact]
    public async Task Retries_reads()
    {
        using var station = new FakeStation();
        var calls = 0;
        station.Override = r => ++calls < 3 ? null : [station.Reply(r)];
        using var client = Client(station);
        Assert.Equal("Manual", await client.GetModeAsync());
        Assert.Equal(3, calls);
    }

    [Fact]
    public async Task Never_retries_writes()
    {
        using var station = new FakeStation { Override = _ => null };
        using var client = Client(station);
        await Assert.ThrowsAsync<StationTimeoutException>(() => client.SetModeAsync(ModeCommand.Auto()));
        Assert.Single(station.Requests);
    }

    [Theory]
    [InlineData("""{"id":ID,"result":{"id":0,"set_result":false}}""")]
    [InlineData("""{"id":ID,"result":{"id":0}}""")]
    [InlineData("""{"id":ID,"error":{"code":-32602,"message":"Invalid params"}}""")]
    [InlineData("""{"id":0,"error":{"code":-32700,"message":"Parse error","data":401}}""")]
    public async Task Reports_rejected_writes(string reply)
    {
        using var station = new FakeStation { Override = r => [reply.Replace("ID", r["id"]!.ToString())] };
        using var client = Client(station);
        var e = await Assert.ThrowsAnyAsync<StationException>(() => client.SetModeAsync(ModeCommand.Auto()));
        Assert.IsNotType<StationTimeoutException>(e);
    }

    [Fact]
    public async Task Missing_and_null_fields_become_null()
    {
        using var station = new FakeStation { Override = r => ["""{"id":ID,"result":{"bat_soc":null,"bat_cap":"x"}}""".Replace("ID", r["id"]!.ToString())] };
        using var client = Client(station);
        var e = await client.GetEnergyAsync();
        Assert.Equal((null, null, null, null), (e.Soc, e.CapacityWh, e.BatteryOutW, e.StoredWh));
    }

    [Fact]
    public async Task Offline_station_is_reported_and_can_come_back()
    {
        int port;
        using (var gone = new FakeStation()) port = gone.Port;
        using var client = new MarstekClient("127.0.0.1", port) { Timeout = TimeSpan.FromMilliseconds(300), MinGap = TimeSpan.Zero };
        await Assert.ThrowsAnyAsync<StationException>(() => client.GetModeAsync());
        using var back = new FakeStation(port);
        Assert.Equal("Manual", await client.GetModeAsync());
    }

    [Fact]
    public void Discovery_covers_the_subnet_without_this_pc()
    {
        var targets = Discovery.Targets(IPAddress.Parse("192.0.2.10"), 24).Select(a => a.ToString()).ToList();
        Assert.Equal("192.0.2.255", targets[0]);
        Assert.Equal(254, targets.Count);
        Assert.DoesNotContain("192.0.2.10", targets);
        Assert.Equal(["10.0.255.255"], Discovery.Targets(IPAddress.Parse("10.0.1.2"), 16).Select(a => a.ToString()));
    }
}
