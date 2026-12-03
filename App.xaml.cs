using System.Diagnostics;
using AppTimeTracker_Chronos_.Service;

namespace AppTimeTracker_Chronos_
{
    public partial class App : Application
    {
        private readonly ScreenTimeService _timeService;
        private readonly LimitService _limitService;

        public App(ScreenTimeService timeService, LimitService limitService)
        {
            InitializeComponent();
            _timeService = timeService;
            _limitService = limitService;
        }

        protected override Window CreateWindow(IActivationState? activationState)
        {
            var window = new Window(new AppShell());
            window.Created += OnWindowCreated;
            window.Destroying += OnWindowDestroying;
            return window;
        }

        private async void OnWindowCreated(object? sender, EventArgs e)
        {
            try
            {
                await _timeService.StartAsync();
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Failed to start screen time tracking: {ex}");
            }

            try
            {
                await _limitService.StartAsync();
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Failed to start limit tracking: {ex}");
            }
        }

        private void OnWindowDestroying(object? sender, EventArgs e)
        {
            try
            {
                _limitService.StopAsync().Wait(TimeSpan.FromSeconds(1));
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Failed to stop limit tracking: {ex}");
            }

            try
            {
                _timeService.StopAsync().Wait(TimeSpan.FromSeconds(2));
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Failed to stop screen time tracking: {ex}");
            }
        }
    }
}
