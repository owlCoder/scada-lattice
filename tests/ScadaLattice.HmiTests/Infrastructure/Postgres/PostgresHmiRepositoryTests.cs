using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using System.Text.Json;
using ScadaLattice.Application.Exceptions;
using ScadaLattice.Domain.HMI;
using ScadaLattice.Infrastructure.HMI.Postgres;
using ScadaLattice.Infrastructure.HMI.Postgres.Configuration;
using ScadaLattice.Infrastructure.HMI.Postgres.Entities;
using ScadaLattice.Infrastructure.HMI.Postgres.Repository;
using ScadaLattice.Infrastructure.ProjectRepository.Postgres;
using Testcontainers.PostgreSql;

namespace ScadaLattice.HmiTests.Infrastructure.Postgres;

public sealed class PostgresHmiDatabase : IAsyncLifetime
{
    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder()
        .WithImage("postgres:16-alpine")
        .WithDatabase("scadalattice")
        .WithUsername("scadalattice")
        .WithPassword("test_only")
        .Build();

    public async Task InitializeAsync()
    {
        await _container.StartAsync();

        await using var projectContext = CreateProjectContext();
        await projectContext.Database.MigrateAsync();

        await using var hmiContext = CreateHmiContext();
        await hmiContext.Database.MigrateAsync();
    }

    public async Task DisposeAsync() => await _container.DisposeAsync();

    public HmiDbContext CreateHmiContext()
    {
        var options = new DbContextOptionsBuilder<HmiDbContext>()
            .UseNpgsql(_container.GetConnectionString())
            .Options;
        return new HmiDbContext(options);
    }

    public ProjectDbContext CreateProjectContext()
    {
        var options = new DbContextOptionsBuilder<ProjectDbContext>()
            .UseNpgsql(_container.GetConnectionString())
            .Options;
        return new ProjectDbContext(options);
    }

    public NpgsqlConnection CreateConnection()
    {
        var connection = new NpgsqlConnection(_container.GetConnectionString());
        connection.Open();
        return connection;
    }
}

public sealed class PostgresHmiRepositoryTests : IClassFixture<PostgresHmiDatabase>
{
    private static readonly DateTimeOffset Now =
        new(2026, 10, 8, 12, 0, 0, TimeSpan.Zero);

    private readonly PostgresHmiDatabase _database;

    public PostgresHmiRepositoryTests(PostgresHmiDatabase database)
    {
        _database = database;
    }

