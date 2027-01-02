namespace Marstek.Core;

/// <summary>
/// Polls one station and keeps the last good reading while it is offline. While <see cref="Fast"/> is on, the charge
/// and power are read more often; the mode and the meter keep the slow pace, and so does a station that stopped answering.
/// </summary>
public sealed class StationMonitor : IDisposable
{
    private readonly CancellationTokenSource _stop = new();
    private readonly SemaphoreSlim _poll = new(1, 1);

    private TaskCompletionSource _paceChanged = NewSignal();
    private DateTime _lastPoll, _lastFull;
    private volatile bool _fast;

    public StationMonitor(MarstekClient client, TimeSpan? interval = null, TimeSpan? fastInterval = null)
    {
        Client = client;
        Interval = interval ?? TimeSpan.FromSeconds(60);
        FastInterval = fastInterval ?? TimeSpan.FromSeconds(15);
    }

    public MarstekClient Client { get; }
    public TimeSpan Interval { get; }
    public TimeSpan FastInterval { get; }

    /// <summary>Takes effect at once: turning it on polls right away when the last reading is already old enough.</summary>
    public bool Fast
    {
        get => _fast;
        set
        {
            if (_fast == value) return;
            _fast = value;
            Interlocked.Exchange(ref _paceChanged, NewSignal()).TrySetResult();
        }
    }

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
                // Half a fast step early, so that the slow part does not slip to the next step.
                await PollAsync(full: Error is not null || DateTime.UtcNow - _lastFull >= Interval - FastInterval / 2);
                await WaitAsync();
            }
        }
        catch (OperationCanceledException) { }
    }

    /// <summary>Reads everything now.</summary>
    public Task RefreshAsync() => PollAsync(full: true);

    private async Task WaitAsync()
    {
        while (true)
        {
            var changed = Volatile.Read(ref _paceChanged).Task;
            var wait = _lastPoll + (Fast && Error is null ? FastInterval : Interval) - DateTime.UtcNow;
            if (wait <= TimeSpan.Zero) return;
            await Task.WhenAny(Task.Delay(wait, _stop.Token), changed);
            _stop.Token.ThrowIfCancellationRequested();
        }
    }

    private async Task PollAsync(bool full)
    {
        await _poll.WaitAsync(_stop.Token);
        try
        {
            var ct = _stop.Token;
            try
            {
                Device ??= await Client.GetDeviceAsync(ct);
                var energy = await Client.GetEnergyAsync(ct);
                var time = DateTimeOffset.Now;
                if (full || Last is null)
                {
                    Last = new(time, energy, await Optional(Client.GetModeAsync(ct)), await Optional(Client.GetMeterAsync(ct)));
                    _lastFull = DateTime.UtcNow;
                }
                else Last = Last with { Time = time, Energy = energy };
                Error = null;
            }
            catch (StationException e) { Error = e.Message; }
            ct.ThrowIfCancellationRequested();
        }
        finally
        {
            _lastPoll = DateTime.UtcNow;
            _poll.Release();
        }
        Polled?.Invoke(Error is null);
    }

    public void Dispose() => _stop.Cancel();

    private static TaskCompletionSource NewSignal() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    // The charge matters most: a reading is still useful when a secondary request fails.
    private static async Task<T?> Optional<T>(Task<T> request) where T : class?
    {
        try { return await request; }
        catch (StationException) { return null; }
    }
}
