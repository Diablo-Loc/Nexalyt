namespace Nexalyt.Domain;

public enum CalculationStatus
{
    Valid,
    Unavailable,
    Invalid,
}

// A calculation result is not a live observation. A future adapter must attach
// provenance, timestamps, session/device scope and measurement quality separately.
public sealed record MetricCalculation
{
    private MetricCalculation(CalculationStatus status, double? value, string? reasonCode)
    {
        Status = status;
        Value = value;
        ReasonCode = reasonCode;
    }

    public CalculationStatus Status { get; }

    public double? Value { get; }

    public string? ReasonCode { get; }

    public static MetricCalculation Valid(double value)
    {
        if (!double.IsFinite(value))
        {
            throw new ArgumentOutOfRangeException(nameof(value));
        }

        return new(CalculationStatus.Valid, value, null);
    }

    public static MetricCalculation Unavailable(string reasonCode)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reasonCode);
        return new(CalculationStatus.Unavailable, null, reasonCode);
    }

    public static MetricCalculation Invalid(string reasonCode)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reasonCode);
        return new(CalculationStatus.Invalid, null, reasonCode);
    }
}
