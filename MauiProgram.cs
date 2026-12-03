using AppTimeTracker_Chronos_.Data;
using AppTimeTracker_Chronos_.Service;
using Microsoft.Extensions.Logging;

namespace AppTimeTracker_Chronos_
{
    public static class MauiProgram
    {
        public static MauiApp CreateMauiApp()
        {
            var builder = MauiApp.CreateBuilder();
            builder
                .UseMauiApp<App>()
                .ConfigureFonts(fonts =>
                {
                    fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular");
                    fonts.AddFont("OpenSans-Semibold.ttf", "OpenSansSemibold");
                });
#if WINDOWS
builder.Services.AddSingleton<IAppMonitor, WindowsAppMonitor>();
builder.Services.AddSingleton<INotificationService, WindowsNotificationService>();
#elif MACCATALYST
builder.Services.AddSingleton<IAppMonitor, MacAppMonitor>();
builder.Services.AddSingleton<INotificationService, MacNotificationService>();
#endif

            builder.Services.AddSingleton<IUsageStore, UsageStore>();
            builder.Services.AddSingleton<ScreenTimeService>();
            builder.Services.AddSingleton<LimitService>();
            builder.Services.AddSingleton<MainPage>();
            builder.Services.AddSingleton<HistoryPage>();
            builder.Services.AddTransient<AppDetailPage>();

#if DEBUG
            builder.Logging.AddDebug();
#endif

            return builder.Build();
        }
    }
}
