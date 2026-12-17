using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using System.Text.Json;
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

[CollectionDefinition("Postgres HMI")]
public sealed class PostgresHmiCollection : ICollectionFixture<PostgresHmiDatabase>
{
}

// pokriva ograničenja baze, strani ključ, JSONB, migracije i stvarni rollback.
[Collection("Postgres HMI")]
public sealed class PostgresHmiRepositoryTests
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

        await AssertConstraintViolationAsync(
            () => context.SaveChangesAsync(),
            "ux_one_draft_per_screen");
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

        await AssertConstraintViolationAsync(
            () => context.SaveChangesAsync(),
            "ux_one_published_per_screen");
    }

    [Fact]
    public async Task Invalid_state_is_rejected_by_a_database_check_constraint()
    {
        var projectId = await InsertProjectAsync();
        await using var context = _database.CreateHmiContext();
        var screen = await InsertScreenAsync(context, projectId);

        context.HmiScreenVersions.Add(CreateVersion(screen.Id, 1, "INVALID"));

        var exception = await Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync());
        var postgresException = Assert.IsType<PostgresException>(exception.InnerException);

        Assert.Equal(PostgresErrorCodes.CheckViolation, postgresException.SqlState);
        Assert.Contains(
            postgresException.ConstraintName,
            new[] { "ck_hmi_screen_versions_state", "ck_hmi_screen_versions_published_pair" });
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

        await AssertConstraintViolationAsync(
            () => context.SaveChangesAsync(),
            "uq_hmi_screen_versions_screen_id_version_number");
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

    private static async Task AssertConstraintViolationAsync(
        Func<Task> operation,
        string expectedConstraint)
    {
        var exception = await Assert.ThrowsAsync<DbUpdateException>(operation);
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