    [Fact]
    public async Task Two_drafts_for_same_screen_raise_database_error()
    {
        var projectId = await InsertProjectAsync();
        await using var context = _database.CreateHmiContext();
        var screen = await InsertScreenAsync(context, projectId);

        context.HmiScreenVersions.Add(CreateVersion(screen.Id, 1, "DRAFT"));
        await context.SaveChangesAsync();
        context.HmiScreenVersions.Add(CreateVersion(screen.Id, 2, "DRAFT"));

        await Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync());
    }

    [Fact]
    public async Task Two_published_versions_for_same_screen_raise_database_error()
    {
        var projectId = await InsertProjectAsync();
        await using var context = _database.CreateHmiContext();
        var screen = await InsertScreenAsync(context, projectId);
        var now = DateTimeOffset.UtcNow;

        context.HmiScreenVersions.Add(CreateVersion(screen.Id, 1, "PUBLISHED", now));
        await context.SaveChangesAsync();
        context.HmiScreenVersions.Add(CreateVersion(screen.Id, 2, "PUBLISHED", now));

        await Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync());
    }

    [Fact]
    public async Task Invalid_state_raises_database_error()
    {
        var projectId = await InsertProjectAsync();
        await using var context = _database.CreateHmiContext();
        var screen = await InsertScreenAsync(context, projectId);

        context.HmiScreenVersions.Add(CreateVersion(screen.Id, 1, "INVALID"));

        await Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync());
    }

    [Fact]
    public async Task Non_positive_width_violates_database_check()
    {
        await AssertScreenConstraintViolationAsync(
            screen => screen.Width = 0,
            "ck_hmi_screens_width");
    }

    [Fact]
    public async Task Non_positive_height_violates_database_check()
    {
        await AssertScreenConstraintViolationAsync(
            screen => screen.Height = 0,
            "ck_hmi_screens_height");
    }

    [Fact]
    public async Task Edit_version_below_one_violates_database_check()
    {
        await AssertScreenConstraintViolationAsync(
            screen => screen.EditVersion = 0,
            "ck_hmi_screens_edit_version");
    }

    [Fact]
    public async Task Published_version_without_publish_metadata_violates_database_check()
    {
        var projectId = await InsertProjectAsync();
        await using var context = _database.CreateHmiContext();
        var screen = await InsertScreenAsync(context, projectId);
        var version = CreateVersion(screen.Id, 1, "DRAFT");
        version.State = "PUBLISHED";
        context.HmiScreenVersions.Add(version);

        var exception = await Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync());

        var postgresException = Assert.IsType<PostgresException>(exception.InnerException);
        Assert.Equal("ck_hmi_screen_versions_published_pair", postgresException.ConstraintName);
    }

    [Fact]
    public async Task Screen_with_unknown_project_raises_foreign_key_violation()
    {
        await using var context = _database.CreateHmiContext();
        context.HmiScreens.Add(CreateScreen(Guid.NewGuid(), "Missing project"));

        var exception = await Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync());

        var postgresException = Assert.IsType<PostgresException>(exception.InnerException);
        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, postgresException.SqlState);
        Assert.Equal("fk_hmi_screens_projects_project_id", postgresException.ConstraintName);
    }

    [Fact]
    public async Task Duplicate_screen_version_number_raises_database_error()
    {
        var projectId = await InsertProjectAsync();
        await using var context = _database.CreateHmiContext();
        var screen = await InsertScreenAsync(context, projectId);

        context.HmiScreenVersions.Add(CreateVersion(screen.Id, 7, "DRAFT"));
        await context.SaveChangesAsync();
        context.HmiScreenVersions.Add(CreateVersion(screen.Id, 7, "ARCHIVED",
            DateTimeOffset.UtcNow));

        await Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync());
    }

    [Fact]
    public async Task Publish_twice_succeeds_and_archives_previous_version()
    {
        var projectId = await InsertProjectAsync();
        var screen = HmiScreen.Create(projectId, "Glavni", 1280, 720, "eng-1", Now);
        await using (var context = _database.CreateHmiContext())
        {
            await NewRepo(context).AddScreenAsync(screen);
        }

        await Mutate(projectId, screen.Id,
            current => current.SaveDraft(Def("a"), current.EditVersion, "eng-1", Now));
        await Mutate(projectId, screen.Id,
            current => current.Publish(current.EditVersion, "adm-1", Now));
        await Mutate(projectId, screen.Id,
            current => current.SaveDraft(Def("b"), current.EditVersion, "eng-1", Now));
        await Mutate(projectId, screen.Id,
            current => current.Publish(current.EditVersion, "adm-1", Now));

        await using var readContext = _database.CreateHmiContext();
        var reloaded = await NewRepo(readContext).GetScreenAsync(projectId, screen.Id);
        Assert.NotNull(reloaded);
        Assert.Equal(2, reloaded.Versions.Count);
        Assert.Equal(2, reloaded.Published!.VersionNumber);
        Assert.Equal(ScreenState.Archived, reloaded.Versions[0].State);
        Assert.Null(reloaded.Draft);

        var published = await NewRepo(readContext).GetPublishedVersionAsync(projectId, screen.Id);
        Assert.NotNull(published);
        Assert.Equal(2, published.VersionNumber);
    }

    [Fact]
    public async Task Repository_round_trips_definition_through_jsonb()
    {
        var projectId = await InsertProjectAsync();
        var screen = HmiScreen.Create(projectId, "JSON round-trip", 800, 600, "eng-1", Now);
        await using (var context = _database.CreateHmiContext())
        {
            await NewRepo(context).AddScreenAsync(screen);
        }

        using var labelJson = JsonDocument.Parse("\"P-01\"");
        using var extensionJson = JsonDocument.Parse("""{"source":"test"}""");
        await Mutate(projectId, screen.Id, current =>
            current.SaveDraft(new ScreenDefinition
            {
                SchemaVersion = "1.0",
                Elements =
                {
                    new ScreenElement
                    {
                        ElementId = "pump-1",
                        Kind = "pump",
                        W = 80,
                        H = 80,
                        Properties = new Dictionary<string, JsonElement>
                        {
                            ["label"] = labelJson.RootElement.Clone()
                        },
                        ExtensionData = new Dictionary<string, JsonElement>
                        {
                            ["vendorData"] = extensionJson.RootElement.Clone()
                        }
                    }
                }
            }, current.EditVersion, "eng-1", Now));

        await using var readContext = _database.CreateHmiContext();
        var reloaded = await NewRepo(readContext).GetScreenAsync(projectId, screen.Id);

        Assert.NotNull(reloaded?.Draft);
        var element = Assert.Single(reloaded.Draft.Definition.Elements);
        Assert.Equal("P-01", element.Properties["label"].GetString());
        Assert.Equal("test", element.ExtensionData!["vendorData"].GetProperty("source").GetString());
    }

    [Fact]
    public async Task Get_by_project_and_name_returns_only_the_matching_project_screen()
    {
        var projectId = await InsertProjectAsync();
        var otherProjectId = await InsertProjectAsync();
        var matching = HmiScreen.Create(projectId, "Main", 800, 600, "eng-1", Now);
        var other = HmiScreen.Create(otherProjectId, "Main", 800, 600, "eng-1", Now);

        await using (var context = _database.CreateHmiContext())
        {
            var repository = NewRepo(context);
            await repository.AddScreenAsync(matching);
            await repository.AddScreenAsync(other);
        }

        await using var readContext = _database.CreateHmiContext();
        var repositoryForRead = NewRepo(readContext);
        var found = await repositoryForRead.GetByProjectAndNameAsync(projectId, "Main");
        var hidden = await repositoryForRead.GetByProjectAndNameAsync(Guid.NewGuid(), "Main");

        Assert.NotNull(found);
        Assert.Equal(matching.Id, found.Id);
        Assert.Null(hidden);
    }

    [Fact]
    public async Task List_by_project_returns_only_that_projects_screens_in_name_order()
    {
        var projectId = await InsertProjectAsync();
        var otherProjectId = await InsertProjectAsync();
        await using (var context = _database.CreateHmiContext())
        {
            var repository = NewRepo(context);
            await repository.AddScreenAsync(HmiScreen.Create(projectId, "Zulu", 800, 600, "eng-1", Now));
            await repository.AddScreenAsync(HmiScreen.Create(projectId, "Alpha", 800, 600, "eng-1", Now));
            await repository.AddScreenAsync(HmiScreen.Create(otherProjectId, "Hidden", 800, 600, "eng-1", Now));
        }

        await using var readContext = _database.CreateHmiContext();
        var screens = await NewRepo(readContext).ListByProjectAsync(projectId);

        Assert.Equal(new[] { "Alpha", "Zulu" }, screens.Select(screen => screen.Name));
    }

    [Fact]
    public async Task Published_version_is_not_visible_through_another_project_id()
    {
        var projectId = await InsertProjectAsync();
        var screen = HmiScreen.Create(projectId, "Main", 800, 600, "eng-1", Now);
        await using (var context = _database.CreateHmiContext())
        {
            await NewRepo(context).AddScreenAsync(screen);
        }

        await Mutate(projectId, screen.Id,
            current => current.SaveDraft(Def("pump"), current.EditVersion, "eng-1", Now));
        await Mutate(projectId, screen.Id,
            current => current.Publish(current.EditVersion, "admin-1", Now.AddMinutes(1)));

        await using var readContext = _database.CreateHmiContext();
        var repository = NewRepo(readContext);
        Assert.Null(await repository.GetPublishedVersionAsync(Guid.NewGuid(), screen.Id));
        Assert.NotNull(await repository.GetPublishedVersionAsync(projectId, screen.Id));
    }

    [Fact]
    public async Task Unit_of_work_rolls_back_changes_when_work_fails()
    {
        var projectId = await InsertProjectAsync();
        var screen = CreateScreen(projectId, "Before");
        await using (var seedContext = _database.CreateHmiContext())
        {
            seedContext.HmiScreens.Add(screen);
            await seedContext.SaveChangesAsync();
        }

        await using (var context = _database.CreateHmiContext())
        {
            var unitOfWork = new HmiUnitOfWork(context);
            var tracked = await context.HmiScreens.SingleAsync(row => row.Id == screen.Id);

            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                unitOfWork.ExecuteInTransactionAsync(async cancellationToken =>
                {
                    tracked.Name = "After";
                    await context.SaveChangesAsync(cancellationToken);
                    throw new InvalidOperationException("Force transaction rollback.");
                }));
        }

        await using var verifyContext = _database.CreateHmiContext();
        var stored = await verifyContext.HmiScreens.SingleAsync(row => row.Id == screen.Id);
        Assert.Equal("Before", stored.Name);
    }

    [Fact]
    public async Task Parallel_edits_make_the_second_writer_get_concurrency_exception()
    {
        var projectId = await InsertProjectAsync();
        var screen = HmiScreen.Create(projectId, "Glavni", 1280, 720, "eng-1", Now);
        await using (var context = _database.CreateHmiContext())
        {
            await NewRepo(context).AddScreenAsync(screen);
        }

        await using var contextA = _database.CreateHmiContext();
        await using var contextB = _database.CreateHmiContext();
        var repoA = NewRepo(contextA);
        var repoB = NewRepo(contextB);
        var a = await repoA.GetScreenAsync(projectId, screen.Id);
        var b = await repoB.GetScreenAsync(projectId, screen.Id);
        Assert.NotNull(a);
        Assert.NotNull(b);
        var expected = a.EditVersion;

        a.SaveDraft(Def("a"), expected, "eng-1", Now);
        b.SaveDraft(Def("b"), expected, "eng-2", Now);

        await repoA.UpdateScreenAsync(a, expected);
        var exception = await Assert.ThrowsAsync<HmiConcurrencyException>(
            () => repoB.UpdateScreenAsync(b, expected));

        Assert.Equal(expected, exception.ExpectedEditVersion);
        var stored = await repoA.GetScreenAsync(projectId, screen.Id);
        Assert.NotNull(stored);
        Assert.Equal("a", stored.Draft!.Definition.Elements[0].ElementId);
    }

    [Fact]
    public async Task Add_with_duplicate_name_throws_duplicate_name_exception()
    {
        var projectId = await InsertProjectAsync();
        var first = HmiScreen.Create(projectId, "Isti naziv", 800, 600, "eng-1", Now);
        await using (var context = _database.CreateHmiContext())
        {
            await NewRepo(context).AddScreenAsync(first);
        }

        await using var duplicateContext = _database.CreateHmiContext();
        var duplicate = HmiScreen.Create(projectId, "Isti naziv", 800, 600, "eng-1", Now);
        await Assert.ThrowsAsync<HmiDuplicateScreenNameException>(
            () => NewRepo(duplicateContext).AddScreenAsync(duplicate));
    }

    [Fact]
    public async Task Get_with_wrong_project_id_returns_null()
    {
        var projectId = await InsertProjectAsync();
        var screen = HmiScreen.Create(projectId, "Glavni", 800, 600, "eng-1", Now);
        await using var context = _database.CreateHmiContext();
        var repository = NewRepo(context);
        await repository.AddScreenAsync(screen);

        Assert.Null(await repository.GetScreenAsync(Guid.NewGuid(), screen.Id));
    }

    [Fact]
    public async Task Hmi_migration_drops_and_recreates_tables()
    {
        await using var context = _database.CreateHmiContext();

        var migrator = context.Database.GetService<IMigrator>();
        await migrator.MigrateAsync("0", CancellationToken.None);
        await using (var connection = _database.CreateConnection())
        await using (var command = connection.CreateCommand())
        {
            command.CommandText = "SELECT to_regclass('hmi_screens'), to_regclass('hmi_screen_versions')";
            await using var reader = await command.ExecuteReaderAsync();
            Assert.True(await reader.ReadAsync());
            Assert.True(reader.IsDBNull(0));
            Assert.True(reader.IsDBNull(1));
        }

        await context.Database.MigrateAsync();
        await using (var connection = _database.CreateConnection())
        await using (var command = connection.CreateCommand())
        {
            command.CommandText = "SELECT to_regclass('hmi_screens'), to_regclass('hmi_screen_versions')";
            await using var reader = await command.ExecuteReaderAsync();
            Assert.True(await reader.ReadAsync());
            Assert.False(reader.IsDBNull(0));
            Assert.False(reader.IsDBNull(1));
        }
    }

    private async Task<Guid> InsertProjectAsync()
    {
        var projectId = Guid.NewGuid();
        await using var connection = _database.CreateConnection();
        await using var command = connection.CreateCommand();
        command.CommandText =
            """
            INSERT INTO projects
                (id, name, config_version, status, owner_id, created_at, updated_at)
            VALUES
                (@id, @name, 1, 'ACTIVE', 'hmi-test', now(), now())
            """;
        command.Parameters.AddWithValue("id", projectId);
        command.Parameters.AddWithValue("name", "HMI " + projectId);
        await command.ExecuteNonQueryAsync();
        return projectId;
    }

    private HmiDbContext NewContext() => _database.CreateHmiContext();

    private static HmiRepository NewRepo(HmiDbContext context) =>
        new(context, new HmiUnitOfWork(context));

    private async Task Mutate(Guid projectId, Guid screenId, Action<HmiScreen> change)
    {
        await using var context = NewContext();
        var repository = NewRepo(context);
        var screen = await repository.GetScreenAsync(projectId, screenId);
        Assert.NotNull(screen);
        var expectedEditVersion = screen.EditVersion;
        change(screen);
        await repository.UpdateScreenAsync(screen, expectedEditVersion);
    }

    private static ScreenDefinition Def(string elementId) => new()
    {
        SchemaVersion = "1.0",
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

    private static async Task<HmiScreenEntity> InsertScreenAsync(HmiDbContext context, Guid projectId)
    {
        var screen = CreateScreen(projectId, "Screen " + Guid.NewGuid());
        context.HmiScreens.Add(screen);
        await context.SaveChangesAsync();
        return screen;
    }

    private async Task AssertScreenConstraintViolationAsync(
        Action<HmiScreenEntity> mutate,
        string expectedConstraint)
    {
        var projectId = await InsertProjectAsync();
        await using var context = _database.CreateHmiContext();
        var screen = CreateScreen(projectId, "Constraint " + Guid.NewGuid());
        mutate(screen);
        context.HmiScreens.Add(screen);

        var exception = await Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync());

        var postgresException = Assert.IsType<PostgresException>(exception.InnerException);
        Assert.Equal(expectedConstraint, postgresException.ConstraintName);
    }

    private static HmiScreenEntity CreateScreen(Guid projectId, string name) => new()
    {
        Id = Guid.NewGuid(),
        ProjectId = projectId,
        Name = name,
        Width = 1920,
        Height = 1080,
        EditVersion = 1,
        CreatedBy = "hmi-test",
        CreatedAt = DateTimeOffset.UtcNow,
        UpdatedAt = DateTimeOffset.UtcNow
    };

    private static HmiScreenVersionEntity CreateVersion(
        Guid screenId,
        int versionNumber,
        string state,
        DateTimeOffset? publishedAt = null)
    {
        var isPublished = state is "PUBLISHED" or "ARCHIVED";
        return new HmiScreenVersionEntity
        {
            Id = Guid.NewGuid(),
            ScreenId = screenId,
            VersionNumber = versionNumber,
            State = state,
            SchemaVersion = "1.0",
            DefinitionJson = """{"schemaVersion":"1.0","elements":[]}""",
            CreatedBy = "hmi-test",
            CreatedAt = DateTimeOffset.UtcNow,
            PublishedBy = isPublished ? "hmi-test" : null,
            PublishedAt = isPublished ? publishedAt ?? DateTimeOffset.UtcNow : null
        };
    }
}
