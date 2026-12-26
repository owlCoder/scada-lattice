using System.Text;
using System.Text.Json.Nodes;
using ScadaLattice.Application.Tags.Telemetry;
using ScadaLattice.Domain.Tags;
using ScadaLattice.Infrastructure.TagRegistry.InMemory;
using ScadaLattice.TagTests.Support;

namespace ScadaLattice.TagTests.Telemetry;

/// <summary>Intake over an in-memory registry, with a clock that always shows <see cref="Now"/>.</summary>
internal sealed class TelemetryIntakeFixture
{
    /// <summary>Differs from the receivedAt of the example message, so a copied time would be noticed.</summary>
    public static readonly DateTimeOffset Now = new(2026, 12, 26, 9, 30, 0, TimeSpan.Zero);

    private TelemetryIntakeFixture(InMemoryTagRegistry registry)
    {
        Registry = registry;
        Intake = new TelemetryIntake(registry, new FixedTime());
    }

    public InMemoryTagRegistry Registry { get; }

    public TelemetryIntake Intake { get; }

    public static async Task<TelemetryIntakeFixture> WithAsync(params TagDefinition[] tags)
    {
        var registry = new InMemoryTagRegistry(new InMemoryTagStore());
        await registry.AddAsync(tags);
        return new TelemetryIntakeFixture(registry);
    }

    /// <summary>The message of specification 7.1 for the level tag of instance A, with changes applied to it.</summary>
    public static JsonObject Message(Action<JsonObject>? change = null)
    {
        var message = new JsonObject
        {
            ["schemaVersion"] = "1.0",
            ["projectId"] = TagExamples.ProjectId.ToString("D"),
            ["instanceId"] = TagExamples.InstanceA.ToString("D"),
            ["tagId"] = TagExamples.LevelKey,
            ["value"] = 52.5,
            ["unit"] = "%",
            ["quality"] = "GOOD",
            ["sequence"] = 302,
            ["simulatedAtSeconds"] = 302.0,
            ["receivedAt"] = "2026-10-08T12:00:00Z"
        };
        change?.Invoke(message);
        return message;
    }

    /// <summary>The message with one field replaced by raw JSON.</summary>
    public static JsonObject With(string field, string json) =>
        Message(message => message[field] = JsonNode.Parse(json));

    public Task<TelemetryIntakeResult> SendAsync(JsonObject message) => SendAsync(message.ToJsonString());

    public Task<TelemetryIntakeResult> SendAsync(string json) => Intake.AcceptMessageAsync(Encoding.UTF8.GetBytes(json));

    private sealed class FixedTime : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now;
    }
}
