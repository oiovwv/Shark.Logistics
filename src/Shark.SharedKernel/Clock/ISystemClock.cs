namespace Shark.SharedKernel.Clock;

/// <summary>All persisted times are UTC; APIs use ISO 8601 and the frontend renders in warehouse timezone.</summary>
public interface ISystemClock
{
    DateTime UtcNow { get; }
}

public sealed class SystemClock : ISystemClock
{
    public DateTime UtcNow => DateTime.UtcNow;
}
