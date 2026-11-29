using ScadaLattice.Domain.Project;
using ScadaLattice.ProjectTests.Support;

namespace ScadaLattice.ProjectTests.Domain;

public class ScadaProjectTests
{
    private static readonly DateTimeOffset CreatedAt = ProjectExamples.CreatedAt;

    [Fact]
    public void Create_trims_the_name_and_starts_at_version_1()
    {
        var id = Guid.NewGuid();
        var project = ScadaProject.Create(
            id,
            "  Postrojenje A  ",
            "  owner-1  ",
            " owner-1 ",
            CreatedAt,
            ProjectConfigChangeReason.Created);

        Assert.Equal(id, project.Id);
        Assert.Equal("Postrojenje A", project.Name);
        Assert.Equal(ProjectConfigVersions.Initial, project.ConfigVersion);
        Assert.Equal(ProjectStatus.Active, project.Status);
        Assert.Equal("owner-1", project.Ownership.UserId);
        Assert.Equal(CreatedAt, project.CreatedAt);
        Assert.Equal(CreatedAt, project.UpdatedAt);

        var version = Assert.Single(project.Versions);
        Assert.Equal(ProjectConfigVersions.Initial, version.Version);
        Assert.Equal("owner-1", version.ChangedBy);
        Assert.Equal(CreatedAt, version.OccurredAt);
        Assert.Equal(ProjectConfigChangeReason.Created, version.Reason);
    }

    [Theory]
    [InlineData(ProjectConfigChangeReason.Imported)]
    [InlineData(ProjectConfigChangeReason.Copied)]
    public void Create_accepts_import_and_copy_as_the_first_version(ProjectConfigChangeReason origin)
    {
        var project = ProjectExamples.Create(origin: origin);

        Assert.Equal(origin, Assert.Single(project.Versions).Reason);
    }

