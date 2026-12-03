using System.Diagnostics;
using System.Globalization;
using AppTimeTracker_Chronos_.Data;

namespace AppTimeTracker_Chronos_.Service;

/// <summary>
/// Следит за дневными лимитами по живому снимку <see cref="ScreenTimeService"/>.
/// Уведомление о превышении показывается не чаще одного раза в сутки на программу.
/// </summary>
public sealed class LimitService
{
    private static readonly TimeSpan CheckInterval = TimeSpan.FromSeconds(2);

    private readonly ScreenTimeService _timeService;
    private readonly IUsageStore _store;
    private readonly INotificationService _notifications;
    private readonly Dictionary<string, AppLimit> _limits = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _limitsLock = new();
    private readonly SemaphoreSlim _checkLock = new(1, 1);
    private readonly SemaphoreSlim _lifecycleLock = new(1, 1);

    private CancellationTokenSource? _cts;
    private Task? _loopTask;
    private bool _loaded;

    public LimitService(ScreenTimeService timeService, IUsageStore store, INotificationService notifications)
    {
        _timeService = timeService;
        _store = store;
        _notifications = notifications;
    }

    /// <summary>Текущие лимиты: имя программы → минуты в день.</summary>
    public IReadOnlyDictionary<string, int> Limits
    {
        get
        {
            var result = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            lock (_limitsLock)
            {
                foreach (var (name, limit) in _limits)
                {
                    result[name] = limit.DailyMinutes;
                }
            }

            return result;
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

            await EnsureLoadedAsync().ConfigureAwait(false);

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
    }

    /// <summary>
    /// Сохраняет лимит (0 — удалить) и сразу проверяет его: новый или понижённый
    /// лимит может быть уже превышен.
    /// </summary>
    public async Task SetLimitAsync(string processName, int dailyMinutes)
    {
        if (string.IsNullOrWhiteSpace(processName))
        {
            return;
        }

        await _store.SetLimitAsync(processName, dailyMinutes).ConfigureAwait(false);
        await EnsureLoadedAsync().ConfigureAwait(false);
        await ReloadLimitsAsync().ConfigureAwait(false);
        await CheckAsync().ConfigureAwait(false);
    }

    private async Task EnsureLoadedAsync()
    {
        if (_loaded)
        {
            return;
        }

        await ReloadLimitsAsync().ConfigureAwait(false);
    }

    private async Task ReloadLimitsAsync()
    {
        var limits = await _store.GetLimitsAsync().ConfigureAwait(false);

        lock (_limitsLock)
        {
            _limits.Clear();
            foreach (var limit in limits)
            {
                _limits[limit.ProcessName] = limit;
            }
        }

        _loaded = true;
    }

    private async Task RunAsync(CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(CheckInterval, token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                break;
            }

            try
            {
                await CheckAsync().ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Limit check failed: {ex}");
            }
        }
    }

    private async Task CheckAsync()
    {
        // Проверки не должны наслаиваться друг на друга.
        if (!await _checkLock.WaitAsync(0).ConfigureAwait(false))
        {
            return;
        }

        try
        {
            var today = DateOnly.FromDateTime(DateTime.Now);
            var todayText = today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

            // Снимок сервиса использует регистронезависимые ключи не всегда,
            // поэтому строим собственный словарь без учёта регистра.
            var usage = new Dictionary<string, TimeSpan>(StringComparer.OrdinalIgnoreCase);
            foreach (var pair in _timeService.Usage)
            {
                usage[pair.Key] = pair.Value;
            }

            List<(string Name, int Minutes, TimeSpan Used)>? pending = null;

            lock (_limitsLock)
            {
                foreach (var limit in _limits.Values)
                {
                    if (limit.DailyMinutes <= 0)
                    {
                        continue;
                    }

                    if (string.Equals(limit.LastNotifiedDate, todayText, StringComparison.Ordinal))
                    {
                        continue;
                    }

                    if (!usage.TryGetValue(limit.ProcessName, out var used))
                    {
                        continue;
                    }

                    if (used.TotalMinutes < limit.DailyMinutes)
                    {
                        continue;
                    }

                    // Помечаем сразу, чтобы не показать уведомление дважды.
                    limit.LastNotifiedDate = todayText;
                    (pending ??= []).Add((limit.ProcessName, limit.DailyMinutes, used));
                }
            }

            if (pending is null)
            {
                return;
            }

            foreach (var item in pending)
            {
                try
                {
                    await _notifications
                        .ShowLimitReachedAsync(item.Name, TimeSpan.FromMinutes(item.Minutes), item.Used)
                        .ConfigureAwait(false);

                    await _store.MarkLimitNotifiedAsync(item.Name, today).ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"Limit notification failed: {ex}");
                }
            }
        }
        finally
        {
            _checkLock.Release();
        }
    }
}
