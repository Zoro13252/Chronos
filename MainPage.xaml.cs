using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using AppTimeTracker_Chronos_.Charts;
using AppTimeTracker_Chronos_.Service;

namespace AppTimeTracker_Chronos_;

public partial class MainPage : ContentPage
{
    private readonly ScreenTimeService _timeService;
    private readonly LimitService _limitService;
    private readonly ObservableCollection<AppUsageRow> _rows = new();
    private readonly Dictionary<string, AppUsageRow> _rowsByName = new(StringComparer.OrdinalIgnoreCase);
    private readonly BarChartDrawable _hourlyChart = new();

    private IDispatcherTimer? _uiTimer;
    private string? _totalText;
    private string? _hourlyCaptionText;

    public MainPage(ScreenTimeService timeService, LimitService limitService)
    {
        InitializeComponent();
        _timeService = timeService;
        _limitService = limitService;

        // Источник строк задаётся один раз: дальше меняются только значения внутри строк,
        // иначе CollectionView на каждом тике пересоздаёт ячейки и список мигает.
        AppsList.ItemsSource = _rows;
        HourlyChart.Drawable = _hourlyChart;
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();

        _uiTimer?.Stop();
        _uiTimer = Dispatcher.CreateTimer();
        _uiTimer.Interval = TimeSpan.FromSeconds(1);
        _uiTimer.Tick += (_, _) => UpdateUI();
        _uiTimer.Start();
        UpdateUI();
    }

    protected override void OnDisappearing()
    {
        _uiTimer?.Stop();
        _uiTimer = null;

        base.OnDisappearing();
    }

    private void UpdateUI()
    {
        var snapshot = _timeService.Usage;
        var limits = _limitService.Limits;

        var total = TimeSpan.Zero;
        foreach (var value in snapshot.Values)
        {
            total += value;
        }

        var totalText = $"Всего: {TimeFormat.Format(total)}";
        if (_totalText != totalText)
        {
            _totalText = totalText;
            TotalLabel.Text = totalText;
        }

        // Тай-брейк по имени нужен, чтобы при равных значениях порядок не дёргался.
        var ordered = snapshot
            .Select(pair => (Name: pair.Key, Milliseconds: (long)Math.Round(pair.Value.TotalMilliseconds)))
            .OrderByDescending(item => item.Milliseconds)
            .ThenBy(item => item.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

        ApplyRows(ordered, limits);
        UpdateHourlyChart();
    }

    private void UpdateHourlyChart()
    {
        var hourly = _timeService.HourlyToday;
        var currentHour = DateTime.Now.Hour;
        var bars = new List<ChartBar>(24);

        for (var hour = 0; hour < 24; hour++)
        {
            var value = hour < hourly.Count ? hourly[hour] : TimeSpan.Zero;
            bars.Add(new ChartBar(
                hour.ToString("00", CultureInfo.InvariantCulture),
                (long)Math.Round(value.TotalMilliseconds)));
        }

        _hourlyChart.Bars = bars;
        _hourlyChart.SelectedIndex = currentHour;
        HourlyChart.Invalidate();

        var currentValue = currentHour < hourly.Count ? hourly[currentHour] : TimeSpan.Zero;
        var caption = $"Текущий час {currentHour:00}:00 — {TimeFormat.Format(currentValue)}";
        if (!string.Equals(_hourlyCaptionText, caption, StringComparison.Ordinal))
        {
            _hourlyCaptionText = caption;
            HourlyCaptionLabel.Text = caption;
        }
    }

    private void ApplyRows(
        IReadOnlyList<(string Name, long Milliseconds)> ordered,
        IReadOnlyDictionary<string, int> limits)
    {
        var present = new HashSet<string>(ordered.Select(item => item.Name), StringComparer.OrdinalIgnoreCase);

        for (var i = _rows.Count - 1; i >= 0; i--)
        {
            if (present.Contains(_rows[i].Name))
            {
                continue;
            }

            _rowsByName.Remove(_rows[i].Name);
            _rows.RemoveAt(i);
        }

        foreach (var item in ordered)
        {
            if (!_rowsByName.TryGetValue(item.Name, out var row))
            {
                row = new AppUsageRow(item.Name);
                _rowsByName[item.Name] = row;
                _rows.Add(row);
            }

            var used = TimeSpan.FromMilliseconds(item.Milliseconds);
            row.Milliseconds = item.Milliseconds;
            row.Time = TimeFormat.Format(used);
            row.UpdateLimit(limits.TryGetValue(item.Name, out var minutes) ? minutes : 0, used);
        }

        for (var target = 0; target < ordered.Count; target++)
        {
            if (!_rowsByName.TryGetValue(ordered[target].Name, out var row))
            {
                continue;
            }

            var current = _rows.IndexOf(row);
            if (current >= 0 && current != target)
            {
                _rows.Move(current, target);
            }
        }
    }

    private async void OnAppSelected(object? sender, SelectionChangedEventArgs e)
    {
        var row = e.CurrentSelection.FirstOrDefault() as AppUsageRow;

        // Снимаем выделение сразу: оно нужно только как жест «настроить лимит».
        AppsList.SelectedItem = null;

        if (row is null)
        {
            return;
        }

        var current = _limitService.Limits.TryGetValue(row.Name, out var minutes) ? minutes : 0;
        var result = await DisplayPromptAsync(
            "Дневной лимит",
            $"{row.Name}: сколько минут в день? 0 — без лимита",
            accept: "Сохранить",
            cancel: "Отмена",
            placeholder: "Минуты",
            maxLength: 4,
            keyboard: Keyboard.Numeric,
            initialValue: current > 0 ? current.ToString(CultureInfo.InvariantCulture) : "");

        if (result is null)
        {
            return;
        }

        if (!int.TryParse(result.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed) || parsed < 0)
        {
            await DisplayAlertAsync("Дневной лимит", "Нужно целое число минут от 0 до 9999.", "Ок");
            return;
        }

        try
        {
            await _limitService.SetLimitAsync(row.Name, Math.Min(parsed, 9999));
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Limit save failed: {ex}");
            await DisplayAlertAsync("Дневной лимит", "Не удалось сохранить лимит.", "Ок");
        }

        UpdateUI();
    }
}
