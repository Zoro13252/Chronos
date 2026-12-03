using System.Diagnostics;

namespace AppTimeTracker_Chronos_.Service;

/// <summary>Заглушка: на MacCatalyst уведомления о лимитах пока не реализованы.</summary>
internal sealed class MacNotificationService : INotificationService
{
    public Task ShowLimitReachedAsync(string processName, TimeSpan limit, TimeSpan used)
    {
        Debug.WriteLine($"Лимит: {processName} — {used} из {limit}");
        return Task.CompletedTask;
    }
}
