namespace Marstek.Core;

/// <summary>Polls one station and keeps the last good reading while it is offline.</summary>
public sealed class StationMonitor : IDisposable
{
    private readonly CancellationTokenSource _stop = new();
    private readonly SemaphoreSlim _poll = new(1, 1);

    public StationMonitor(MarstekClient client, TimeSpan? interval = null)
    {
        Client = client;
        Interval = interval ?? TimeSpan.FromSeconds(60);
    }

    public MarstekClient Client { get; }
    public TimeSpan Interval { get; }
    public DeviceInfo? Device { get; private set; }
    public Snapshot? Last { get; private set; }

    /// <summary>Why the last poll failed, or null when <see cref="Last"/> is current.</summary>
    public string? Error { get; private set; }

    /// <summary>Raised after every poll, on the context that called <see cref="RunAsync"/> or <see cref="RefreshAsync"/>.</summary>
    public event Action<bool>? Polled;

    public async Task RunAsync()
    {
        try
        {
            while (true)
            {
                await RefreshAsync();
                await Task.Delay(Interval, _stop.Token);
            }
        }
        catch (OperationCanceledException) { }
    }

    public async Task RefreshAsync()
    {
        await _poll.WaitAsync(_stop.Token);
        try
        {
            var ct = _stop.Token;
            try
            {
                Device ??= await Client.GetDeviceAsync(ct);
                var energy = await Client.GetEnergyAsync(ct);
                Last = new(DateTimeOffset.Now, energy, await Optional(Client.GetModeAsync(ct)), await Optional(Client.GetMeterAsync(ct)));
                Error = null;
            }
            catch (StationException e) { Error = e.Message; }
            ct.ThrowIfCancellationRequested();
        }
        finally { _poll.Release(); }
        Polled?.Invoke(Error is null);
    }

    public void Dispose() => _stop.Cancel();

    // The charge matters most: a reading is still useful when a secondary request fails.
    private static async Task<T?> Optional<T>(Task<T> request) where T : class?
    {
        try { return await request; }
        catch (StationException) { return null; }
    }
}
