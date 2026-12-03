namespace AppTimeTracker_Chronos_.Data;

public interface IUsageStore
{
    Task InitializeAsync(CancellationToken cancellationToken = default);

    Task AddAsync(IReadOnlyList<UsageDelta> deltas, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<AppUsage>> GetDayAsync(DateOnly date, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<AppUsage>> GetRangeAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<DailyUsage>> GetDailyTotalsAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<HourlyUsage>> GetHourlyAsync(DateOnly date, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<DailyUsage>> GetDailyTotalsForProcessAsync(string processName, DateOnly from, DateOnly to, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<AppLimit>> GetLimitsAsync(CancellationToken cancellationToken = default);

    /// <summary>Сохраняет дневной лимит в минутах; 0 удаляет лимит.</summary>
    Task SetLimitAsync(string processName, int dailyMinutes, CancellationToken cancellationToken = default);

    Task MarkLimitNotifiedAsync(string processName, DateOnly date, CancellationToken cancellationToken = default);
}
