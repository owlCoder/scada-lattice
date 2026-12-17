using ScadaLattice.Simulators.Sdk;
using ScadaLattice.Simulators.Tank;

namespace ScadaLattice.SimulatorTests;

public class CommandDescriptorTests
{
    private const string SetFlow = "set_flow";
    private const string FlowArg = "flow";
    private const string StepsArg = "steps";
    private const string EnabledArg = "enabled";

    private static readonly IReadOnlyDictionary<string, SimulatorValueType> Args =
        new Dictionary<string, SimulatorValueType>
        {
            [FlowArg] = SimulatorValueType.Float,
            [StepsArg] = SimulatorValueType.Integer,
            [EnabledArg] = SimulatorValueType.Boolean
        };

    [Fact]
    public void TankSetPump_DeclaresNoRange()
    {
        var setPump = Assert.Single(new TankModelFactory().Manifest.Commands);

        Assert.Null(setPump.Ranges);
        Assert.Null(setPump.RangeOf(TankModelFactory.EnabledArg));
    }

    [Fact]
    public void RangeOf_ReturnsDeclaredRange_AndNullForUnboundedArgument()
    {
        var range = new CommandArgRange(0, 2.5);

        var command = Descriptor(new Dictionary<string, CommandArgRange> { [FlowArg] = range });

        Assert.Same(range, command.RangeOf(FlowArg));
        Assert.Null(command.RangeOf(StepsArg));
        Assert.Null(command.RangeOf("missing"));
    }

    [Fact]
    public void RangeForUnknownArgument_IsRejected()
    {
        var error = Assert.Throws<ArgumentException>(() =>
            Descriptor(new Dictionary<string, CommandArgRange> { ["missing"] = new(0, 1) }));

        Assert.Contains("unknown argument 'missing'", error.Message);
    }

    [Fact]
    public void RangeForBooleanArgument_IsRejected()
    {
        var error = Assert.Throws<ArgumentException>(() =>
            Descriptor(new Dictionary<string, CommandArgRange> { [EnabledArg] = new(0, 1) }));

        Assert.Contains("boolean argument 'enabled'", error.Message);
    }

    [Fact]
    public void NullRange_IsRejected()
    {
        Assert.Throws<ArgumentException>(() =>
            Descriptor(new Dictionary<string, CommandArgRange> { [FlowArg] = null! }));
    }

    [Fact]
    public void MinimumAboveMaximum_IsRejected()
    {
        Assert.Throws<ArgumentException>(() => new CommandArgRange(5, 1));
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void NonFiniteBound_IsRejected(double bound)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new CommandArgRange(min: bound));
        Assert.Throws<ArgumentOutOfRangeException>(() => new CommandArgRange(max: bound));
    }

    [Theory]
    [InlineData(0.0, true)]
    [InlineData(2.5, true)]
    [InlineData(1.0, true)]
    [InlineData(-0.001, false)]
    [InlineData(2.501, false)]
    public void FloatValue_IsCheckedAgainstInclusiveBounds(double value, bool expected)
    {
        var range = new CommandArgRange(0, 2.5);

        Assert.Equal(expected, range.Contains(SimulatorValue.Float(value)));
    }

    [Theory]
    [InlineData(1L, false)]
    [InlineData(2L, true)]
    [InlineData(10L, true)]
    [InlineData(11L, false)]
    public void IntegerValue_IsCheckedAgainstFractionalBounds(long value, bool expected)
    {
        var range = new CommandArgRange(1.5, 10);

        Assert.Equal(expected, range.Contains(SimulatorValue.Integer(value)));
    }

    [Fact]
    public void IntegerValue_IsComparedWithoutLosingPrecision()
    {
        // 2^53 + 1 becomes 2^53 when converted to double, which would wrongly fall inside the range.
        var range = new CommandArgRange(max: 9007199254740992.0);

        Assert.True(range.Contains(SimulatorValue.Integer(9007199254740992L)));
        Assert.False(range.Contains(SimulatorValue.Integer(9007199254740993L)));
    }

    [Fact]
    public void IntegerValue_HandlesBoundsBeyondLongRange()
    {
        var range = new CommandArgRange(-1e20, 1e20);

        Assert.True(range.Contains(SimulatorValue.Integer(long.MaxValue)));
        Assert.True(range.Contains(SimulatorValue.Integer(long.MinValue)));
        Assert.False(new CommandArgRange(min: 1e20).Contains(SimulatorValue.Integer(long.MaxValue)));
    }

    [Fact]
    public void OpenBounds_AcceptAnyValueOnThatSide()
    {
        var atLeastZero = new CommandArgRange(min: 0);
        var atMostZero = new CommandArgRange(max: 0);

        Assert.True(atLeastZero.Contains(SimulatorValue.Float(1e300)));
        Assert.False(atLeastZero.Contains(SimulatorValue.Integer(-1)));
        Assert.True(atMostZero.Contains(SimulatorValue.Integer(long.MinValue)));
        Assert.False(atMostZero.Contains(SimulatorValue.Float(0.5)));
    }

    [Fact]
    public void BooleanValue_HasNoRange()
    {
        var range = new CommandArgRange(0, 1);

        Assert.Throws<InvalidOperationException>(() => range.Contains(SimulatorValue.Boolean(true)));
    }

    private static CommandDescriptor Descriptor(IReadOnlyDictionary<string, CommandArgRange> ranges) =>
        new(SetFlow, Args, ranges);
}
