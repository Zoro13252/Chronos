using SQLite;

namespace AppTimeTracker_Chronos_.Data;

[Table("usage_bucket")]
public sealed class UsageBucket
{
    [PrimaryKey, AutoIncrement]
    public int Id { get; set; }

    [Indexed("ux_bucket", 1, Unique = true)]
    public string LocalDate { get; set; } = "";

    [Indexed("ux_bucket", 2, Unique = true)]
    public string ProcessName { get; set; } = "";

    [Indexed("ux_bucket", 3, Unique = true)]
    public int Hour { get; set; }

    public long Milliseconds { get; set; }
}
