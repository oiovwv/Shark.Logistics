namespace Shark.SharedKernel.Ids;

public interface IIdGenerator
{
    long NewId();
}

/// <summary>
/// Thread-safe snowflake id generator (docs 2.4: bigint primary keys).
/// One generator per process; workerId must be unique per deployment instance.
/// </summary>
public sealed class SnowflakeIdGenerator : IIdGenerator
{
    private const long Epoch = 1735689600000L; // 2025-01-01T00:00:00Z
    private const int WorkerIdBits = 5;
    private const int DataCenterIdBits = 5;
    private const int SequenceBits = 12;
    private const long MaxWorkerId = -1L ^ (-1L << WorkerIdBits);
    private const long MaxDataCenterId = -1L ^ (-1L << DataCenterIdBits);
    private const long SequenceMask = -1L ^ (-1L << SequenceBits);
    private const int WorkerIdShift = SequenceBits;
    private const int DataCenterIdShift = SequenceBits + WorkerIdBits;
    private const int TimestampShift = SequenceBits + WorkerIdBits + DataCenterIdBits;

    private readonly object _gate = new();
    private readonly long _workerId;
    private readonly long _dataCenterId;
    private readonly Func<DateTimeOffset> _clock;
    private long _lastTimestamp = -1L;
    private long _sequence;

    public static SnowflakeIdGenerator Default { get; } = new(1, 1);

    public SnowflakeIdGenerator(int workerId, int dataCenterId = 1, Func<DateTimeOffset>? clock = null)
    {
        if (workerId < 0 || workerId > MaxWorkerId)
        {
            throw new ArgumentOutOfRangeException(nameof(workerId));
        }

        if (dataCenterId < 0 || dataCenterId > MaxDataCenterId)
        {
            throw new ArgumentOutOfRangeException(nameof(dataCenterId));
        }

        _workerId = workerId;
        _dataCenterId = dataCenterId;
        _clock = clock ?? (() => DateTimeOffset.UtcNow);
    }

    public long NewId()
    {
        lock (_gate)
        {
            var timestamp = _clock().ToUnixTimeMilliseconds() - Epoch;
            if (timestamp < 0)
            {
                throw new InvalidOperationException("System clock is before the snowflake epoch.");
            }

            if (timestamp == _lastTimestamp)
            {
                _sequence = (_sequence + 1) & SequenceMask;
                if (_sequence == 0)
                {
                    timestamp = WaitNextMillis(_lastTimestamp);
                }
            }
            else
            {
                _sequence = 0;
            }

            if (timestamp < _lastTimestamp)
            {
                throw new InvalidOperationException("Clock moved backwards; refuse to issue duplicate ids.");
            }

            _lastTimestamp = timestamp;
            return (timestamp << TimestampShift)
                   | (_dataCenterId << DataCenterIdShift)
                   | (_workerId << WorkerIdShift)
                   | _sequence;
        }
    }

    private long WaitNextMillis(long last)
    {
        var timestamp = _clock().ToUnixTimeMilliseconds() - Epoch;
        while (timestamp <= last)
        {
            timestamp = _clock().ToUnixTimeMilliseconds() - Epoch;
        }

        return timestamp;
    }
}
