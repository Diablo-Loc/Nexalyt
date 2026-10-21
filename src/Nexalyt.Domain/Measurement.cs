namespace Nexalyt.Domain;

public sealed record Measurement
{
    public Measurement(
        string metricId,
        double? value,
        string unit,
        DateTimeOffset timestampUtc,
        string source,
        MeasurementQuality quality,
        string? reason = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(metricId);
        ArgumentException.ThrowIfNullOrWhiteSpace(unit);
        ArgumentException.ThrowIfNullOrWhiteSpace(source);

        if (!Enum.IsDefined(quality))
        {
            throw new ArgumentOutOfRangeException(nameof(quality));
        }

        if (value is { } number && !double.IsFinite(number))
        {
            throw new ArgumentOutOfRangeException(nameof(value), "Values must be finite.");
        }

        bool hasValue = quality is MeasurementQuality.Measured or MeasurementQuality.Synthetic;
        if (hasValue != value.HasValue)
        {
            throw new ArgumentException("Only measured or synthetic observations have a current value.", nameof(value));
        }

        if (!hasValue && string.IsNullOrWhiteSpace(reason))
        {
            throw new ArgumentException("Unavailable, stale and invalid observations require a reason.", nameof(reason));
        }

        MetricId = metricId;
        Value = value;
        Unit = unit;
        TimestampUtc = timestampUtc.ToUniversalTime();
        Source = source;
        Quality = quality;
        Reason = reason;
    }

    public string MetricId { get; }

    public double? Value { get; }

    public string Unit { get; }

    public DateTimeOffset TimestampUtc { get; }

    public string Source { get; }

    public MeasurementQuality Quality { get; }

    public string? Reason { get; }
}
