using ScadaLattice.Domain.HMI;
using ScadaLattice.Domain.HMI.Exceptions;

namespace ScadaLattice.HmiTests.Domain;

public sealed class ScreenDefinitionValidationTests
{
    [Fact]
    public void Rejects_unsupported_schema_version()
    {
        var exception = Assert.Throws<InvalidScreenDefinitionException>(() =>
            ScreenDefinitionValidator.Validate(new ScreenDefinition
            {
                SchemaVersion = "2.0"
            }));

        Assert.Equal("schemaVersion", exception.Field);
    }

    [Fact]
    public void Rejects_duplicate_element_ids()
    {
        var definition = ValidDefinition();
        definition.Elements.Add(ValidElement());

        var exception = Assert.Throws<InvalidScreenDefinitionException>(() =>
            ScreenDefinitionValidator.Validate(definition));

        Assert.Equal("elements[1].elementId", exception.Field);
    }

    [Fact]
    public void Rejects_non_finite_or_non_positive_element_geometry()
    {
        var definition = ValidDefinition();
        definition.Elements[0] = WithWidth(ValidElement(), double.NaN);

        var exception = Assert.Throws<InvalidScreenDefinitionException>(() =>
            ScreenDefinitionValidator.Validate(definition));

        Assert.Equal("elements[0].w", exception.Field);
    }

    [Fact]
    public void Rejects_binding_with_missing_identifiers()
    {
        var element = ValidElement();
        element.Bindings.Add(new Binding { Property = "displayValue" });
        var definition = new ScreenDefinition
        {
            SchemaVersion = ScreenDefinitionValidator.SupportedSchemaVersion,
            Elements = new List<ScreenElement> { element }
        };

        var exception = Assert.Throws<InvalidScreenDefinitionException>(() =>
            ScreenDefinitionValidator.Validate(definition));

        Assert.Equal("elements[0].bindings[0].instanceId", exception.Field);
    }

    [Fact]
    public void Screen_draft_rejects_invalid_definition_before_mutating_aggregate()
    {
        var now = DateTimeOffset.UtcNow;
        var screen = HmiScreen.Create(Guid.NewGuid(), "Main", 1280, 720, "engineer", now);
        var invalidDefinition = new ScreenDefinition { SchemaVersion = "2.0" };

        Assert.Throws<InvalidScreenDefinitionException>(() =>
            screen.SaveDraft(invalidDefinition, screen.EditVersion, "engineer", now));

        Assert.Empty(screen.Versions);
        Assert.Equal(1, screen.EditVersion);
    }

    [Fact]
    public void Rejects_duplicate_binding_property()
    {
        var element = ValidElement();
        element.Bindings.Add(new Binding
        {
            Property = "displayValue",
            InstanceId = Guid.NewGuid(),
            TagId = Guid.NewGuid()
        });
        element.Bindings.Add(new Binding
        {
            Property = "displayValue",
            InstanceId = Guid.NewGuid(),
            TagId = Guid.NewGuid()
        });

        var exception = Assert.Throws<InvalidScreenDefinitionException>(() =>
            ScreenDefinitionValidator.Validate(new ScreenDefinition
            {
                SchemaVersion = ScreenDefinitionValidator.SupportedSchemaVersion,
                Elements = new List<ScreenElement> { element }
            }));

        Assert.Equal("elements[0].bindings[1].property", exception.Field);
    }

    [Fact]
    public void Rejects_negative_format_decimals()
    {
        var element = ValidElement();
        element.Bindings.Add(new Binding
        {
            Property = "displayValue",
            InstanceId = Guid.NewGuid(),
            TagId = Guid.NewGuid(),
            Format = new BindingFormat { Decimals = -1 }
        });

        var exception = Assert.Throws<InvalidScreenDefinitionException>(() =>
            ScreenDefinitionValidator.Validate(new ScreenDefinition
            {
                SchemaVersion = ScreenDefinitionValidator.SupportedSchemaVersion,
                Elements = new List<ScreenElement> { element }
            }));

        Assert.Equal("elements[0].bindings[0].format.decimals", exception.Field);
    }

    private static ScreenDefinition ValidDefinition() => new()
    {
        SchemaVersion = ScreenDefinitionValidator.SupportedSchemaVersion,
        Elements = new List<ScreenElement> { ValidElement() }
    };

    private static ScreenElement ValidElement() => new()
    {
        ElementId = "element-1",
        Kind = "unknown-future-symbol",
        W = 10,
        H = 10
    };

    private static ScreenElement WithWidth(ScreenElement element, double width) =>
        new()
        {
            ElementId = element.ElementId,
            Kind = element.Kind,
            X = element.X,
            Y = element.Y,
            W = width,
            H = element.H,
            Properties = element.Properties,
            Bindings = element.Bindings,
            Command = element.Command,
            ExtensionData = element.ExtensionData
        };
}
