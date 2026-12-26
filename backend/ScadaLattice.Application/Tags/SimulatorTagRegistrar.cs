using ScadaLattice.Domain.Tags;
using ScadaLattice.Simulators.Sdk;

namespace ScadaLattice.Application.Tags;

/// <summary>
/// Turns the tags a simulator manifest declares (<see cref="TagDescriptor"/>, SC-02 SDK) into tag definitions of one
/// instance and stores them. Source kind is <see cref="TagSourceKind.Simulator"/>, source id is the instance id, and the
/// key is the manifest tag id (the SDK calls it <c>TagId</c>; in the tag model it is <see cref="TagDefinition.Key"/>).
/// </summary>
/// <remarks>
/// A manifest that breaks a tag rule fails with <see cref="InvalidTagDefinitionException"/> whose
/// <see cref="InvalidTagDefinitionException.Field"/> points at the manifest, for example <c>tags[1].unit</c>.
/// Such an error is a defect of the simulator definition, not of the registration request.
/// </remarks>
public sealed class SimulatorTagRegistrar
{
    // 2^63 as a double: the first whole number a long cannot hold.
    private const double LongLimit = 9_223_372_036_854_775_808.0;

    // Lets the tag model check a manifest before any project or instance exists.
    private static readonly Guid ValidationProjectId = new("00000000-0000-0000-0000-000000000001");
    private static readonly Guid ValidationInstanceId = new("00000000-0000-0000-0000-000000000002");

    private readonly ITagRegistry _registry;

    public SimulatorTagRegistrar(ITagRegistry registry)
    {
        _registry = registry ?? throw new ArgumentNullException(nameof(registry));
    }

    /// <summary>
    /// Checks the tags of a manifest against the tag model without storing anything, for example when the simulator
    /// catalog is built at startup.
    /// </summary>
    public static void Validate(IReadOnlyList<TagDescriptor> tags) =>
        ToDefinitions(ValidationProjectId, ValidationInstanceId, tags);

    /// <summary>
    /// Builds one definition per manifest tag, in manifest order, each with a new tag id.
    /// </summary>
    public static IReadOnlyList<TagDefinition> ToDefinitions(Guid projectId, Guid instanceId, IReadOnlyList<TagDescriptor> tags)
    {
        ArgumentNullException.ThrowIfNull(tags);

        var definitions = new List<TagDefinition>(tags.Count);
        var keys = new HashSet<string>(StringComparer.Ordinal);
        for (var index = 0; index < tags.Count; index++)
        {
            var path = $"tags[{index}]";
            var tag = tags[index] ?? throw new InvalidTagDefinitionException(path, "A tag is required.");
            var definition = ToDefinition(projectId, instanceId, tag, path);
            if (!keys.Add(definition.Key))
            {
                throw new InvalidTagDefinitionException($"{path}.id", "Another tag in the manifest has the same id.");
            }

            definitions.Add(definition);
        }

        return definitions.AsReadOnly();
    }

    /// <summary>
    /// Stores the manifest tags of a new instance with one <see cref="ITagRegistry.AddAsync"/>: all or nothing.
    /// Runs in the caller's unit of work and does not start its own.
    /// </summary>
    public Task RegisterAsync(
        Guid projectId,
        Guid instanceId,
        IReadOnlyList<TagDescriptor> tags,
        CancellationToken cancellationToken = default) =>
        _registry.AddAsync(ToDefinitions(projectId, instanceId, tags), cancellationToken);

    private static TagDefinition ToDefinition(Guid projectId, Guid instanceId, TagDescriptor tag, string path)
    {
        var dataType = tag.Type switch
        {
            SimulatorValueType.Float => TagDataType.Float,
            SimulatorValueType.Integer => TagDataType.Integer,
            SimulatorValueType.Boolean => TagDataType.Boolean,
            _ => throw new InvalidTagDefinitionException($"{path}.type", "Unknown tag type.")
        };

        var access = tag.Access switch
        {
            SimulatorTagAccess.Read => TagAccess.Read,
            SimulatorTagAccess.ReadWrite => TagAccess.ReadWrite,
            _ => throw new InvalidTagDefinitionException($"{path}.access", "Unknown tag access.")
        };

        var min = ToBound(dataType, tag.Min, $"{path}.min");
        var max = ToBound(dataType, tag.Max, $"{path}.max");

        try
        {
            return TagDefinition.Create(
                Guid.NewGuid(), projectId, TagSourceKind.Simulator, instanceId, tag.Id, dataType, access, tag.Unit, min, max);
        }
        catch (InvalidTagKeyException exception)
        {
            throw new InvalidTagDefinitionException($"{path}.id", exception.Message);
        }
        catch (InvalidTagDefinitionException exception) when (exception.Field is "unit" or "min" or "max")
        {
            throw new InvalidTagDefinitionException($"{path}.{exception.Field}", exception.Message);
        }
    }

    /// <summary>
    /// A manifest bound is a double. An integer tag needs a whole number a long can hold, converted without loss.
    /// A boolean bound is passed on as a float so that the tag model rejects it with its own rule.
    /// </summary>
    private static TagValue? ToBound(TagDataType dataType, double? bound, string field)
    {
        if (bound is null)
        {
            return null;
        }

        var value = bound.Value;
        if (!double.IsFinite(value))
        {
            throw new InvalidTagDefinitionException(field, "A tag range bound must be a finite number.");
        }

        if (dataType != TagDataType.Integer)
        {
            return TagValue.Float(value);
        }

        if (Math.Floor(value) != value || value < -LongLimit || value >= LongLimit)
        {
            throw new InvalidTagDefinitionException(
                field, "A range bound of an integer tag must be a whole number within the 64-bit integer range.");
        }

        return TagValue.Integer((long)value);
    }
}
