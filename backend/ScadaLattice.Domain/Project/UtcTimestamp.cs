namespace ScadaLattice.Domain.Project;

internal static class UtcTimestamp
{
    public static DateTimeOffset Require(DateTimeOffset value, string paramName)
    {
        if (value.Offset != TimeSpan.Zero)
        {
            throw new InvalidProjectStateException($"{paramName} must be a UTC timestamp (offset +00:00).");
        }

        return value;
    }
}
