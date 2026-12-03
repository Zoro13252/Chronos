namespace AppTimeTracker_Chronos_.Service;

/// <summary>Показ уведомлений пользователю. Реализация зависит от платформы.</summary>
public interface INotificationService
{
    Task ShowLimitReachedAsync(string processName, TimeSpan limit, TimeSpan used);
}
