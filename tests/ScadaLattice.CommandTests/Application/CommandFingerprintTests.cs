using ScadaLattice.Application.Commands;
using ScadaLattice.Domain.Tags;

namespace ScadaLattice.CommandTests.Application;

public class CommandFingerprintTests
{
    private static string Of(string commandId, int version, params (string Name, TagValue Value)[] args) =>
        CommandFingerprint.Compute(commandId, args.ToDictionary(arg => arg.Name, arg => arg.Value), version);

    [Fact]
    public void SameRequest_GivesTheSameFingerprint_WhateverTheArgumentOrder()
    {
        var first = Of("set_flow", 3, ("enabled", TagValue.Boolean(true)), ("flow", TagValue.Float(1.5)));
        var second = Of("set_flow", 3, ("flow", TagValue.Float(1.5)), ("enabled", TagValue.Boolean(true)));

        Assert.Equal(first, second);
        Assert.Equal(64, first.Length);
    }

    [Fact]
    public void AnyChange_GivesAnotherFingerprint()
    {
        var baseline = Of("set_pump", 3, ("enabled", TagValue.Boolean(true)));

        Assert.NotEqual(baseline, Of("set_pump", 3, ("enabled", TagValue.Boolean(false))));
        Assert.NotEqual(baseline, Of("set_pump", 4, ("enabled", TagValue.Boolean(true))));
        Assert.NotEqual(baseline, Of("set_valve", 3, ("enabled", TagValue.Boolean(true))));
        Assert.NotEqual(baseline, Of("set_pump", 3, ("on", TagValue.Boolean(true))));
    }

    [Fact]
    public void IntegerAndFloatWithTheSameNumber_AreDifferent()
    {
        Assert.NotEqual(
            Of("set_speed", 1, ("rpm", TagValue.Integer(50))),
            Of("set_speed", 1, ("rpm", TagValue.Float(50))));
    }

    [Fact]
    public void PartsCannotRunIntoEachOther()
    {
        Assert.NotEqual(
            Of("ab", 1, ("c", TagValue.Boolean(true))),
            Of("a", 1, ("bc", TagValue.Boolean(true))));
    }
}
