using ScadaLattice.Domain.HMI;
using ScadaLattice.Domain.HMI.Exceptions;

namespace ScadaLattice.HmiTests.Domain;

public sealed class HmiScreenAggregateTests
{
    private static readonly DateTimeOffset Now =
        new(2026, 10, 8, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Create_normalizes_name_and_starts_at_edit_version_one()
    {
        var screen = HmiScreen.Create(Guid.NewGuid(), "  Main  ", 1280, 720, "engineer-1", Now);

        Assert.Equal("Main", screen.Name);
        Assert.Equal(1, screen.EditVersion);
        Assert.Equal(Now, screen.CreatedAt);
        Assert.Equal(Now, screen.UpdatedAt);
        Assert.Empty(screen.Versions);
    }

    [Fact]
    public void Create_rejects_empty_project_id()
    {
        var exception = Assert.Throws<ScreenRuleViolationException>(() =>
            HmiScreen.Create(Guid.Empty, "Main", 1280, 720, "engineer-1", Now));

        Assert.Equal("INVALID_PROJECT", exception.Code);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("name\nbreak")]
    public void Create_rejects_invalid_name(string name)
    {
        var exception = Assert.Throws<ScreenRuleViolationException>(() =>
            HmiScreen.Create(Guid.NewGuid(), name, 1280, 720, "engineer-1", Now));

        Assert.Equal("INVALID_NAME", exception.Code);
    }

    [Theory]
    [InlineData(0, 720)]
    [InlineData(1280, -1)]
    public void Create_rejects_non_positive_dimensions(int width, int height)
    {
        var exception = Assert.Throws<ScreenRuleViolationException>(() =>
            HmiScreen.Create(Guid.NewGuid(), "Main", width, height, "engineer-1", Now));

        Assert.Equal("INVALID_SIZE", exception.Code);
    }

    [Fact]
    public void Create_rejects_non_utc_timestamp()
    {
        var localOffsetTime = new DateTimeOffset(2026, 10, 8, 14, 0, 0, TimeSpan.FromHours(2));

        var exception = Assert.Throws<ScreenRuleViolationException>(() =>
            HmiScreen.Create(Guid.NewGuid(), "Main", 1280, 720, "engineer-1", localOffsetTime));

        Assert.Equal("INVALID_TIMESTAMP", exception.Code);
    }

    [Fact]
    public void Create_rejects_names_longer_than_two_hundred_characters()
    {
        var exception = Assert.Throws<ScreenRuleViolationException>(() =>
            HmiScreen.Create(Guid.NewGuid(), new string('a', 201), 1280, 720, "engineer-1", Now));

        Assert.Equal("INVALID_NAME", exception.Code);
    }

    [Fact]
    public void Create_rejects_missing_creator()
    {
        var exception = Assert.Throws<ScreenRuleViolationException>(() =>
            HmiScreen.Create(Guid.NewGuid(), "Main", 1280, 720, " ", Now));

        Assert.Equal("INVALID_ACTOR", exception.Code);
    }

    [Fact]
    public void Save_draft_creates_one_draft_and_replaces_it_without_advancing_version_number()
    {
        var screen = CreateScreen();
        var firstDraft = screen.SaveDraft(Definition("first"), screen.EditVersion, "engineer-1", Now);
        var secondDraft = screen.SaveDraft(Definition("second"), screen.EditVersion, "engineer-2", Now.AddMinutes(1));

        Assert.Same(firstDraft, secondDraft);
        Assert.Equal(1, secondDraft.VersionNumber);
        Assert.Equal("second", secondDraft.Definition.Elements[0].ElementId);
        Assert.Single(screen.Versions);
        Assert.Equal(3, screen.EditVersion);
        Assert.Equal(Now.AddMinutes(1), screen.UpdatedAt);
    }

    [Fact]
    public void Save_draft_with_stale_edit_version_does_not_change_aggregate()
    {
        var screen = CreateScreenWithDraft();
        var currentVersion = screen.EditVersion;
        var currentDraftId = screen.Draft!.Id;

        var exception = Assert.Throws<ScreenVersionConflictException>(() =>
            screen.SaveDraft(Definition("stale"), currentVersion - 1, "engineer-2", Now.AddMinutes(1)));

        Assert.Equal(currentVersion - 1, exception.ExpectedVersion);
        Assert.Equal(currentVersion, exception.CurrentVersion);
        Assert.Equal(currentVersion, screen.EditVersion);
        Assert.Equal(currentDraftId, screen.Draft!.Id);
        Assert.Equal("first", screen.Draft.Definition.Elements[0].ElementId);
    }

    [Fact]
    public void Save_draft_with_invalid_actor_does_not_change_aggregate()
    {
        var screen = CreateScreen();

        var exception = Assert.Throws<ScreenRuleViolationException>(() =>
            screen.SaveDraft(Definition("first"), screen.EditVersion, " ", Now));

        Assert.Equal("INVALID_ACTOR", exception.Code);
        Assert.Equal(1, screen.EditVersion);
        Assert.Empty(screen.Versions);
    }

    [Fact]
    public void Publish_without_draft_is_rejected_without_changing_aggregate()
    {
        var screen = CreateScreen();

        var exception = Assert.Throws<ScreenRuleViolationException>(() =>
            screen.Publish(screen.EditVersion, "engineer-1", Now));

        Assert.Equal("NO_DRAFT", exception.Code);
        Assert.Equal(1, screen.EditVersion);
        Assert.Empty(screen.Versions);
    }

    [Fact]
    public void Publish_with_stale_edit_version_does_not_change_aggregate()
    {
        var screen = CreateScreenWithDraft();
        var currentVersion = screen.EditVersion;

        var exception = Assert.Throws<ScreenVersionConflictException>(() =>
            screen.Publish(currentVersion - 1, "admin-1", Now.AddMinutes(1)));

        Assert.Equal(currentVersion - 1, exception.ExpectedVersion);
        Assert.Equal(currentVersion, exception.CurrentVersion);
        Assert.Equal(currentVersion, screen.EditVersion);
        Assert.Equal(ScreenState.Draft, screen.Draft!.State);
        Assert.Null(screen.Published);
    }

    [Fact]
    public void Editing_a_published_screen_does_not_change_its_published_version()
    {
        var (screen, published) = CreateScreenWithPublishedVersion();
        var publishedAt = published.PublishedAt;

        var draft = screen.SaveDraft(
            Definition("second"),
            screen.EditVersion,
            "engineer-1",
            Now.AddMinutes(2));

        Assert.Equal(ScreenState.Published, published.State);
        Assert.Equal("first", published.Definition.Elements[0].ElementId);
        Assert.Equal(publishedAt, published.PublishedAt);
        Assert.Equal(2, draft.VersionNumber);
    }

    [Fact]
    public void Publishing_a_new_draft_archives_the_previous_published_version()
    {
        var (screen, firstPublished) = CreateScreenWithPublishedVersion();
        screen.SaveDraft(Definition("second"), screen.EditVersion, "engineer-1", Now.AddMinutes(2));
        var secondPublished = screen.Publish(screen.EditVersion, "admin-1", Now.AddMinutes(3));

        Assert.Equal(ScreenState.Archived, firstPublished.State);
        Assert.Equal(1, firstPublished.VersionNumber);
        Assert.Equal(2, secondPublished.VersionNumber);
    }

    [Fact]
    public void Second_publish_becomes_current_and_clears_draft()
    {
        var (screen, _) = CreateScreenWithPublishedVersion();
        screen.SaveDraft(Definition("second"), screen.EditVersion, "engineer-1", Now.AddMinutes(2));
        var secondPublished = screen.Publish(screen.EditVersion, "admin-1", Now.AddMinutes(3));

        Assert.Equal(ScreenState.Published, secondPublished.State);
        Assert.Equal(secondPublished, screen.Published);
        Assert.Null(screen.Draft);
        Assert.Equal(5, screen.EditVersion);
        Assert.Equal(2, screen.Versions.Count);
    }

    private static HmiScreen CreateScreen() =>
        HmiScreen.Create(Guid.NewGuid(), "Main", 1280, 720, "engineer-1", Now);

    private static HmiScreen CreateScreenWithDraft()
    {
        var screen = CreateScreen();
        screen.SaveDraft(Definition("first"), screen.EditVersion, "engineer-1", Now);
        return screen;
    }

    private static (HmiScreen Screen, HmiScreenVersion Published) CreateScreenWithPublishedVersion()
    {
        var screen = CreateScreenWithDraft();
        var published = screen.Publish(screen.EditVersion, "admin-1", Now.AddMinutes(1));
        return (screen, published);
    }

    private static ScreenDefinition Definition(string elementId) => new()
    {
        SchemaVersion = ScreenDefinitionValidator.SupportedSchemaVersion,
        Elements =
        {
            new ScreenElement
            {
                ElementId = elementId,
                Kind = "pump",
                W = 80,
                H = 80
            }
        }
    };
}
