using System.Diagnostics;
using AppTimeTracker_Chronos_.Data;

namespace AppTimeTracker_Chronos_.Service;

public sealed class ScreenTimeService
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan FlushInterval = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan MaxDelta = TimeSpan.FromTicks(PollInterval.Ticks * 2);

    private readonly IAppMonitor _monitor;
    private readonly IUsageStore _store;
    private readonly string _ownProcessName;
    private readonly object _stateLock = new();
    private readonly Dictionary<string, TimeSpan> _usage = new(StringComparer.OrdinalIgnoreCase);
    private readonly TimeSpan[] _hourlyToday = new TimeSpan[24];
    private readonly Dictionary<(DateOnly Date, int Hour), Dictionary<string, long>> _pending = new();
    private readonly SemaphoreSlim _lifecycleLock = new(1, 1);

    private CancellationTokenSource? _cts;
    private Task? _loopTask;
    private DateOnly _currentDate;
    private long _lastTimestamp;
    private TimeSpan _sinceFlush;

    public ScreenTimeService(IAppMonitor monitor, IUsageStore store)
    {
        _monitor = monitor;
        _store = store;
        _ownProcessName = Process.GetCurrentProcess().ProcessName;
        _currentDate = DateOnly.FromDateTime(DateTime.Now);
    }

    public IReadOnlyDictionary<string, TimeSpan> Usage
    {
        get
        {
            lock (_stateLock)
            {
                return new Dictionary<string, TimeSpan>(_usage);
            }
        }
    }

    /// <summary>Время по часам за сегодня: 24 ячейки, включая ещё не сброшенный в БД буфер.</summary>
    public IReadOnlyList<TimeSpan> HourlyToday
    {
        get
        {
            lock (_stateLock)
            {
                return (TimeSpan[])_hourlyToday.Clone();
            }
        }
    }

    public async Task StartAsync()
    {
        await _lifecycleLock.WaitAsync().ConfigureAwait(false);
        try
        {
            if (_loopTask is not null)
            {
                return;
            }

            await _store.InitializeAsync().ConfigureAwait(false);

            var today = DateOnly.FromDateTime(DateTime.Now);
            var todayUsage = await _store.GetDayAsync(today).ConfigureAwait(false);
            var todayHourly = await _store.GetHourlyAsync(today).ConfigureAwait(false);

            lock (_stateLock)
            {
                _usage.Clear();
                foreach (var item in todayUsage)
                {
                    _usage[item.ProcessName] = TimeSpan.FromMilliseconds(item.Milliseconds);
                }

                Array.Clear(_hourlyToday);
                foreach (var item in todayHourly)
                {
                    if (item.Hour is >= 0 and < 24)
                    {
                        _hourlyToday[item.Hour] = TimeSpan.FromMilliseconds(item.Milliseconds);
                    }
                }

                _currentDate = today;
            }

            _lastTimestamp = Stopwatch.GetTimestamp();
            _sinceFlush = TimeSpan.Zero;

            var cts = new CancellationTokenSource();
            _cts = cts;
            _loopTask = Task.Run(() => RunAsync(cts.Token));
        }
        finally
        {
            _lifecycleLock.Release();
        }
    }

    public async Task StopAsync()
    {
        CancellationTokenSource? cts;
        Task? loop;

        await _lifecycleLock.WaitAsync().ConfigureAwait(false);
        try
        {
            cts = _cts;
            loop = _loopTask;
            _cts = null;
            _loopTask = null;
        }
        finally
        {
            _lifecycleLock.Release();
        }

        if (cts is null)
        {
            return;
        }

        cts.Cancel();
        try
        {
            if (loop is not null)
            {
                await loop.ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
        }
        finally
        {
            cts.Dispose();
        }

        await FlushAsync().ConfigureAwait(false);
    }

    public async Task FlushAsync()
    {
        List<UsageDelta> deltas;

        lock (_stateLock)
        {
            if (_pending.Count == 0)
            {
                return;
            }

            deltas = BuildDeltas(_pending);
            _pending.Clear();
        }

        try
        {
            await _store.AddAsync(deltas).ConfigureAwait(false);
        }
        catch
        {
            lock (_stateLock)
            {
                AddPendingLocked(_pending, deltas);
            }

            throw;
        }
    }

    private async Task RunAsync(CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(PollInterval, token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                break;
            }

            try
            {
                Sample();
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Screen time sample failed: {ex}");
            }

            if (_sinceFlush >= FlushInterval)
            {
                _sinceFlush = TimeSpan.Zero;
                try
                {
                    await FlushAsync().ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"Screen time flush failed: {ex}");
                }
            }
        }
    }

    private void Sample()
    {
        var now = Stopwatch.GetTimestamp();
        var delta = Stopwatch.GetElapsedTime(_lastTimestamp, now);
        _lastTimestamp = now;

        if (delta > MaxDelta)
        {
            delta = MaxDelta;
        }

        if (delta <= TimeSpan.Zero)
        {
            return;
        }

        _sinceFlush += delta;

        var localNow = DateTime.Now;
        var date = DateOnly.FromDateTime(localNow);
        var hour = localNow.Hour;

        lock (_stateLock)
        {
            if (date != _currentDate)
            {
                _usage.Clear();
                Array.Clear(_hourlyToday);
                _currentDate = date;
            }
        }

        var processName = _monitor.GetActiveProcessName();
        if (string.IsNullOrEmpty(processName) ||
            string.Equals(processName, _ownProcessName, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        var milliseconds = (long)Math.Round(delta.TotalMilliseconds);
        if (milliseconds <= 0)
        {
            return;
        }

        var measured = TimeSpan.FromMilliseconds(milliseconds);

        lock (_stateLock)
        {
            _usage[processName] = _usage.TryGetValue(processName, out var total)
                ? total + measured
                : measured;

            _hourlyToday[hour] += measured;

            AddPendingLocked(date, hour, processName, milliseconds);
        }
    }

    private void AddPendingLocked(DateOnly date, int hour, string processName, long milliseconds)
    {
        var key = (date, hour);
        if (!_pending.TryGetValue(key, out var byProcess))
        {
            byProcess = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
            _pending[key] = byProcess;
        }

        byProcess[processName] = byProcess.TryGetValue(processName, out var existing)
            ? existing + milliseconds
            : milliseconds;
    }

    private static void AddPendingLocked(
        Dictionary<(DateOnly Date, int Hour), Dictionary<string, long>> pending,
        IEnumerable<UsageDelta> deltas)
    {
        foreach (var delta in deltas)
        {
            var key = (delta.Date, delta.Hour);
            if (!pending.TryGetValue(key, out var byProcess))
            {
                byProcess = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
                pending[key] = byProcess;
            }

            byProcess[delta.ProcessName] = byProcess.TryGetValue(delta.ProcessName, out var existing)
                ? existing + delta.Milliseconds
                : delta.Milliseconds;
        }
    }

    private static List<UsageDelta> BuildDeltas(
        Dictionary<(DateOnly Date, int Hour), Dictionary<string, long>> pending)
    {
        var deltas = new List<UsageDelta>();
        foreach (var ((date, hour), byProcess) in pending)
        {
            foreach (var (processName, milliseconds) in byProcess)
            {
                if (milliseconds > 0)
                {
                    deltas.Add(new UsageDelta(date, hour, processName, milliseconds));
                }
            }
        }

        return deltas;
    }
}
