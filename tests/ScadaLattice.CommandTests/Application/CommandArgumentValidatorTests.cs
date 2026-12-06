using ScadaLattice.Application.Commands;
using ScadaLattice.Domain.Commands;
using ScadaLattice.Domain.Tags;
using ScadaLattice.Simulators.Sdk;
using ScadaLattice.Simulators.Tank;

namespace ScadaLattice.CommandTests.Application;

public class CommandArgumentValidatorTests
{
    private const string SetFlow = "set_flow";
    private const string Flow = "flow";
    private const string Steps = "steps";

    private static readonly SimulatorManifest Tank = new TankModelFactory().Manifest;

    /// <summary>A command with a float argument in [0, 2.5] and an integer argument in [1, 10].</summary>
    private static readonly SimulatorManifest FlowManifest = Tank with
    {
        DefinitionId = "flow-model",
        Commands = new[]
        {
            new CommandDescriptor(
                SetFlow,
                new Dictionary<string, SimulatorValueType>
                {
                    [Flow] = SimulatorValueType.Float,
                    [Steps] = SimulatorValueType.Integer
                },
                new Dictionary<string, CommandArgRange>
                {
                    [Flow] = new(0, 2.5),
                    [Steps] = new(1, 10)
                })
        }
    };

    [Fact]
    public void TankSetPump_WithBoolean_IsValid()
    {
        var result = CommandArgumentValidator.Validate(Tank, TankModelFactory.SetPumpCommand, PumpArgs(true));

        Assert.Equal(TankModelFactory.SetPumpCommand, result.Descriptor.Id);
        Assert.True(result.Args[TankModelFactory.EnabledArg].AsBoolean());
        Assert.Equal(TagValue.Boolean(true), result.TagArgs[TankModelFactory.EnabledArg]);
    }

    [Fact]
    public void ValidatedArgs_CanBeAppliedByTheModel()
    {
        var factory = new TankModelFactory();
        var model = factory.Create(factory.Manifest.Parameters);

        var result = CommandArgumentValidator.Validate(Tank, TankModelFactory.SetPumpCommand, PumpArgs(false));

        Assert.True(model.HandleCommand(result.Descriptor.Id, result.Args).Accepted);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("SET_PUMP")]
    [InlineData("open_valve")]
    public void UndeclaredCommand_IsUnknown(string? commandId)
    {
        Assert.Throws<UnknownCommandException>(() =>
            CommandArgumentValidator.Validate(Tank, commandId, PumpArgs(true)));
    }

    [Fact]
    public void MissingArgument_IsNamed()
    {
        var error = Assert.Throws<InvalidCommandArgumentsException>(() =>
            CommandArgumentValidator.Validate(Tank, TankModelFactory.SetPumpCommand, new Dictionary<string, object?>()));

        Assert.Equal(TankModelFactory.EnabledArg, error.Argument);
    }

    [Fact]
    public void NullArgs_MeanNoArguments()
    {
        var error = Assert.Throws<InvalidCommandArgumentsException>(() =>
            CommandArgumentValidator.Validate(Tank, TankModelFactory.SetPumpCommand, null));

        Assert.Equal(TankModelFactory.EnabledArg, error.Argument);
    }

    [Fact]
    public void UndeclaredArgument_IsRejectedWithoutRepeatingItsName()
    {
        var args = PumpArgs(true);
        args["secret_override"] = true;

        var error = Assert.Throws<InvalidCommandArgumentsException>(() =>
            CommandArgumentValidator.Validate(Tank, TankModelFactory.SetPumpCommand, args));

        Assert.Equal(CommandArgumentValidator.UndeclaredArgumentField, error.Argument);
        Assert.DoesNotContain("secret_override", error.Message);
    }

    [Fact]
    public void MissingArgument_IsReportedBeforeUndeclaredOne()
    {
        var args = new Dictionary<string, object?> { ["enable"] = true };

        var error = Assert.Throws<InvalidCommandArgumentsException>(() =>
            CommandArgumentValidator.Validate(Tank, TankModelFactory.SetPumpCommand, args));

        Assert.Equal(TankModelFactory.EnabledArg, error.Argument);
    }

    [Fact]
    public void NullValue_IsRejected()
    {
        var args = new Dictionary<string, object?> { [TankModelFactory.EnabledArg] = null };

        var error = Assert.Throws<InvalidCommandArgumentsException>(() =>
            CommandArgumentValidator.Validate(Tank, TankModelFactory.SetPumpCommand, args));

        Assert.Equal(TankModelFactory.EnabledArg, error.Argument);
    }

    [Theory]
    [MemberData(nameof(NotBooleans))]
    public void BooleanArgument_AcceptsOnlyBooleans(object value)
    {
        var args = new Dictionary<string, object?> { [TankModelFactory.EnabledArg] = value };

        var error = Assert.Throws<InvalidCommandArgumentsException>(() =>
            CommandArgumentValidator.Validate(Tank, TankModelFactory.SetPumpCommand, args));

        Assert.Equal(TankModelFactory.EnabledArg, error.Argument);
        Assert.DoesNotContain(value.ToString()!, error.Message);
    }

