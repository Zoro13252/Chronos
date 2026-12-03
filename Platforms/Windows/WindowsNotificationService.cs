using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Devices;
using Microsoft.Maui.Platform;
using Microsoft.Maui.Controls.Shapes;
using WinRT.Interop;

namespace AppTimeTracker_Chronos_.Service;

/// <summary>
/// Уведомление о лимите — собственное окно-тост поверх остальных окон.
/// Не требует packaged identity или ярлыка с AUMID, поэтому работает в unpackaged-сборке.
/// </summary>
public sealed class WindowsNotificationService : INotificationService
{
    private const int ToastWidth = 360;
    private const int ToastHeight = 92;
    private const int ScreenMargin = 16;

    private const int GWL_STYLE = -16;
    private const int GWL_EXSTYLE = -20;

    private const int WS_CAPTION = 0x00C00000;
    private const int WS_THICKFRAME = 0x00040000;
    private const int WS_SYSMENU = 0x00080000;
    private const int WS_MINIMIZEBOX = 0x00020000;
    private const int WS_MAXIMIZEBOX = 0x00010000;

    private const int WS_EX_TOOLWINDOW = 0x00000080;
    private const int WS_EX_TOPMOST = 0x00000008;
    private const int WS_EX_NOACTIVATE = 0x08000000;

    private const uint SWP_NOSIZE = 0x0001;
    private const uint SWP_NOMOVE = 0x0002;
    private const uint SWP_NOACTIVATE = 0x0010;
    private const uint SWP_FRAMECHANGED = 0x0020;
    private const uint SWP_SHOWWINDOW = 0x0040;

    private static readonly IntPtr HwndTopmost = new(-1);
    private static readonly TimeSpan VisibleDuration = TimeSpan.FromSeconds(8);
    private static readonly Color AccentColor = Color.FromArgb("#2B0B98");

    private readonly Queue<PendingToast> _queue = new();
    private readonly object _queueLock = new();

    private bool _pumpRunning;

    public Task ShowLimitReachedAsync(string processName, TimeSpan limit, TimeSpan used)
    {
        lock (_queueLock)
        {
            _queue.Enqueue(new PendingToast(processName, limit, used));
            if (_pumpRunning)
            {
                return Task.CompletedTask;
            }

            _pumpRunning = true;
        }

        // Тост показывается по одному, чтобы уведомления не накладывались друг на друга.
        _ = MainThread.InvokeOnMainThreadAsync(PumpQueueAsync);
        return Task.CompletedTask;
    }

    private async Task PumpQueueAsync()
    {
        while (true)
        {
            PendingToast? toast;
            lock (_queueLock)
            {
                if (_queue.Count > 0)
                {
                    toast = _queue.Dequeue();
                }
                else
                {
                    _pumpRunning = false;
                    return;
                }
            }

            if (toast is null)
            {
                continue;
            }

            try
            {
                await ShowToastAsync(toast.Value);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Toast failed: {ex}");
            }

            await Task.Delay(400);
        }
    }

    private static async Task ShowToastAsync(PendingToast toast)
    {
        var app = Application.Current;
        if (app is null)
        {
            return;
        }

        var dismissed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var window = CreateToastWindow(toast, () => dismissed.TrySetResult());

        app.OpenWindow(window);
        try
        {
            await Task.WhenAny(Task.Delay(VisibleDuration), dismissed.Task);
        }
        finally
        {
            try
            {
                app.CloseWindow(window);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Toast close failed: {ex}");
            }
        }
    }

    private static Window CreateToastWindow(PendingToast toast, Action dismiss)
    {
        var title = new Label
        {
            Text = "Chronos · дневной лимит",
            FontSize = 11,
            TextColor = Color.FromArgb("#DFD8F7")
        };

        var message = new Label
        {
            Text = $"{toast.ProcessName}: {TimeFormat.Format(toast.Used)} из {TimeFormat.Format(toast.Limit)}",
            FontSize = 15,
            FontAttributes = FontAttributes.Bold,
            TextColor = Colors.White,
            LineBreakMode = LineBreakMode.WordWrap
        };

        var hint = new Label
        {
            Text = "Нажмите, чтобы закрыть",
            FontSize = 10,
            TextColor = Color.FromArgb("#C8C8C8")
        };

        var stack = new VerticalStackLayout { Spacing = 3 };
        stack.Children.Add(title);
        stack.Children.Add(message);
        stack.Children.Add(hint);

        var border = new Border
        {
            Content = stack,
            Padding = new Thickness(16, 10),
            StrokeThickness = 0,
            BackgroundColor = AccentColor,
            StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(10) }
        };

        var tap = new TapGestureRecognizer();
        tap.Tapped += (_, _) => dismiss();
        border.GestureRecognizers.Add(tap);

        var page = new ContentPage
        {
            BackgroundColor = AccentColor,
            Content = border
        };

        var (x, y) = GetToastPosition();

        var window = new Window(page)
        {
            Title = "Chronos",
            Width = ToastWidth,
            Height = ToastHeight,
            X = x,
            Y = y
        };

        window.Created += (_, _) => ApplyToastStyle(window);
        return window;
    }

    private static (double X, double Y) GetToastPosition()
    {
        try
        {
            var display = DeviceDisplay.MainDisplayInfo;
            var density = display.Density > 0 ? display.Density : 1d;
            var screenWidth = display.Width / density;
            var screenHeight = display.Height / density;

            var x = screenWidth - ToastWidth - ScreenMargin;
            var y = screenHeight - ToastHeight - ScreenMargin;
            return (Math.Max(0, x), Math.Max(0, y));
        }
        catch
        {
            return (100, 100);
        }
    }

    /// <summary>
    /// Убирает рамку и заголовок, убирает окно из таскбара и держит его поверх остальных.
    /// Если Win32-вызов не сработал, тост остаётся обычным маленьким окном — уведомление всё равно видно.
    /// </summary>
    private static void ApplyToastStyle(Window window)
    {
        try
        {
            if (window.Handler?.PlatformView is not MauiWinUIWindow platformWindow)
            {
                return;
            }

            var hwnd = WindowNative.GetWindowHandle(platformWindow);

            var style = GetWindowLongPtr(hwnd, GWL_STYLE).ToInt64();
            style &= ~(long)(WS_CAPTION | WS_THICKFRAME | WS_SYSMENU | WS_MINIMIZEBOX | WS_MAXIMIZEBOX);
            SetWindowLongPtr(hwnd, GWL_STYLE, new IntPtr(style));

            var exStyle = GetWindowLongPtr(hwnd, GWL_EXSTYLE).ToInt64();
            exStyle |= WS_EX_TOOLWINDOW | WS_EX_TOPMOST | WS_EX_NOACTIVATE;
            SetWindowLongPtr(hwnd, GWL_EXSTYLE, new IntPtr(exStyle));

            SetWindowPos(
                hwnd,
                HwndTopmost,
                0,
                0,
                0,
                0,
                SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_FRAMECHANGED | SWP_SHOWWINDOW);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Toast style failed: {ex}");
        }
    }

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW", SetLastError = true)]
    private static extern IntPtr GetWindowLongPtr(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW", SetLastError = true)]
    private static extern IntPtr SetWindowLongPtr(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowPos(
        IntPtr hWnd,
        IntPtr hWndInsertAfter,
        int x,
        int y,
        int cx,
        int cy,
        uint uFlags);

    private readonly record struct PendingToast(string ProcessName, TimeSpan Limit, TimeSpan Used);
}
