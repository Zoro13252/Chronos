namespace AppTimeTracker_Chronos_.Data;

/// <summary>Суммарное время за час. Используется почасовым графиком.</summary>
public sealed class HourlyUsage
{
    public int Hour { get; set; }

    public long Milliseconds { get; set; }
}
