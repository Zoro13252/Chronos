namespace AppTimeTracker_Chronos_.Data;

public sealed record UsageDelta(DateOnly Date, int Hour, string ProcessName, long Milliseconds);
