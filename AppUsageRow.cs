using System.ComponentModel;
using System.Runtime.CompilerServices;
using Microsoft.Maui.Graphics;

namespace AppTimeTracker_Chronos_;

/// <summary>
/// Строка списка программ. Экземпляр живёт всё время, пока процесс есть в списке,
/// поэтому при обновлении меняется только текст времени, а ячейка не пересоздаётся.
/// </summary>
public sealed class AppUsageRow : INotifyPropertyChanged
{
    private static readonly Color NormalProgressColor = Color.FromArgb("#512BD4");
    private static readonly Color OverProgressColor = Color.FromArgb("#D13438");
    private static readonly Color NormalLimitTextColor = Color.FromArgb("#919191");

    private string _time = "";
    private long _milliseconds;
    private bool _hasLimit;
    private double _limitProgress;
    private string _limitText = "";
    private Color _progressColor = NormalProgressColor;
    private Color _limitTextColor = NormalLimitTextColor;

    public AppUsageRow(string name)
    {
        Name = name;
    }

    public string Name { get; }

    public long Milliseconds
    {
        get => _milliseconds;
        set
        {
            if (_milliseconds == value)
            {
                return;
            }

            _milliseconds = value;
            OnPropertyChanged();
        }
    }

    public string Time
    {
        get => _time;
        set
        {
            if (string.Equals(_time, value, StringComparison.Ordinal))
            {
                return;
            }

            _time = value;
            OnPropertyChanged();
        }
    }

    public bool HasLimit
    {
        get => _hasLimit;
        private set
        {
            if (_hasLimit == value)
            {
                return;
            }

            _hasLimit = value;
            OnPropertyChanged();
        }
    }

    public double LimitProgress
    {
        get => _limitProgress;
        private set
        {
            if (Math.Abs(_limitProgress - value) < 0.0001)
            {
                return;
            }

            _limitProgress = value;
            OnPropertyChanged();
        }
    }

    public string LimitText
    {
        get => _limitText;
        private set
        {
            if (string.Equals(_limitText, value, StringComparison.Ordinal))
            {
                return;
            }

            _limitText = value;
            OnPropertyChanged();
        }
    }

    public Color ProgressColor
    {
        get => _progressColor;
        private set
        {
            if (_progressColor == value)
            {
                return;
            }

            _progressColor = value;
            OnPropertyChanged();
        }
    }

    public Color LimitTextColor
    {
        get => _limitTextColor;
        private set
        {
            if (_limitTextColor == value)
            {
                return;
            }

            _limitTextColor = value;
            OnPropertyChanged();
        }
    }

    /// <summary>Обновляет отображение дневного лимита (0 минут — лимита нет).</summary>
    public void UpdateLimit(int dailyMinutes, TimeSpan used)
    {
        if (dailyMinutes <= 0)
        {
            HasLimit = false;
            return;
        }

        HasLimit = true;

        var over = used.TotalMinutes >= dailyMinutes;
        LimitProgress = Math.Clamp(used.TotalMinutes / dailyMinutes, 0d, 1d);
        LimitText = over
            ? $"лимит {TimeFormat.Format(TimeSpan.FromMinutes(dailyMinutes))} исчерпан"
            : $"из {TimeFormat.Format(TimeSpan.FromMinutes(dailyMinutes))}";
        ProgressColor = over ? OverProgressColor : NormalProgressColor;
        LimitTextColor = over ? OverProgressColor : NormalLimitTextColor;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}
