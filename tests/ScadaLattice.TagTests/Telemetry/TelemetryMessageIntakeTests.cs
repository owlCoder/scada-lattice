using System.Text;
using System.Text.Json.Nodes;
using ScadaLattice.Application.Tags.Telemetry;
using ScadaLattice.Domain.Tags;
using ScadaLattice.TagTests.Support;
using static ScadaLattice.TagTests.Telemetry.TelemetryIntakeFixture;

namespace ScadaLattice.TagTests.Telemetry;

public sealed class TelemetryMessageIntakeTests
{
    private static readonly TagDefinition Level = TagExamples.Level();

    [Fact]
    public async Task The_specification_message_becomes_a_reading_of_the_tag_with_the_platform_receive_time()
    {
        var intake = await WithAsync(Level);

        var result = await intake.SendAsync(Message());

        Assert.True(result.IsAccepted);
        Assert.Null(result.Rejection);
        Assert.False(result.OutOfRange);
        Assert.Equal(TagExamples.Reading(Level, TagValue.Float(52.5), TagQuality.Good, 302, 302.0, Now), result.Reading);
    }

    [Theory]
    [InlineData("\"not a time\"")]
    [InlineData("null")]
    [InlineData("\"2099-01-01T00:00:00Z\"")]
    public async Task The_receive_time_in_the_message_is_ignored(string receivedAt)
    {
        var intake = await WithAsync(Level);

        var result = await intake.SendAsync(With("receivedAt", receivedAt));

        Assert.Equal(Now, result.Reading!.ReceivedAt);
    }

    [Fact]
    public async Task Fields_that_are_optional_may_be_left_out()
    {
        var pump = TagExamples.PumpEnabled();
        var intake = await WithAsync(pump);

        var result = await intake.SendAsync(Message(message =>
        {
            message["tagId"] = pump.Key;
            message["value"] = true;
            message.Remove("unit");
            message.Remove("receivedAt");
        }));

        Assert.Equal(TagValue.Boolean(true), result.Reading!.Value);
    }

    [Fact]
    public async Task The_same_key_in_two_instances_leads_to_two_tags()
    {
        var other = TagExamples.Level(sourceId: TagExamples.InstanceB);
        var intake = await WithAsync(Level, other);

        var first = await intake.SendAsync(Message());
        var second = await intake.SendAsync(Message(m => m["instanceId"] = TagExamples.InstanceB.ToString("D")));

        Assert.Equal(Level.Id, first.Reading!.TagId);
        Assert.Equal(other.Id, second.Reading!.TagId);
    }

    [Fact]
    public async Task An_unknown_tag_a_foreign_project_and_a_foreign_instance_give_the_same_answer()
    {
        var intake = await WithAsync(Level);

        var results = new[]
        {
            await intake.SendAsync(Message(m => m["tagId"] = "pressure")),
            await intake.SendAsync(Message(m => m["tagId"] = "Level")),
            await intake.SendAsync(Message(m => m["projectId"] = TagExamples.OtherProjectId.ToString("D"))),
            await intake.SendAsync(Message(m => m["instanceId"] = TagExamples.InstanceB.ToString("D")))
        };

        Assert.All(results, result => AssertRejected(result, "TAG_NOT_FOUND", "tagId"));
        Assert.Single(results.Select(result => result.Rejection!.Message).Distinct());
    }

    [Fact]
    public async Task The_uuid_of_the_tag_is_not_its_text_key()
    {
        var level = TagExamples.Level(id: Guid.Parse("11111111-0000-4000-8000-000000000001"));
        var intake = await WithAsync(level);

        AssertRejected(await intake.SendAsync(Message(m => m["tagId"] = level.Id.ToString("D"))), "TAG_KEY_INVALID", "tagId");
    }

