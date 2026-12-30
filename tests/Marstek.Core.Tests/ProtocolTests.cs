using System.Text.Json.Nodes;
using Marstek.Core;

namespace Marstek.Core.Tests;

public class ProtocolTests
{
    private static ScheduleSlot Slot(int index = 1, string start = "08:30", string end = "20:30", int days = 127, int watts = 100, bool on = true) =>
        new(index, TimeOnly.Parse(start), TimeOnly.Parse(end), days, watts, on);

    [Fact]
    public void Commands_match_the_vendor_examples()
    {
        AssertJson("""{"id":0,"config":{"mode":"Auto","auto_cfg":{"enable":1}}}""", ModeCommand.Auto());
        AssertJson("""{"id":0,"config":{"mode":"AI","ai_cfg":{"enable":1}}}""", ModeCommand.Ai());
        AssertJson("""{"id":0,"config":{"mode":"UPS","ups_cfg":{"enable":1}}}""", ModeCommand.Ups());
        AssertJson("""{"id":0,"config":{"mode":"Passive","passive_cfg":{"power":100,"cd_time":300}}}""",
            ModeCommand.Passive(100, TimeSpan.FromMinutes(5)));
        AssertJson("""{"id":0,"config":{"mode":"Manual","manual_cfg":{"time_num":1,"start_time":"08:30","end_time":"20:30","week_set":127,"power":100,"enable":1}}}""",
            ModeCommand.Manual(Slot()));
    }

    [Theory]
    [InlineData(2501)]
    [InlineData(-2501)]
    public void Power_is_limited(int watts)
    {
        Assert.ThrowsAny<ArgumentException>(() => ModeCommand.Passive(watts, TimeSpan.FromHours(1)));
        Assert.ThrowsAny<ArgumentException>(() => ModeCommand.Manual(Slot(watts: watts)));
    }

    [Fact]
    public void Invalid_slots_are_rejected()
    {
        Assert.ThrowsAny<ArgumentException>(() => ModeCommand.Manual(Slot(index: 10)));
        Assert.ThrowsAny<ArgumentException>(() => ModeCommand.Manual(Slot(days: 0)));
        Assert.ThrowsAny<ArgumentException>(() => ModeCommand.Manual(Slot(days: 128, on: false)));
        Assert.ThrowsAny<ArgumentException>(() => ModeCommand.Manual(Slot(start: "22:00", end: "06:00")));
        Assert.ThrowsAny<ArgumentException>(() => ModeCommand.Passive(0, TimeSpan.Zero));
    }

    [Theory]
    [InlineData(0d, 206d, 206d)]      // backup load only: discharging
    [InlineData(-796d, 0d, -796d)]    // importing: charging
    [InlineData(-1000d, 300d, -700d)]
    [InlineData(null, null, null)]
    public void Battery_power_is_derived(double? grid, double? backup, double? expected) =>
        Assert.Equal(expected, new EnergyStatus(41, 5120, 0, grid, backup, null, null, null).BatteryOutW);

    [Fact]
    public void Stored_energy_follows_soc() =>
        Assert.Equal(2099.2, new EnergyStatus(41, 5120, 0, 0, 0, null, null, null).StoredWh!.Value, 1);

    private static void AssertJson(string expected, ModeCommand command) =>
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(expected), JsonNode.Parse(command.ToParams().ToJsonString())),
            command.ToParams().ToJsonString());
}
