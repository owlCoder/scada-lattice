using System.Text.Json;
using ScadaLattice.Application.Tags.Telemetry;
using ScadaLattice.TagTests.Support;
using static ScadaLattice.TagTests.Telemetry.TelemetryIntakeFixture;

namespace ScadaLattice.TagTests.Telemetry;

/// <summary>Keeps contracts/telemetry/telemetry-message.schema.json and its example in step with the code.</summary>
public sealed class TelemetryMessageContractTests
{
    private static readonly string Directory = Path.Combine(FindRepositoryRoot(), "contracts", "telemetry");

    [Fact]
    public async Task The_valid_example_is_accepted()
    {
        var intake = await WithAsync(TagExamples.Level());

        var result = await intake.Intake.AcceptMessageAsync(
            await File.ReadAllBytesAsync(Path.Combine(Directory, "examples", "telemetry-message.valid.json")));

        Assert.True(result.IsAccepted, result.Rejection?.Message);
    }

    [Fact]
    public async Task The_schema_requires_exactly_the_fields_the_code_requires()
    {
        using var schema = JsonDocument.Parse(
            await File.ReadAllBytesAsync(Path.Combine(Directory, "telemetry-message.schema.json")));
        var root = schema.RootElement;
        var required = root.GetProperty("required").EnumerateArray().Select(field => field.GetString()!).ToHashSet();
        var fields = root.GetProperty("properties").EnumerateObject().Select(field => field.Name).ToList();
        var intake = await WithAsync(TagExamples.Level());

        Assert.False(root.GetProperty("additionalProperties").GetBoolean());
        Assert.Equal(Message().Select(field => field.Key).Order(), fields.Order());
        foreach (var field in fields)
        {
            var result = await intake.SendAsync(Message(message => message.Remove(field)));
            var missing = result.Rejection is { Code: TelemetryRejectionCodes.MessageInvalid } rejection && rejection.Field == field;
            Assert.True(required.Contains(field) == missing, field);
        }
    }

    private static string FindRepositoryRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "contracts", "telemetry", "telemetry-message.schema.json")))
            {
                return directory.FullName;
            }
        }

        throw new InvalidOperationException("The repository root was not found.");
    }
}