    [Theory]
    [InlineData(TagDataType.Float, "52", true)]
    [InlineData(TagDataType.Float, "-1.5e2", true)]
    [InlineData(TagDataType.Float, "1e999", false)]
    [InlineData(TagDataType.Float, "\"52.5\"", false)]
    [InlineData(TagDataType.Float, "true", false)]
    [InlineData(TagDataType.Integer, "9223372036854775807", true)]
    [InlineData(TagDataType.Integer, "9223372036854775808", false)]
    [InlineData(TagDataType.Integer, "3.5", false)]
    [InlineData(TagDataType.Integer, "3.0", false)]
    [InlineData(TagDataType.Integer, "false", false)]
    [InlineData(TagDataType.Boolean, "false", true)]
    [InlineData(TagDataType.Boolean, "0", false)]
    [InlineData(TagDataType.Boolean, "\"true\"", false)]
    [InlineData(TagDataType.Boolean, "{}", false)]
    public async Task The_value_must_have_the_type_of_the_tag(TagDataType type, string value, bool accepted)
    {
        var intake = await WithAsync(Tag(type));

        var result = await intake.SendAsync(MessageFor("signal", value));

        if (accepted)
        {
            Assert.Equal(type, result.Reading!.Value!.DataType);
        }
        else
        {
            AssertRejected(result, "TAG_VALUE_TYPE_MISMATCH", "value");
        }
    }

    [Fact]
    public async Task A_large_integer_keeps_every_digit()
    {
        var intake = await WithAsync(Tag(TagDataType.Integer));

        // 2^53 + 1 is the first whole number a double cannot hold.
        var result = await intake.SendAsync(MessageFor("signal", "9007199254740993"));

        Assert.Equal(TagValue.Integer(9007199254740993), result.Reading!.Value);
    }

    [Theory]
    [InlineData("\"%\"", true)]
    [InlineData("\" % \"", true)]
    [InlineData("\"m3\"", false)]
    [InlineData("\"\"", false)]
    [InlineData("null", false)]
    public async Task The_unit_must_be_the_unit_of_the_tag(string unit, bool accepted)
    {
        var intake = await WithAsync(Level);

        var result = await intake.SendAsync(With("unit", unit));

        Assert.Equal(accepted, result.IsAccepted);
        if (!accepted)
        {
            AssertRejected(result, "TELEMETRY_UNIT_MISMATCH", "unit");
        }
    }

    [Fact]
    public async Task A_tag_without_a_unit_takes_no_unit()
    {
        var intake = await WithAsync(Tag(TagDataType.Float));
        var message = MessageFor("signal", "1");
        message["unit"] = "%";

        AssertRejected(await intake.SendAsync(message), "TELEMETRY_UNIT_MISMATCH", "unit");
    }

    [Theory]
    [InlineData(0, "GOOD", TagQuality.Good, false)]
    [InlineData(100, "GOOD", TagQuality.Good, false)]
    [InlineData(50, "UNCERTAIN", TagQuality.Uncertain, false)]
    [InlineData(100.01, "GOOD", TagQuality.Bad, true)]
    [InlineData(-0.01, "UNCERTAIN", TagQuality.Bad, true)]
    [InlineData(250, "BAD", TagQuality.Bad, true)]
    [InlineData(50, "BAD", TagQuality.Bad, false)]
    public async Task A_value_outside_the_range_is_kept_as_bad(double value, string sent, TagQuality expected, bool outOfRange)
    {
        var intake = await WithAsync(Level);

        var result = await intake.SendAsync(Message(message =>
        {
            message["value"] = value;
            message["quality"] = sent;
        }));

        Assert.Equal(expected, result.Reading!.Quality);
        Assert.Equal(TagValue.Float(value), result.Reading.Value);
        Assert.Equal(outOfRange, result.OutOfRange);
    }

