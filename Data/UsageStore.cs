using System.Globalization;
using Microsoft.Maui.Storage;
using SQLite;

namespace AppTimeTracker_Chronos_.Data;

public sealed class UsageStore : IUsageStore
{
    private const string DatabaseFileName = "chronos.db3";

    private readonly Lazy<Task<SQLiteAsyncConnection>> _connection;
    private readonly SemaphoreSlim _writeLock = new(1, 1);

    public UsageStore()
    {
        _connection = new Lazy<Task<SQLiteAsyncConnection>>(OpenAsync);
    }

    private static async Task<SQLiteAsyncConnection> OpenAsync()
    {
        var databasePath = Path.Combine(FileSystem.AppDataDirectory, DatabaseFileName);
        Directory.CreateDirectory(Path.GetDirectoryName(databasePath)!);

        var connection = new SQLiteAsyncConnection(
            databasePath,
            SQLiteOpenFlags.ReadWrite | SQLiteOpenFlags.Create);

        await connection.ExecuteScalarAsync<string>("PRAGMA journal_mode=WAL;");
        await connection.ExecuteScalarAsync<int>("PRAGMA busy_timeout=5000;");
        await connection.CreateTableAsync<UsageBucket>();
        await connection.CreateTableAsync<AppLimit>();
        return connection;
    }

    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await _connection.Value.ConfigureAwait(false);
    }

    public async Task AddAsync(IReadOnlyList<UsageDelta> deltas, CancellationToken cancellationToken = default)
    {
        if (deltas.Count == 0)
        {
            return;
        }

        var connection = await _connection.Value.ConfigureAwait(false);
        await _writeLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await connection.RunInTransactionAsync(db =>
            {
                foreach (var delta in deltas)
                {
                    db.Execute(
                        """
                        INSERT INTO usage_bucket (LocalDate, ProcessName, Hour, Milliseconds)
                        VALUES (?, ?, ?, ?)
                        ON CONFLICT(LocalDate, ProcessName, Hour)
                        DO UPDATE SET Milliseconds = Milliseconds + excluded.Milliseconds;
                        """,
                        delta.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                        delta.ProcessName,
                        delta.Hour,
                        delta.Milliseconds);
                }
            }).ConfigureAwait(false);
        }
        finally
        {
            _writeLock.Release();
        }
    }

    public async Task<IReadOnlyList<AppUsage>> GetDayAsync(DateOnly date, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var connection = await _connection.Value.ConfigureAwait(false);
        var rows = await connection.QueryAsync<AppUsage>(
            """
            SELECT ProcessName, SUM(Milliseconds) AS Milliseconds
            FROM usage_bucket
            WHERE LocalDate = ?
            GROUP BY ProcessName
            ORDER BY Milliseconds DESC;
            """,
            date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)).ConfigureAwait(false);

        return rows;
    }

    public async Task<IReadOnlyList<AppUsage>> GetRangeAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var connection = await _connection.Value.ConfigureAwait(false);
        var rows = await connection.QueryAsync<AppUsage>(
            """
            SELECT ProcessName, SUM(Milliseconds) AS Milliseconds
            FROM usage_bucket
            WHERE LocalDate BETWEEN ? AND ?
            GROUP BY ProcessName
            ORDER BY Milliseconds DESC;
            """,
            from.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            to.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)).ConfigureAwait(false);

        return rows;
    }

    public async Task<IReadOnlyList<DailyUsage>> GetDailyTotalsAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var connection = await _connection.Value.ConfigureAwait(false);
        var rows = await connection.QueryAsync<DailyUsage>(
            """
            SELECT LocalDate, SUM(Milliseconds) AS Milliseconds
            FROM usage_bucket
            WHERE LocalDate BETWEEN ? AND ?
            GROUP BY LocalDate
            ORDER BY LocalDate;
            """,
            from.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            to.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)).ConfigureAwait(false);

        return rows;
    }

    public async Task<IReadOnlyList<HourlyUsage>> GetHourlyAsync(DateOnly date, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var connection = await _connection.Value.ConfigureAwait(false);
        var rows = await connection.QueryAsync<HourlyUsage>(
            """
            SELECT Hour, SUM(Milliseconds) AS Milliseconds
            FROM usage_bucket
            WHERE LocalDate = ?
            GROUP BY Hour
            ORDER BY Hour;
            """,
            date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)).ConfigureAwait(false);

        return rows;
    }

    public async Task<IReadOnlyList<DailyUsage>> GetDailyTotalsForProcessAsync(
        string processName,
        DateOnly from,
        DateOnly to,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var connection = await _connection.Value.ConfigureAwait(false);
        var rows = await connection.QueryAsync<DailyUsage>(
            """
            SELECT LocalDate, SUM(Milliseconds) AS Milliseconds
            FROM usage_bucket
            WHERE ProcessName = ? AND LocalDate BETWEEN ? AND ?
            GROUP BY LocalDate
            ORDER BY LocalDate;
            """,
            processName,
            from.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            to.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)).ConfigureAwait(false);

        return rows;
    }

    public async Task<IReadOnlyList<AppLimit>> GetLimitsAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var connection = await _connection.Value.ConfigureAwait(false);
        return await connection.Table<AppLimit>().ToListAsync().ConfigureAwait(false);
    }

    public async Task SetLimitAsync(string processName, int dailyMinutes, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(processName))
        {
            return;
        }

        var connection = await _connection.Value.ConfigureAwait(false);
        await _writeLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            // Ищем без учёта регистра, иначе chrome/Chrome заведут две строки.
            var existing = await connection.QueryAsync<AppLimit>(
                "SELECT * FROM app_limit WHERE ProcessName = ? COLLATE NOCASE LIMIT 1;",
                processName).ConfigureAwait(false);

            if (dailyMinutes <= 0)
            {
                if (existing.Count > 0)
                {
                    await connection.ExecuteAsync(
                        "DELETE FROM app_limit WHERE ProcessName = ?;",
                        existing[0].ProcessName).ConfigureAwait(false);
                }

                return;
            }

            var storedName = existing.Count > 0 ? existing[0].ProcessName : processName;

            // Смена лимита сбрасывает отметку об уведомлении: о новом лимите нужно сообщить заново.
            await connection.ExecuteAsync(
                """
                INSERT INTO app_limit (ProcessName, DailyMinutes, LastNotifiedDate)
                VALUES (?, ?, '')
                ON CONFLICT(ProcessName) DO UPDATE SET
                    DailyMinutes = excluded.DailyMinutes,
                    LastNotifiedDate = '';
                """,
                storedName,
                dailyMinutes).ConfigureAwait(false);
        }
        finally
        {
            _writeLock.Release();
        }
    }

    public async Task MarkLimitNotifiedAsync(string processName, DateOnly date, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var connection = await _connection.Value.ConfigureAwait(false);
        await _writeLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await connection.ExecuteAsync(
                "UPDATE app_limit SET LastNotifiedDate = ? WHERE ProcessName = ?;",
                date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                processName).ConfigureAwait(false);
        }
        finally
        {
            _writeLock.Release();
        }
    }
}