    public static TheoryData<object> NotBooleans() => new() { 1L, 0.0, "true", new[] { true } };

    [Theory]
    [MemberData(nameof(NotIntegers))]
    public void IntegerArgument_AcceptsOnlyWholeNumbers(object value)
    {
        var error = Assert.Throws<InvalidCommandArgumentsException>(() =>
            CommandArgumentValidator.Validate(FlowManifest, SetFlow, FlowArgs(1.0, value)));

        Assert.Equal(Steps, error.Argument);
    }

    public static TheoryData<object> NotIntegers() => new() { 5.0, 5.5, "5", true };

    [Fact]
    public void IntegerArgument_AcceptsLongAndInt()
    {
        var fromLong = CommandArgumentValidator.Validate(FlowManifest, SetFlow, FlowArgs(1.0, 7L));
        var fromInt = CommandArgumentValidator.Validate(FlowManifest, SetFlow, FlowArgs(1.0, 7));

        Assert.Equal(7L, fromLong.Args[Steps].AsInteger());
        Assert.Equal(7L, fromInt.Args[Steps].AsInteger());
        Assert.Equal(TagValue.Integer(7), fromLong.TagArgs[Steps]);
    }

    [Fact]
    public void FloatArgument_AcceptsWholeAndDecimalNumbers()
    {
        var fromLong = CommandArgumentValidator.Validate(FlowManifest, SetFlow, FlowArgs(2L, 1L));
        var fromDouble = CommandArgumentValidator.Validate(FlowManifest, SetFlow, FlowArgs(1.25, 1L));

        Assert.Equal(SimulatorValueType.Float, fromLong.Args[Flow].Type);
        Assert.Equal(2.0, fromLong.Args[Flow].AsFloat());
        Assert.Equal(1.25, fromDouble.Args[Flow].AsFloat());
        Assert.Equal(TagValue.Float(1.25), fromDouble.TagArgs[Flow]);
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void FloatArgument_MustBeFinite(double value)
    {
        var error = Assert.Throws<InvalidCommandArgumentsException>(() =>
            CommandArgumentValidator.Validate(FlowManifest, SetFlow, FlowArgs(value, 1L)));

        Assert.Equal(Flow, error.Argument);
    }

    [Fact]
    public void FloatArgument_RejectsText()
    {
        var error = Assert.Throws<InvalidCommandArgumentsException>(() =>
            CommandArgumentValidator.Validate(FlowManifest, SetFlow, FlowArgs("1.5", 1L)));

        Assert.Equal(Flow, error.Argument);
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(2.5)]
    public void ValueOnTheBound_IsAccepted(double flow)
    {
        var result = CommandArgumentValidator.Validate(FlowManifest, SetFlow, FlowArgs(flow, 10L));

        Assert.Equal(flow, result.Args[Flow].AsFloat());
    }

    [Theory]
    [InlineData(-0.001, 5L, Flow, 0.0, 2.5)]
    [InlineData(2.5001, 5L, Flow, 0.0, 2.5)]
    [InlineData(1.0, 0L, Steps, 1.0, 10.0)]
    [InlineData(1.0, 11L, Steps, 1.0, 10.0)]
    public void ValueOutsideTheRange_IsRejectedWithDeclaredBounds(
        double flow, long steps, string argument, double min, double max)
    {
        var error = Assert.Throws<CommandArgumentOutOfRangeException>(() =>
            CommandArgumentValidator.Validate(FlowManifest, SetFlow, FlowArgs(flow, steps)));

        Assert.Equal(argument, error.Argument);
        Assert.Equal(min, error.Min);
        Assert.Equal(max, error.Max);
    }

    [Fact]
    public void SeveralBadArguments_ReportTheFirstInOrdinalOrder()
    {
        // Both are out of range; "flow" sorts before "steps".
        var error = Assert.Throws<CommandArgumentOutOfRangeException>(() =>
            CommandArgumentValidator.Validate(FlowManifest, SetFlow, FlowArgs(9.0, 99L)));

        Assert.Equal(Flow, error.Argument);
    }

    [Fact]
    public void TypeError_ComesBeforeRangeErrorOfALaterArgument()
    {
        var error = Assert.Throws<InvalidCommandArgumentsException>(() =>
            CommandArgumentValidator.Validate(FlowManifest, SetFlow, FlowArgs("fast", 99L)));

        Assert.Equal(Flow, error.Argument);
    }

    private static Dictionary<string, object?> PumpArgs(bool enabled) =>
        new() { [TankModelFactory.EnabledArg] = enabled };

    private static Dictionary<string, object?> FlowArgs(object? flow, object? steps) =>
        new() { [Flow] = flow, [Steps] = steps };
}