    [Fact]
    public async Task Only_a_bad_reading_may_have_no_value()
    {
        var intake = await WithAsync(Level);

        var bad = await intake.SendAsync(Message(m => { m["value"] = null; m["quality"] = "BAD"; }));
        var good = await intake.SendAsync(Message(m => m["value"] = null));
        var uncertain = await intake.SendAsync(Message(m => { m["value"] = null; m["quality"] = "UNCERTAIN"; }));

        Assert.Null(bad.Reading!.Value);
        Assert.Equal(TagQuality.Bad, bad.Reading.Quality);
        AssertRejected(good, "TELEMETRY_VALUE_REQUIRED", "value");
        AssertRejected(uncertain, "TELEMETRY_VALUE_REQUIRED", "value");
    }

    [Theory]
    [InlineData("STALE")]
    [InlineData("good")]
    [InlineData("")]
    public async Task A_quality_the_source_may_not_send_is_rejected(string quality)
    {
        var intake = await WithAsync(Level);

        AssertRejected(await intake.SendAsync(Message(m => m["quality"] = quality)), "TELEMETRY_QUALITY_INVALID", "quality");
    }

    [Theory]
    [InlineData("projectId", "\"plant-a\"")]
    [InlineData("projectId", "\"00000000-0000-0000-0000-000000000000\"")]
    [InlineData("instanceId", "\"tank-01\"")]
    [InlineData("instanceId", "\"00000000-0000-0000-0000-000000000000\"")]
    [InlineData("instanceId", "7")]
    [InlineData("tagId", "7")]
    [InlineData("unit", "7")]
    [InlineData("quality", "0")]
    [InlineData("sequence", "-1")]
    [InlineData("sequence", "1.5")]
    [InlineData("sequence", "\"302\"")]
    [InlineData("sequence", "9223372036854775808")]
    [InlineData("simulatedAtSeconds", "-0.5")]
    [InlineData("simulatedAtSeconds", "1e300")]
    [InlineData("simulatedAtSeconds", "1e999")]
    [InlineData("simulatedAtSeconds", "\"302\"")]
    public async Task A_malformed_field_is_named(string field, string json)
    {
        var intake = await WithAsync(Level);

        AssertRejected(await intake.SendAsync(With(field, json)), "TELEMETRY_MESSAGE_INVALID", field);
    }

    [Theory]
    [InlineData("schemaVersion")]
    [InlineData("projectId")]
    [InlineData("instanceId")]
    [InlineData("tagId")]
    [InlineData("value")]
    [InlineData("quality")]
    [InlineData("sequence")]
    [InlineData("simulatedAtSeconds")]
    public async Task A_missing_required_field_is_named(string field)
    {
        var intake = await WithAsync(Level);

        AssertRejected(await intake.SendAsync(Message(m => m.Remove(field))), "TELEMETRY_MESSAGE_INVALID", field);
    }

    [Fact]
    public async Task Another_schema_version_is_reported_before_anything_else()
    {
        var intake = await WithAsync(Level);

        var result = await intake.SendAsync(Message(m => { m["schemaVersion"] = "2.0"; m["extra"] = 1; m.Remove("value"); }));

        AssertRejected(result, "TELEMETRY_SCHEMA_VERSION_UNSUPPORTED", "schemaVersion");
    }

    [Fact]
    public async Task A_repeated_field_is_rejected()
    {
        var intake = await WithAsync(Level);
        var json = Message().ToJsonString().Replace("\"value\":52.5", "\"value\":52.5,\"value\":99", StringComparison.Ordinal);

        AssertRejected(await intake.SendAsync(json), "TELEMETRY_MESSAGE_INVALID", "value");
    }

    [Theory]
    [InlineData("")]
    [InlineData("{")]
    [InlineData("[]")]
    [InlineData("null")]
    [InlineData("{\"schemaVersion\":\"1.0\",\"tagId\":\"\\ud800\"}")]
    [InlineData("{\"\\ud800\":1}")]
    public async Task Something_that_is_not_a_message_is_rejected_and_not_thrown(string json)
    {
        var intake = await WithAsync(Level);

        var result = await intake.SendAsync(json);

        Assert.False(result.IsAccepted);
        Assert.Equal("TELEMETRY_MESSAGE_INVALID", result.Rejection.Code);
        Assert.Equal(Now, result.Rejection.ReceivedAt);
    }

