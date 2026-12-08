using ScadaLattice.Domain.Simulators;
using ScadaLattice.Simulators.Sdk;

namespace ScadaLattice.Application.Simulators;

/// <summary>
/// The parameter rules of an instance, shared by registration and by project import, so both accept exactly
/// the same values.
/// </summary>
internal static class InstanceParameterRules
{
    /// <summary>
    /// Returns the parameters when the simulator accepts them. Otherwise throws an
    /// <see cref="InvalidInstanceException"/> that names the field, for example <c>parameters.capacityM3</c>.
    /// </summary>
    public static IReadOnlyDictionary<string, double> Require(
        ISimulatorModelFactory factory,
        IReadOnlyDictionary<string, double>? given)
    {
        ArgumentNullException.ThrowIfNull(factory);

        var declared = factory.Manifest.Parameters;
        given ??= new Dictionary<string, double>();

        foreach (var key in declared.Keys)
        {
            if (!given.ContainsKey(key))
            {
                throw new InvalidInstanceException($"parameters.{key}", "The parameter is required.");
            }
        }

        foreach (var (key, value) in given)
        {
            if (!declared.ContainsKey(key))
            {
                throw new InvalidInstanceException("parameters", "A parameter is not declared by the simulator.");
            }

            if (!double.IsFinite(value))
            {
                throw new InvalidInstanceException($"parameters.{key}", "The parameter must be a finite number.");
            }
        }

        // The model itself knows which values make sense, so let it try. The trial model is discarded.
        try
        {
            factory.Create(given);
        }
        catch (ArgumentException exception)
        {
            var field = exception.ParamName is not null && declared.ContainsKey(exception.ParamName)
                ? $"parameters.{exception.ParamName}"
                : "parameters";
            throw new InvalidInstanceException(field, "The simulator does not accept this parameter value.");
        }

        return given;
    }
}