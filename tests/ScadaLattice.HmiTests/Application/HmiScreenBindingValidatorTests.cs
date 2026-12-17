using ScadaLattice.Application.HMI;
using ScadaLattice.Domain.HMI;
using ScadaLattice.Domain.HMI.Exceptions;
using ScadaLattice.Domain.Tags;

namespace ScadaLattice.HmiTests.Application;

public sealed class HmiScreenBindingValidatorTests
{
    [Fact]
    public async Task Validates_tag_project_source_and_numeric_format()
    {
        var projectId = Guid.NewGuid();
        var sourceId = Guid.NewGuid();
        var tag = CreateTag(projectId, sourceId, TagDataType.Float);
        var validator = new HmiScreenBindingValidator(new TestTagLookup(tag));
        var definition = DefinitionWithBinding(new Binding
        {
            Property = "displayValue",
            InstanceId = sourceId,
            TagId = tag.Id,
            Format = new BindingFormat { Decimals = 2, Suffix = "%" }
        });

        await validator.ValidateForPublishAsync(projectId, definition);
    }

    [Fact]
    public async Task Rejects_tag_from_another_source()
    {
        var projectId = Guid.NewGuid();
        var tag = CreateTag(projectId, Guid.NewGuid(), TagDataType.Float);
        var validator = new HmiScreenBindingValidator(new TestTagLookup(tag));
        var definition = DefinitionWithBinding(new Binding
        {
            Property = "displayValue",
            InstanceId = Guid.NewGuid(),
            TagId = tag.Id
        });

        var exception = await Assert.ThrowsAsync<InvalidScreenDefinitionException>(() =>
            validator.ValidateForPublishAsync(projectId, definition));

        Assert.Equal("elements[0].bindings[0].instanceId", exception.Field);
    }

    [Fact]
    public async Task Rejects_tag_from_another_project()
    {
        var projectId = Guid.NewGuid();
        var sourceId = Guid.NewGuid();
        var tag = CreateTag(Guid.NewGuid(), sourceId, TagDataType.Float);
        var validator = new HmiScreenBindingValidator(
            new TestTagLookup(tag, returnTagRegardlessOfProject: true));
        var definition = DefinitionWithBinding(new Binding
        {
            Property = "displayValue",
            InstanceId = sourceId,
            TagId = tag.Id
        });

        var exception = await Assert.ThrowsAsync<InvalidScreenDefinitionException>(() =>
            validator.ValidateForPublishAsync(projectId, definition));

        Assert.Equal("elements[0].bindings[0].tagId", exception.Field);
    }

    [Fact]
    public async Task Rejects_unknown_tag()
    {
        var projectId = Guid.NewGuid();
        var sourceId = Guid.NewGuid();
        var validator = new HmiScreenBindingValidator(new TestTagLookup(
            CreateTag(projectId, sourceId, TagDataType.Float)));
        var definition = DefinitionWithBinding(new Binding
        {
            Property = "displayValue",
            InstanceId = sourceId,
            TagId = Guid.NewGuid()
        });

        var exception = await Assert.ThrowsAsync<InvalidScreenDefinitionException>(() =>
            validator.ValidateForPublishAsync(projectId, definition));

        Assert.Equal("elements[0].bindings[0].tagId", exception.Field);
    }

    [Fact]
    public async Task Rejects_empty_project_id()
    {
        var validator = new HmiScreenBindingValidator(new TestTagLookup(
            CreateTag(Guid.NewGuid(), Guid.NewGuid(), TagDataType.Float)));

        var exception = await Assert.ThrowsAsync<InvalidScreenDefinitionException>(() =>
            validator.ValidateForPublishAsync(Guid.Empty, DefinitionWithBinding(new Binding
            {
                Property = "displayValue",
                InstanceId = Guid.NewGuid(),
                TagId = Guid.NewGuid()
            })));

        Assert.Equal("projectId", exception.Field);
    }

    [Fact]
    public async Task Rejects_numeric_format_for_boolean_tag()
    {
        var projectId = Guid.NewGuid();
        var sourceId = Guid.NewGuid();
        var tag = CreateTag(projectId, sourceId, TagDataType.Boolean);
        var validator = new HmiScreenBindingValidator(new TestTagLookup(tag));
        var definition = DefinitionWithBinding(new Binding
        {
            Property = "displayValue",
            InstanceId = sourceId,
            TagId = tag.Id,
            Format = new BindingFormat { Decimals = 1 }
        });

        var exception = await Assert.ThrowsAsync<InvalidScreenDefinitionException>(() =>
            validator.ValidateForPublishAsync(projectId, definition));

        Assert.Equal("elements[0].bindings[0].format", exception.Field);
    }

    [Fact]
    public async Task Rejects_mapping_keys_that_do_not_match_tag_type()
    {
        var projectId = Guid.NewGuid();
        var sourceId = Guid.NewGuid();
        var tag = CreateTag(projectId, sourceId, TagDataType.Boolean);
        var validator = new HmiScreenBindingValidator(new TestTagLookup(tag));
        var definition = DefinitionWithBinding(new Binding
        {
            Property = "fillColor",
            InstanceId = sourceId,
            TagId = tag.Id,
            Mapping = new Dictionary<string, string> { ["1"] = "green" }
        });

        var exception = await Assert.ThrowsAsync<InvalidScreenDefinitionException>(() =>
            validator.ValidateForPublishAsync(projectId, definition));

        Assert.Equal("elements[0].bindings[0].mapping.1", exception.Field);
    }

    private static ScreenDefinition DefinitionWithBinding(Binding binding) => new()
    {
        SchemaVersion = ScreenDefinitionValidator.SupportedSchemaVersion,
        Elements = new List<ScreenElement>
        {
            new()
            {
                ElementId = "element-1",
                Kind = "symbol-kind-is-not-hardcoded",
                W = 10,
                H = 10,
                Bindings = new List<Binding> { binding }
            }
        }
    };

    private static TagDefinition CreateTag(Guid projectId, Guid sourceId, TagDataType dataType) =>
        TagDefinition.Create(
            Guid.NewGuid(),
            projectId,
            TagSourceKind.Simulator,
            sourceId,
            "level",
            dataType,
            TagAccess.Read);

    private sealed class TestTagLookup : ITagLookup
    {
        private readonly TagDefinition _tag;
        private readonly bool _returnTagRegardlessOfProject;

        public TestTagLookup(TagDefinition tag, bool returnTagRegardlessOfProject = false)
        {
            _tag = tag;
            _returnTagRegardlessOfProject = returnTagRegardlessOfProject;
        }

        public Task<TagDefinition?> GetAsync(
            Guid projectId,
            Guid tagId,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<TagDefinition?>(
                _tag.Id == tagId
                    && (_returnTagRegardlessOfProject || _tag.ProjectId == projectId)
                    ? _tag
                    : null);

        public Task<TagDefinition?> FindAsync(
            Guid projectId,
            Guid sourceId,
            string key,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<TagDefinition?>(null);

        public Task<IReadOnlyList<TagDefinition>> ListAsync(
            Guid projectId,
            Guid? sourceId = null,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<TagDefinition>>(Array.Empty<TagDefinition>());
    }
}
