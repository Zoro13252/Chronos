using System.Diagnostics;
using System.Globalization;
using AppTimeTracker_Chronos_.Charts;
using AppTimeTracker_Chronos_.Data;
using AppTimeTracker_Chronos_.Service;

namespace AppTimeTracker_Chronos_;

public partial class AppDetailPage : ContentPage, IQueryAttributable
{
    private const int DefaultPeriodDays = 7;

    private readonly IUsageStore _store;
    private readonly ScreenTimeService _timeService;
    private readonly BarChartDrawable _chart = new();
    private readonly List<DateOnly> _chartDates = new();

    private string _processName = "";
    private int _periodDays = DefaultPeriodDays;
    private DateOnly _selectedDate;
    private PointF? _lastTouch;

    public AppDetailPage(IUsageStore store, ScreenTimeService timeService)
    {
        InitializeComponent();
        _store = store;
        _timeService = timeService;

        Chart.Drawable = _chart;
        Chart.StartInteraction += OnChartStartInteraction;
        Chart.EndInteraction += OnChartEndInteraction;

        UpdatePeriodButtons();
    }

    public void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        if (query.TryGetValue("name", out var value) &&
            value is string name &&
            !string.IsNullOrWhiteSpace(name))
        {
            _processName = name;
            NameLabel.Text = name;
            Title = name;
        }
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await LoadAsync();
    }

    private void OnSevenDaysClicked(object? sender, EventArgs e) => _ = ChangePeriodAsync(7);

    private void OnThirtyDaysClicked(object? sender, EventArgs e) => _ = ChangePeriodAsync(30);

    private async Task ChangePeriodAsync(int days)
    {
        if (_periodDays == days)
        {
            return;
        }

        _periodDays = days;
        UpdatePeriodButtons();
        await LoadAsync();
    }

    private async Task LoadAsync()
    {
        if (string.IsNullOrEmpty(_processName))
        {
            return;
        }

        try
        {
            await _timeService.FlushAsync();
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"App detail flush failed: {ex}");
        }

        try
        {
            var today = DateOnly.FromDateTime(DateTime.Now);
            var from = today.AddDays(-(_periodDays - 1));

            var totals = await _store.GetDailyTotalsForProcessAsync(_processName, from, today);
            var byDate = new Dictionary<DateOnly, long>(totals.Count);
            foreach (var item in totals)
            {
                byDate[ParseDate(item.LocalDate)] = item.Milliseconds;
            }

            _chartDates.Clear();
            var bars = new List<ChartBar>(_periodDays);
            for (var date = from; date <= today; date = date.AddDays(1))
            {
                byDate.TryGetValue(date, out var milliseconds);
                _chartDates.Add(date);
                bars.Add(new ChartBar(
                    date.ToString("dd.MM", CultureInfo.InvariantCulture),
                    milliseconds));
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
            var best = 0L;
            var bestDate = today;
            foreach (var date in _chartDates)
            {
                byDate.TryGetValue(date, out var milliseconds);
                total += milliseconds;
                if (milliseconds > best)
                {
                    best = milliseconds;
                    bestDate = date;
                }
            }

            PeriodTotalLabel.Text = $"Всего за {_periodDays} дней: {TimeFormat.FromMilliseconds(total)}";
            SummaryLabel.Text = best > 0
                ? $"В среднем: {TimeFormat.FromMilliseconds(total / _periodDays)} · лучший день: {bestDate:dd.MM} — {TimeFormat.FromMilliseconds(best)}"
                : "Нет данных за этот период";

            UpdateSelectionLabel(selectedIndex);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"App detail load failed: {ex}");
        }
    }

    private void UpdateSelectionLabel(int index)
    {
        if (index < 0 || index >= _chartDates.Count || index >= _chart.Bars.Count)
        {
            SelectionLabel.Text = "";
            return;
        }

        var date = _chartDates[index];
        var today = DateOnly.FromDateTime(DateTime.Now);
        var value = TimeFormat.FromMilliseconds(_chart.Bars[index].Milliseconds);

        SelectionLabel.Text = date == today
            ? $"Сегодня — {value}"
            : $"{date:dd.MM} — {value}";
    }

    private void OnChartStartInteraction(object? sender, TouchEventArgs e)
    {
        if (e.Touches.Length > 0)
        {
            _lastTouch = e.Touches[0];
        }
    }

    private void OnChartEndInteraction(object? sender, TouchEventArgs e)
    {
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
        if (index < 0 || index >= _chartDates.Count || index == _chart.SelectedIndex)
        {
            return;
        }

        _selectedDate = _chartDates[index];
        _chart.SelectedIndex = index;
        Chart.Invalidate();
        UpdateSelectionLabel(index);
    }

    private void UpdatePeriodButtons()
    {
        SegmentButtonStyle.Apply(SevenDaysButton, _periodDays == 7);
        SegmentButtonStyle.Apply(ThirtyDaysButton, _periodDays == 30);
    }

    private static DateOnly ParseDate(string value) =>
        DateOnly.ParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture);
}
