using System.Text.Json.Nodes;
using ScadaLattice.AuditTests.Support;
using ScadaLattice.Domain.Audit;

namespace ScadaLattice.AuditTests.Domain;

public sealed class AuditEventMaskingTests
{
    private const string Jwt = "eyJhbGciOiJIUzI1NiJ9.eyJzdWIiOiJvcGVyYXRvci0xIn0.c2lnbmF0dXJl";

    [Theory]
    [InlineData("password")]
    [InlineData("Password")]
    [InlineData("newPassword")]
    [InlineData("pwd")]
    [InlineData("passwd")]
    [InlineData("passphrase")]
    [InlineData("secret")]
    [InlineData("clientSecret")]
    [InlineData("client_secret")]
    [InlineData("token")]
    [InlineData("accessToken")]
    [InlineData("refresh_token")]
    [InlineData("apiKey")]
    [InlineData("X-Api-Key")]
    [InlineData("Authorization")]
    [InlineData("credentials")]
    [InlineData("privateKey")]
    [InlineData("connectionString")]
    [InlineData("cookie")]
    public void Sensitive_keys_are_masked_and_other_values_are_kept(string key)
    {
        var state = $"{{\"{key}\":\"hunter2\",\"threshold\":85}}";

        var auditEvent = AuditExamples.Create(previousState: state, newState: state);

        var expected = $"{{\"{key}\":\"***\",\"threshold\":85}}";
        AssertSameJson(expected, auditEvent.PreviousState);
        AssertSameJson(expected, auditEvent.NewState);
        Assert.DoesNotContain("hunter2", auditEvent.PreviousState);
        Assert.DoesNotContain("hunter2", auditEvent.NewState);
    }

    [Fact]
    public void Secrets_inside_nested_objects_and_arrays_are_masked()
    {
        var auditEvent = AuditExamples.Create(
            newState: "{\"user\":{\"name\":\"operator-1\",\"password\":\"hunter2\"},"
                + "\"sessions\":[{\"token\":\"abc\"},{\"device\":\"hmi-01\"}]}");

        AssertSameJson(
            "{\"user\":{\"name\":\"operator-1\",\"password\":\"***\"},"
                + "\"sessions\":[{\"token\":\"***\"},{\"device\":\"hmi-01\"}]}",
            auditEvent.NewState);
    }

    [Fact]
    public void A_sensitive_key_masks_its_whole_value_even_when_it_is_an_object()
    {
        var auditEvent = AuditExamples.Create(
            newState: "{\"credentials\":{\"user\":\"operator-1\",\"pass\":\"hunter2\"},\"version\":3}");

        AssertSameJson("{\"credentials\":\"***\",\"version\":3}", auditEvent.NewState);
    }

    [Theory]
    [InlineData("Bearer abc.def.ghi")]
    [InlineData("bearer abc")]
    [InlineData(Jwt)]
    public void Bearer_and_jwt_values_are_masked_under_any_key(string secret)
    {
        var auditEvent = AuditExamples.Create(
            newState: $"{{\"header\":\"{secret}\",\"items\":[\"{secret}\",\"RUNNING\"]}}");

        AssertSameJson("{\"header\":\"***\",\"items\":[\"***\",\"RUNNING\"]}", auditEvent.NewState);
    }

    [Fact]
    public void A_state_that_is_only_a_token_is_masked()
    {
        var auditEvent = AuditExamples.Create(previousState: $"\"{Jwt}\"", newState: "\"Bearer abc\"");

        Assert.Equal("\"***\"", auditEvent.PreviousState);
        Assert.Equal("\"***\"", auditEvent.NewState);
    }

    [Theory]
    [InlineData("{\"threshold\":85}")]
    [InlineData("{ \"threshold\" : 85, \"hysteresis\" : 5 }")]
    [InlineData("\"RUNNING\"")]
    [InlineData("{\"state\":\"ACTIVE_ACK\",\"acknowledgedBy\":\"operator-1\"}")]
    [InlineData("[1,2,3]")]
    [InlineData("{\"password\":null}")]
    [InlineData("null")]
    public void States_without_secrets_are_kept_exactly_as_given(string state)
    {
        var auditEvent = AuditExamples.Create(previousState: state, newState: state);

        Assert.Equal(state, auditEvent.PreviousState);
        Assert.Equal(state, auditEvent.NewState);
    }

    [Fact]
    public void A_state_with_duplicate_keys_is_rejected()
    {
        const string state = "{\"password\":\"***\",\"password\":\"hunter2\"}";

        Assert.Throws<InvalidAuditEventException>(() => AuditExamples.Create(previousState: state));
        Assert.Throws<InvalidAuditEventException>(() => AuditExamples.Create(newState: state));
    }

    private static void AssertSameJson(string expected, string? actual)
    {
        Assert.NotNull(actual);
        Assert.True(
            JsonNode.DeepEquals(JsonNode.Parse(expected), JsonNode.Parse(actual)),
            $"Expected {expected} but was {actual}.");
    }
}
