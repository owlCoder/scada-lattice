using System.Globalization;
using ScadaLattice.Domain.Tags;

namespace ScadaLattice.TagTests.Domain;

public class TagValueTests
{
    [Fact]
    public void Each_factory_keeps_its_type_and_value()
    {
        Assert.Equal(TagDataType.Float, TagValue.Float(52.5).DataType);
        Assert.Equal(52.5, TagValue.Float(52.5).AsFloat());
        Assert.Equal(TagDataType.Integer, TagValue.Integer(3).DataType);
        Assert.Equal(3, TagValue.Integer(3).AsInteger());
        Assert.Equal(TagDataType.Boolean, TagValue.Boolean(true).DataType);
        Assert.True(TagValue.Boolean(true).AsBoolean());
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void Float_rejects_values_that_are_not_finite(double value)
    {
        var exception = Assert.Throws<InvalidTagValueException>(() => TagValue.Float(value));

        Assert.Equal(InvalidTagValueException.ErrorCode, exception.Code);
    }

    [Fact]
    public void Reading_a_value_as_another_type_reports_both_types()
    {
        var exception = Assert.Throws<TagValueTypeMismatchException>(() => TagValue.Boolean(true).AsFloat());

        Assert.Equal(TagValueTypeMismatchException.ErrorCode, exception.Code);
        Assert.Equal(TagDataType.Float, exception.Expected);
        Assert.Equal(TagDataType.Boolean, exception.Actual);
        Assert.Throws<TagValueTypeMismatchException>(() => TagValue.Float(1).AsInteger());
        Assert.Throws<TagValueTypeMismatchException>(() => TagValue.Integer(1).AsBoolean());
    }

    [Fact]
    public void An_integer_keeps_every_bit_of_a_long()
    {
        Assert.Equal(long.MaxValue, TagValue.Integer(long.MaxValue).AsInteger());
        Assert.NotEqual(TagValue.Integer(9_007_199_254_740_992), TagValue.Integer(9_007_199_254_740_993));
    }

    [Fact]
    public void Values_are_equal_only_with_the_same_type_and_value()
    {
        Assert.Equal(TagValue.Float(1), TagValue.Float(1));
        Assert.Equal(TagValue.Float(1).GetHashCode(), TagValue.Float(1).GetHashCode());
        Assert.Equal(TagValue.Boolean(false), TagValue.Boolean(false));
        Assert.NotEqual(TagValue.Float(1), TagValue.Integer(1));
        Assert.NotEqual(TagValue.Integer(1), TagValue.Integer(2));
    }

    [Fact]
    public void ToString_does_not_depend_on_the_current_culture()
    {
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");

            Assert.Equal("52.5", TagValue.Float(52.5).ToString());
            Assert.Equal("-3", TagValue.Integer(-3).ToString());
            Assert.Equal("true", TagValue.Boolean(true).ToString());
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }
}
