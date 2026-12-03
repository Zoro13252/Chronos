namespace AppTimeTracker_Chronos_.Data;

/// <summary>
/// Суммарное время за один день. Используется графиком истории (7/30 дней).
/// </summary>
public sealed class DailyUsage
{
    public string LocalDate { get; set; } = "";

    public long Milliseconds { get; set; }
}
