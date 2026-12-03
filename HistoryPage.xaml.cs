using System.Diagnostics;
using System.Globalization;
using AppTimeTracker_Chronos_.Charts;
using AppTimeTracker_Chronos_.Data;
using AppTimeTracker_Chronos_.Service;

namespace AppTimeTracker_Chronos_;

public partial class HistoryPage : ContentPage
{
    private const int DefaultPeriodDays = 7;

    private static readonly CultureInfo Russian = CultureInfo.GetCultureInfo("ru-RU");

    private readonly IUsageStore _store;
    private readonly ScreenTimeService _timeService;
    private readonly BarChartDrawable _chart = new();
    private readonly List<DateOnly> _chartDates = new();
    private readonly List<int> _chartHours = new();

    private int _periodDays = DefaultPeriodDays;
    private DateOnly _selectedDate;
    private int _selectedHour = -1;
    private bool _hourlyMode;
    private PointF? _lastTouch;
    private bool _loading;
    private bool _reloadRequested;

    public HistoryPage(IUsageStore store, ScreenTimeService timeService)
    {
        InitializeComponent();
        _store = store;
        _timeService = timeService;

        Chart.Drawable = _chart;
        Chart.StartInteraction += OnChartStartInteraction;
        Chart.EndInteraction += OnChartEndInteraction;

        UpdateModeButtons();
        UpdatePeriodButtons();
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await ReloadAsync();
    }

    private void OnSevenDaysClicked(object? sender, EventArgs e) => _ = ChangePeriodAsync(7);

    private void OnThirtyDaysClicked(object? sender, EventArgs e) => _ = ChangePeriodAsync(30);

    private void OnDaysModeClicked(object? sender, EventArgs e) => _ = ChangeModeAsync(false);

    private void OnHoursModeClicked(object? sender, EventArgs e) => _ = ChangeModeAsync(true);

    private async Task ChangePeriodAsync(int days)
    {
        if (_periodDays == days)
        {
            return;
        }

        _periodDays = days;
        UpdatePeriodButtons();
        await ReloadAsync();
    }

    private async Task ChangeModeAsync(bool hourly)
    {
        if (_hourlyMode == hourly)
        {
            return;
        }

        _hourlyMode = hourly;
        _selectedHour = -1;
        UpdateModeButtons();
        await ReloadAsync();
    }

    private async Task ReloadAsync()
    {
        if (_loading)
        {
            // Пользователь успел переключить период, пока шёл запрос: дозагрузим после него.
            _reloadRequested = true;
            return;
        }

        _loading = true;
        try
        {
            do
            {
                _reloadRequested = false;
                await LoadAsync();
            }
            while (_reloadRequested);
        }
        finally
        {
            _loading = false;
        }
    }

    private async Task LoadAsync()
    {
        // Буфер сервиса сбрасывается в БД раз в 15 секунд — догоняем, чтобы «сегодня»
        // на графике совпадало со вкладкой «Сегодня». Ошибка не должна ломать экран.
        try
        {
            await _timeService.FlushAsync();
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"History flush failed: {ex}");
        }