    [Fact]
    public void Create_rejects_config_changed_as_the_origin()
    {
        var exception = Assert.Throws<InvalidProjectStateException>(() =>
            ProjectExamples.Create(origin: ProjectConfigChangeReason.ConfigChanged));

        Assert.Equal(InvalidProjectStateException.ErrorCode, exception.Code);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_rejects_a_missing_name(string? name)
    {
        var exception = Assert.Throws<InvalidProjectNameException>(() =>
            ProjectExamples.Create(name: name!));

        Assert.Equal(ProjectNameViolation.Missing, exception.Violation);
        Assert.Equal(InvalidProjectNameException.ErrorCode, exception.Code);
    }

    [Fact]
    public void Create_rejects_a_name_shorter_than_three_characters()
    {
        var exception = Assert.Throws<InvalidProjectNameException>(() => ProjectExamples.Create(name: "  ab  "));

        Assert.Equal(ProjectNameViolation.TooShort, exception.Violation);
        Assert.Equal(2, exception.Length);
    }

    [Fact]
    public void Create_accepts_three_characters_and_one_hundred_characters()
    {
        Assert.Equal("Šuma", ProjectExamples.Create(name: " Šuma ").Name);
        Assert.Equal(3, ProjectExamples.Create(name: "A-1").Name.Length);
        Assert.Equal(100, ProjectExamples.Create(name: new string('a', 100)).Name.Length);
    }

    [Fact]
    public void Create_counts_unicode_scalar_values_not_utf16_code_units()
    {
        var name = new string('a', 99) + "😀";

        Assert.Equal(101, name.Length);
        Assert.Equal(100, ProjectNameRules.CharacterCount(name));
        Assert.Equal(name, ProjectExamples.Create(name: name).Name);
    }

    [Fact]
    public void Create_rejects_a_name_longer_than_one_hundred_characters()
    {
        var exception = Assert.Throws<InvalidProjectNameException>(() =>
            ProjectExamples.Create(name: new string('a', 101)));

        Assert.Equal(ProjectNameViolation.TooLong, exception.Violation);
        Assert.Equal(101, exception.Length);
    }

    [Fact]
    public void Create_rejects_control_characters_in_the_name()
    {
        var exception = Assert.Throws<InvalidProjectNameException>(() => ProjectExamples.Create(name: "Postrojenje\nA"));

        Assert.Equal(ProjectNameViolation.ContainsControlCharacter, exception.Violation);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_rejects_a_missing_owner(string ownerId)
    {
        var exception = Assert.Throws<InvalidExternalUserIdException>(() => ProjectExamples.Create(ownerId: ownerId));

        Assert.Equal(InvalidExternalUserIdException.ErrorCode, exception.Code);
    }

    [Fact]
    public void Create_rejects_an_empty_id_and_a_non_utc_timestamp()
    {
        Assert.Throws<InvalidProjectStateException>(() =>
            ProjectExamples.Create(id: Guid.Empty));

        var local = new DateTimeOffset(2026, 10, 8, 14, 0, 0, TimeSpan.FromHours(2));
        var exception = Assert.Throws<InvalidProjectStateException>(() =>
            ProjectExamples.Create(createdAt: local));

        Assert.Equal(InvalidProjectStateException.ErrorCode, exception.Code);
    }

    [Fact]
    public void Configuration_version_grows_by_exactly_one()
    {
        var project = ProjectExamples.Create();

        project.RecordConfigurationChange(1, "engineer-1", CreatedAt.AddMinutes(5));
        project.RecordConfigurationChange(2, "engineer-2", CreatedAt.AddMinutes(6));

        Assert.Equal(3, project.ConfigVersion);
        Assert.Equal(CreatedAt, project.CreatedAt);
        Assert.Equal(CreatedAt.AddMinutes(6), project.UpdatedAt);
        Assert.Equal("Postrojenje A", project.Name);
        Assert.Equal(ProjectStatus.Active, project.Status);
        Assert.Equal(
            new[]
            {
                ProjectConfigChangeReason.Created,
                ProjectConfigChangeReason.ConfigChanged,
                ProjectConfigChangeReason.ConfigChanged
            },
            project.Versions.Select(version => version.Reason).ToArray());
        Assert.Equal("engineer-2", project.Versions[2].ChangedBy);
    }

    [Fact]
    public void Configuration_change_with_a_stale_version_does_not_mutate_the_project()
    {
        var project = ProjectExamples.Create();
        project.RecordConfigurationChange(1, "engineer-1", CreatedAt);

        var exception = Assert.Throws<ProjectVersionConflictException>(() =>
            project.RecordConfigurationChange(1, "engineer-2", CreatedAt.AddMinutes(1)));

        Assert.Equal(project.Id, exception.ProjectId);
        Assert.Equal(1, exception.ExpectedConfigVersion);
        Assert.Equal(2, exception.ActualConfigVersion);
        Assert.Equal(ProjectVersionConflictException.ErrorCode, exception.Code);
        Assert.Equal(2, project.ConfigVersion);
        Assert.Equal(2, project.Versions.Count);
        Assert.Equal("engineer-1", project.Versions[1].ChangedBy);
    }

    [Fact]
    public void Configuration_change_rejects_an_earlier_timestamp_without_mutating()
    {
        var project = ProjectExamples.Create();

        Assert.Throws<InvalidProjectStateException>(() =>
            project.RecordConfigurationChange(1, "engineer-1", CreatedAt.AddMinutes(-1)));

        Assert.Equal(1, project.ConfigVersion);
        Assert.Single(project.Versions);
    }

    [Fact]
    public void Configuration_change_rejects_an_empty_actor_without_mutating()
    {
        var project = ProjectExamples.Create();

        Assert.Throws<InvalidExternalUserIdException>(() =>
            project.RecordConfigurationChange(1, "  ", CreatedAt));

        Assert.Equal(1, project.ConfigVersion);
    }

    [Fact]
    public void Domain_assembly_does_not_reference_a_database_or_web_stack()
    {
        var names = typeof(ScadaProject).Assembly
            .GetReferencedAssemblies()
            .Select(assembly => assembly.Name)
            .ToArray();

        Assert.DoesNotContain(names, name => name!.Contains("EntityFramework", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(names, name => name!.Contains("Npgsql", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(names, name => name!.Contains("AspNetCore", StringComparison.OrdinalIgnoreCase));
        Assert.Equal("ScadaLattice.Domain", typeof(ScadaProject).Assembly.GetName().Name);
    }
}
