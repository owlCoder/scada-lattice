using ScadaLattice.Application.HMI.Commands;
using ScadaLattice.Application.HMI.Queries;
using ScadaLattice.Domain.HMI;

namespace ScadaLattice.HmiTests.Support;

public static class HmiTestData
{
    public static CreateScreenCommand CreateCommand() =>
        new(HmiTestContext.ProjectId, "New screen", "description", 800, 600,
            HmiTestContext.ActorId, HmiTestContext.CorrelationId);

    public static SaveScreenDraftCommand SaveCommand(
        Guid projectId,
        Guid screenId,
        int expectedVersion,
        ScreenDefinition? definition = null) =>
        new(projectId, screenId, definition ?? EmptyDefinition(), expectedVersion,
            HmiTestContext.ActorId, HmiTestContext.CorrelationId);

    public static GetScreenForEditQuery EditQuery(Guid projectId, Guid screenId) =>
        new(projectId, screenId, HmiTestContext.ActorId, HmiTestContext.CorrelationId);

    public static GetPublishedScreenQuery PublishedQuery(Guid projectId, Guid screenId) =>
        new(projectId, screenId, HmiTestContext.ActorId, HmiTestContext.CorrelationId);

    public static PublishScreenCommand PublishCommand(Guid projectId, Guid screenId, int expectedVersion) =>
        new(projectId, screenId, expectedVersion, HmiTestContext.ActorId, HmiTestContext.CorrelationId);

    public static ListScreensQuery ListQuery(Guid projectId) =>
        new(projectId, HmiTestContext.ActorId, HmiTestContext.CorrelationId);

    public static async Task<Guid> AddScreenAsync(
        HmiTestContext context,
        Guid projectId,
        string name,
        bool withDraft = false,
        bool published = false,
        ScreenDefinition? definition = null)
    {
        var screen = HmiScreen.Create(projectId, name, 800, 600, HmiTestContext.ActorId, HmiTestContext.Now);
        if (withDraft || published)
        {
            screen.SaveDraft(definition ?? EmptyDefinition(), screen.EditVersion,
                HmiTestContext.ActorId, HmiTestContext.Now);
        }

        if (published)
        {
            screen.Publish(screen.EditVersion, HmiTestContext.ActorId, HmiTestContext.Now);
        }

        await context.Repository.AddScreenAsync(screen);
        return screen.Id;
    }

    public static ScreenDefinition EmptyDefinition() => new()
    {
        SchemaVersion = ScreenDefinitionValidator.SupportedSchemaVersion,
        Elements = new List<ScreenElement>()
    };

    public static ScreenDefinition DefinitionWithElement(string elementId) => new()
    {
        SchemaVersion = ScreenDefinitionValidator.SupportedSchemaVersion,
        Elements = new List<ScreenElement>
        {
            new()
            {
                ElementId = elementId,
                Kind = "label",
                W = 10,
                H = 10
            }
        }
    };

    public static ScreenDefinition DefinitionWithMissingTag()
    {
        var sourceId = Guid.NewGuid();
        return new ScreenDefinition
        {
            SchemaVersion = ScreenDefinitionValidator.SupportedSchemaVersion,
            Elements = new List<ScreenElement>
            {
                new()
                {
                    ElementId = "bound-element",
                    Kind = "value",
                    W = 10,
                    H = 10,
                    Bindings = new List<Binding>
                    {
                        new()
                        {
                            Property = "value",
                            InstanceId = sourceId,
                            TagId = Guid.NewGuid()
                        }
                    }
                }
            }
        };
    }
}
