namespace EquipmentBorrowing.Tests.Fixtures;

/// <summary>
/// Deterministic clock fixing the local calendar date D = 2026-11-10 for repeatable Lab 6 testing.
/// </summary>
public sealed class FixedTimeProvider : TimeProvider
{
    private readonly DateTimeOffset _fixedUtcNow;
    private readonly TimeZoneInfo _localTimeZone;

    public FixedTimeProvider(DateOnly fixedLocalDate)
    {
        _localTimeZone = TimeZoneInfo.Utc;
        _fixedUtcNow = new DateTimeOffset(fixedLocalDate.Year, fixedLocalDate.Month, fixedLocalDate.Day, 9, 0, 0, TimeSpan.Zero);
    }

    public override TimeZoneInfo LocalTimeZone => _localTimeZone;

    public override DateTimeOffset GetUtcNow() => _fixedUtcNow;
}
