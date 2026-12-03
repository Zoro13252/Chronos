namespace AppTimeTracker_Chronos_;

/// <summary>
/// Единое форматирование длительности: часы не обрезаются после 24 часов,
/// как это делает стандартный формат "hh".
/// </summary>
public static class TimeFormat
{
    public static string Format(TimeSpan value)
    {
        if (value < TimeSpan.Zero)
        {
            value = TimeSpan.Zero;
        }

        var hours = (long)value.TotalHours;
        return $"{hours:00}:{value.Minutes:00}:{value.Seconds:00}";
    }

    public static string FromMilliseconds(long milliseconds) => Format(TimeSpan.FromMilliseconds(milliseconds));
}
