using SQLite;

namespace AppTimeTracker_Chronos_.Data;

/// <summary>Дневной лимит времени для программы.</summary>
[Table("app_limit")]
public sealed class AppLimit
{
    [PrimaryKey]
    public string ProcessName { get; set; } = "";

    /// <summary>Лимит в минутах; отсутствие строки или 0 — без лимита.</summary>
    public int DailyMinutes { get; set; }

    /// <summary>
    /// Дата последнего уведомления (yyyy-MM-dd), чтобы не повторять его в тот же день,
    /// в том числе после перезапуска приложения.
    /// </summary>
    public string LastNotifiedDate { get; set; } = "";
}
