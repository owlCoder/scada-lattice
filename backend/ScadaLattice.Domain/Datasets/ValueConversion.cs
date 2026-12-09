using System.Globalization;
using ScadaLattice.Domain.Tags;

namespace ScadaLattice.Domain.Datasets;

public static class ValueConversion
{
    public static ConvertedValue Convert(string? text, TagDefinition tag)
    {
        ArgumentNullException.ThrowIfNull(tag);

        if (string.IsNullOrWhiteSpace(text))
        {
            return new ConvertedValue(null, TagQuality.Bad);
        }

        var value = Parse(text.Trim(), tag.DataType);
        if (value is null)
        {
            return new ConvertedValue(null, TagQuality.Bad);
        }

        if (tag.Range is not null && !tag.Range.Contains(value))
        {
            return new ConvertedValue(value, TagQuality.Bad);
        }

        return new ConvertedValue(value, TagQuality.Good);
    }

    private static TagValue? Parse(string text, TagDataType dataType)
    {
        switch (dataType)
        {
            case TagDataType.Float:
                const NumberStyles style = NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint | NumberStyles.AllowExponent;
                return double.TryParse(text, style, CultureInfo.InvariantCulture, out var number) && double.IsFinite(number)
                    ? TagValue.Float(number)
                    : null;

            case TagDataType.Integer:
                return long.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var integer)
                    ? TagValue.Integer(integer)
                    : null;

            case TagDataType.Boolean:
                // HAI writes on/off columns as 1/0.
                if (text == "1" || string.Equals(text, "true", StringComparison.OrdinalIgnoreCase))
                {
                    return TagValue.Boolean(true);
                }

                if (text == "0" || string.Equals(text, "false", StringComparison.OrdinalIgnoreCase))
                {
                    return TagValue.Boolean(false);
                }

                return null;

            default:
                throw new ArgumentOutOfRangeException(nameof(dataType), dataType, "Unknown tag data type.");
        }
    }
}

public sealed record ConvertedValue(TagValue? Value, TagQuality Quality);