        try
        {
            var today = DateOnly.FromDateTime(DateTime.Now);
            if (_selectedDate == default)
            {
                _selectedDate = today;
            }

            if (_hourlyMode)
            {
                await LoadHourlyChartAsync(today);
            }
            else
            {
                await LoadDailyChartAsync(today);
            }

            DayHeaderLabel.Text = FormatDayHeader(_selectedDate, today);
            await LoadSelectedDayAsync();
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"History load failed: {ex}");
        }
    }

    private async Task LoadDailyChartAsync(DateOnly today)
    {
        var from = today.AddDays(-(_periodDays - 1));

        var totals = await _store.GetDailyTotalsAsync(from, today);
        var byDate = new Dictionary<DateOnly, long>(totals.Count);
        foreach (var item in totals)
        {
            byDate[ParseDate(item.LocalDate)] = item.Milliseconds;
        }

        _chartDates.Clear();
        _chartHours.Clear();

        var bars = new List<ChartBar>(_periodDays);
        for (var date = from; date <= today; date = date.AddDays(1))
        {
            byDate.TryGetValue(date, out var milliseconds);
            _chartDates.Add(date);
            bars.Add(new ChartBar(FormatBarLabel(date), milliseconds));
        }

        _chart.Bars = bars;

        if (_selectedDate < from || _selectedDate > today)
        {
            _selectedDate = today;
        }

        var selectedIndex = _chartDates.IndexOf(_selectedDate);
        if (selectedIndex < 0)
        {
            _selectedDate = today;
            selectedIndex = _chartDates.Count - 1;
        }

        _chart.SelectedIndex = selectedIndex;
        Chart.Invalidate();

        var total = 0L;
        foreach (var bar in bars)
        {
            total += bar.Milliseconds;
        }

        PeriodTotalLabel.Text = $"Всего за {_periodDays} дней: {TimeFormat.FromMilliseconds(total)}";

        var range = await _store.GetRangeAsync(from, today);
        var average = TimeFormat.FromMilliseconds(total / _periodDays);
        AverageLabel.Text = range.Count > 0
            ? $"В среднем: {average} · больше всего: {range[0].ProcessName}"
            : $"В среднем: {average}";
    }

    private async Task LoadHourlyChartAsync(DateOnly today)
    {
        var hourly = new long[24];
        if (_selectedDate == today)
        {
            var live = _timeService.HourlyToday;
            for (var hour = 0; hour < hourly.Length && hour < live.Count; hour++)
            {
                hourly[hour] = (long)Math.Round(live[hour].TotalMilliseconds);
            }
        }
        else
        {
            var stored = await _store.GetHourlyAsync(_selectedDate);
            foreach (var item in stored)
            {
                if (item.Hour is >= 0 and < 24)
                {
                    hourly[item.Hour] = item.Milliseconds;
                }
            }
        }

        _chartDates.Clear();
        _chartHours.Clear();

        var bars = new List<ChartBar>(24);
        for (var hour = 0; hour < 24; hour++)
        {
            _chartHours.Add(hour);
            bars.Add(new ChartBar(hour.ToString("00", CultureInfo.InvariantCulture), hourly[hour]));
        }

        _chart.Bars = bars;

        var selected = _selectedHour is >= 0 and < 24
            ? _selectedHour
            : _selectedDate == today
                ? DateTime.Now.Hour
                : IndexOfMax(hourly);

        _chart.SelectedIndex = selected;
        Chart.Invalidate();

        var dayTotal = 0L;
        foreach (var value in hourly)
        {
            dayTotal += value;
        }

        PeriodTotalLabel.Text = $"{_selectedDate:dd.MM}: {TimeFormat.FromMilliseconds(dayTotal)}";
        AverageLabel.Text = $"Час {selected:00}:00 — {TimeFormat.FromMilliseconds(hourly[selected])}";
    }

    private async Task LoadSelectedDayAsync()
    {
        try
        {
            var usage = await _store.GetDayAsync(_selectedDate);

            DayAppsList.ItemsSource = usage
                .Select(item =>
                {
                    var row = new AppUsageRow(item.ProcessName)
                    {
                        Milliseconds = item.Milliseconds,
                        Time = TimeFormat.FromMilliseconds(item.Milliseconds)
                    };
                    return row;
                })
                .ToList();
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"History day load failed: {ex}");
        }
    }

    private void OnChartStartInteraction(object? sender, TouchEventArgs e)
    {
        if (e.Touches.Length > 0)
        {
            _lastTouch = e.Touches[0];
        }
    }

    private async void OnChartEndInteraction(object? sender, TouchEventArgs e)
    {
        // На Windows отпускание приходит с точкой, на всякий случай держим точку нажатия.
        var point = e.Touches.Length > 0 ? e.Touches[0] : _lastTouch;
        _lastTouch = null;
        if (point is null)
        {
            return;
        }

        var width = (float)Chart.Width;
        if (width <= 0)
        {
            width = _chart.DrawnWidth;
        }

        var index = _chart.HitTest(point.Value.X, width);
        if (index < 0)
        {
            return;
        }

        if (_hourlyMode)
        {
            if (index == _chart.SelectedIndex)
            {
                return;
            }

            _selectedHour = index < _chartHours.Count ? _chartHours[index] : index;
            _chart.SelectedIndex = index;
            Chart.Invalidate();
            AverageLabel.Text = $"Час {_selectedHour:00}:00 — {TimeFormat.FromMilliseconds(_chart.Bars[index].Milliseconds)}";
            return;
        }

        if (index >= _chartDates.Count || _chartDates[index] == _selectedDate)
        {
            return;
        }

        _selectedDate = _chartDates[index];
        _selectedHour = -1;
        _chart.SelectedIndex = index;
        Chart.Invalidate();

        var today = DateOnly.FromDateTime(DateTime.Now);
        DayHeaderLabel.Text = FormatDayHeader(_selectedDate, today);

        try
        {
            await LoadSelectedDayAsync();
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"History selection failed: {ex}");
        }
    }

    private async void OnDayAppSelected(object? sender, SelectionChangedEventArgs e)
    {
        var row = e.CurrentSelection.FirstOrDefault() as AppUsageRow;

        // Выделение нужно только как жест «открыть график программы».
        DayAppsList.SelectedItem = null;

        if (row is null)
        {
            return;
        }

        try
        {
            await Shell.Current.GoToAsync($"appdetail?name={Uri.EscapeDataString(row.Name)}");
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Open app detail failed: {ex}");
        }
    }

    private void UpdatePeriodButtons()
    {
        SegmentButtonStyle.Apply(SevenDaysButton, _periodDays == 7);
        SegmentButtonStyle.Apply(ThirtyDaysButton, _periodDays == 30);
    }

    private void UpdateModeButtons()
    {
        SegmentButtonStyle.Apply(DaysModeButton, !_hourlyMode);
        SegmentButtonStyle.Apply(HoursModeButton, _hourlyMode);

        // В режиме «Часы» период дней не используется.
        SevenDaysButton.IsVisible = !_hourlyMode;
        ThirtyDaysButton.IsVisible = !_hourlyMode;
    }

    private static int IndexOfMax(long[] values)
    {
        var index = 0;
        for (var i = 1; i < values.Length; i++)
        {
            if (values[i] > values[index])
            {
                index = i;
            }
        }

        return index;
    }

    private static DateOnly ParseDate(string value) =>
        DateOnly.ParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static string FormatBarLabel(DateOnly date) =>
        date.ToString("dd.MM", CultureInfo.InvariantCulture);

    private static string FormatDayHeader(DateOnly date, DateOnly today) =>
        date == today
            ? "Сегодня"
            : date.ToString("dddd, d MMMM", Russian);
}