    [Fact]
    public async Task Bytes_that_are_not_utf8_are_rejected_and_not_thrown()
    {
        var intake = await WithAsync(Level);
        var bytes = Encoding.UTF8.GetBytes(Message().ToJsonString());
        bytes[Array.IndexOf(bytes, (byte)'%')] = 0xFF;

        AssertRejected(await intake.Intake.AcceptMessageAsync(bytes), "TELEMETRY_MESSAGE_INVALID", "$");
    }

    [Fact]
    public async Task A_rejection_carries_what_is_needed_to_record_it()
    {
        var intake = await WithAsync(Level);

        var result = await intake.SendAsync(Message(m => m["value"] = "high"));

        Assert.Null(result.Reading);
        var rejection = result.Rejection!;
        Assert.Equal(TagExamples.ProjectId, rejection.ProjectId);
        Assert.Equal(TagExamples.InstanceA, rejection.SourceId);
        Assert.Equal("level", rejection.TagKey);
        Assert.Equal(302, rejection.Sequence);
        Assert.Equal(TimeSpan.FromSeconds(302), rejection.SimulatedAt);
        Assert.Equal(Now, rejection.ReceivedAt);
        Assert.NotEmpty(rejection.Message);
    }

    [Fact]
    public async Task A_malformed_message_still_names_its_source()
    {
        var intake = await WithAsync(Level);

        var rejection = (await intake.SendAsync(Message(m => m.Remove("sequence")))).Rejection!;

        Assert.Equal(TagExamples.InstanceA, rejection.SourceId);
        Assert.Equal("level", rejection.TagKey);
        Assert.Null(rejection.Sequence);
    }

    [Theory]
    [InlineData("tagId")]
    [InlineData("quality")]
    [InlineData("unit")]
    [InlineData("value")]
    [InlineData("sequence")]
    [InlineData("projectId")]
    [InlineData("schemaVersion")]
    [InlineData("unknown\nfield")]
    public async Task A_rejection_never_repeats_submitted_text(string field)
    {
        const string submitted = "secret\nforged log line";
        var intake = await WithAsync(Level);

        var rejection = (await intake.SendAsync(Message(m => m[field] = submitted))).Rejection!;

        Assert.DoesNotContain("secret", rejection.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("\n", rejection.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Intake_does_not_change_the_registry()
    {
        var intake = await WithAsync(Level);

        await intake.SendAsync(Message());
        await intake.SendAsync(Message(m => m["tagId"] = "pressure"));

        Assert.Equal(new[] { Level }, await intake.Registry.ListAsync(TagExamples.ProjectId));
    }

    [Fact]
    public async Task Cancellation_is_not_a_rejection()
    {
        var intake = await WithAsync(Level);
        var bytes = Encoding.UTF8.GetBytes(Message().ToJsonString());

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => intake.Intake.AcceptMessageAsync(bytes, new CancellationToken(canceled: true)));
    }

    private static TagDefinition Tag(TagDataType type) => TagDefinition.Create(
        Guid.NewGuid(), TagExamples.ProjectId, TagSourceKind.Simulator, TagExamples.InstanceA, "signal", type, TagAccess.Read);

    private static JsonObject MessageFor(string key, string value) => Message(message =>
    {
        message["tagId"] = key;
        message["value"] = JsonNode.Parse(value);
        message["unit"] = null;
    });

    private static void AssertRejected(TelemetryIntakeResult result, string code, string field)
    {
        Assert.False(result.IsAccepted);
        Assert.Equal((code, field), (result.Rejection.Code, result.Rejection.Field));
    }
}
