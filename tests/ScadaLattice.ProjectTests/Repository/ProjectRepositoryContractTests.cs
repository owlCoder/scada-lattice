using ScadaLattice.Domain.Project;
using ScadaLattice.ProjectTests.Support;

namespace ScadaLattice.ProjectTests.Repository;

public abstract class ProjectRepositoryContractTests : ProjectRepositoryContract
{
    [Fact]
    public async Task Save_and_get_round_trip_keeps_identity_version_and_history()
    {
        var name = new string('a', 99) + "😀";
        var project = ProjectExamples.Create(name: "  " + name + "  ", ownerId: " owner-1 ", actorId: "actor-1");

        await Repository.SaveAsync(project, ProjectConfigVersions.NotStored);

        var stored = await Repository.GetAsync(project.Id);
        Assert.NotNull(stored);
        Assert.NotSame(project, stored);
        Assert.Equal(project.Id, stored.Id);
        Assert.Equal(name, stored.Name);
        Assert.Equal(1, stored.ConfigVersion);
        Assert.Equal(ProjectStatus.Active, stored.Status);
        Assert.Equal("owner-1", stored.Ownership.UserId);
        Assert.Equal(ProjectExamples.CreatedAt, stored.CreatedAt);
        Assert.Equal(ProjectExamples.CreatedAt, stored.UpdatedAt);
        var version = Assert.Single(stored.Versions);
        Assert.Equal(ProjectConfigChangeReason.Created, version.Reason);
        Assert.Equal("actor-1", version.ChangedBy);
    }

    [Fact]
    public async Task Get_returns_null_when_the_project_does_not_exist()
    {
        Assert.Null(await Repository.GetAsync(Guid.NewGuid()));
    }

    [Fact]
    public async Task Get_rejects_an_empty_id()
    {
        var exception = await Record.ExceptionAsync(() => Repository.GetAsync(Guid.Empty));

        Assert.IsType<InvalidProjectStateException>(exception);
    }

    [Fact]
    public async Task List_orders_by_creation_time_then_id()
    {
        var laterId = Guid.Parse("00000000-0000-0000-0000-000000000002");
        var earlierId = Guid.Parse("00000000-0000-0000-0000-000000000001");
        var later = ProjectExamples.Create(name: "Kasniji projekat", id: laterId, createdAt: ProjectExamples.CreatedAt.AddHours(2));
        var earlier = ProjectExamples.Create(name: "Raniji projekat", id: earlierId, createdAt: ProjectExamples.CreatedAt);
        var sameTimeHigherId = ProjectExamples.Create(
            name: "Isti trenutak",
            id: Guid.Parse("00000000-0000-0000-0000-000000000003"),
            createdAt: ProjectExamples.CreatedAt);

        await Repository.SaveAsync(later, ProjectConfigVersions.NotStored);
        await Repository.SaveAsync(sameTimeHigherId, ProjectConfigVersions.NotStored);
        await Repository.SaveAsync(earlier, ProjectConfigVersions.NotStored);

        var ids = (await Repository.ListAsync()).Select(project => project.Id).ToArray();

        Assert.Equal(new[] { earlierId, sameTimeHigherId.Id, laterId }, ids);
    }

    [Fact]
    public async Task Name_is_unique_per_owner()
    {
        await Repository.SaveAsync(
            ProjectExamples.Create(name: "Postrojenje A", ownerId: "owner-1"),
            ProjectConfigVersions.NotStored);
        await Repository.SaveAsync(
            ProjectExamples.Create(name: "Postrojenje A", ownerId: "owner-2"),
            ProjectConfigVersions.NotStored);

        var duplicate = ProjectExamples.Create(name: "  Postrojenje A  ", ownerId: " owner-1 ");
        var exception = await Assert.ThrowsAsync<DuplicateProjectNameException>(() =>
            Repository.SaveAsync(duplicate, ProjectConfigVersions.NotStored));

        Assert.Equal("owner-1", exception.OwnerId);
        Assert.Equal("Postrojenje A", exception.Name);
        Assert.Equal(2, (await Repository.ListAsync()).Count);
        Assert.True(await Repository.ExistsByNameAsync("owner-1", "Postrojenje A"));
        Assert.True(await Repository.ExistsByNameAsync("  owner-1 ", "  Postrojenje A  "));
        Assert.False(await Repository.ExistsByNameAsync("owner-1", "Postrojenje B"));
        Assert.False(await Repository.ExistsByNameAsync("owner-3", "Postrojenje A"));
    }

    [Fact]
    public async Task ExistsByName_rejects_an_invalid_name()
    {
        var exception = await Record.ExceptionAsync(() => Repository.ExistsByNameAsync("owner-1", "ab"));

        Assert.IsType<InvalidProjectNameException>(exception);
    }

    [Fact]
    public async Task Save_with_a_stale_version_writes_nothing()
    {
        var project = ProjectExamples.Create();
        await Repository.SaveAsync(project, ProjectConfigVersions.NotStored);

        var winner = (await Repository.GetAsync(project.Id))!;
        var loser = (await Repository.GetAsync(project.Id))!;
        winner.RecordConfigurationChange(1, "editor-a", ProjectExamples.CreatedAt.AddMinutes(1));
        loser.RecordConfigurationChange(1, "editor-b", ProjectExamples.CreatedAt.AddMinutes(2));
        await Repository.SaveAsync(winner, ProjectConfigVersions.Initial);

        var exception = await Assert.ThrowsAsync<ProjectVersionConflictException>(() =>
            Repository.SaveAsync(loser, ProjectConfigVersions.Initial));

        Assert.Equal(1, exception.ExpectedConfigVersion);
        Assert.Equal(2, exception.ActualConfigVersion);

        var stored = (await Repository.GetAsync(project.Id))!;
        Assert.Equal(2, stored.ConfigVersion);
        Assert.Equal(2, stored.Versions.Count);
        Assert.Equal("editor-a", stored.Versions[1].ChangedBy);
        Assert.Equal(ProjectExamples.CreatedAt, stored.Versions[0].OccurredAt);
    }

    [Fact]
    public async Task Save_appends_one_history_row_and_keeps_the_previous_one()
    {
        var project = ProjectExamples.Create(origin: ProjectConfigChangeReason.Imported);
        await Repository.SaveAsync(project, ProjectConfigVersions.NotStored);

        var loaded = (await Repository.GetAsync(project.Id))!;
        loaded.RecordConfigurationChange(1, "engineer-9", ProjectExamples.CreatedAt.AddMinutes(3));
        await Repository.SaveAsync(loaded, ProjectConfigVersions.Initial);

        var stored = (await Repository.GetAsync(project.Id))!;
        Assert.Equal(2, stored.ConfigVersion);
        Assert.Equal(ProjectConfigChangeReason.Imported, stored.Versions[0].Reason);
        Assert.Equal(ProjectConfigChangeReason.ConfigChanged, stored.Versions[1].Reason);
        Assert.Equal("engineer-9", stored.Versions[1].ChangedBy);
        Assert.Equal(ProjectExamples.CreatedAt.AddMinutes(3), stored.UpdatedAt);
        Assert.Equal(ProjectExamples.CreatedAt, stored.CreatedAt);
    }

    [Fact]
    public async Task Updating_a_missing_project_reports_not_found()
    {
        var project = ProjectExamples.Create();
        project.RecordConfigurationChange(1, "engineer-1", ProjectExamples.CreatedAt.AddMinutes(1));

        var exception = await Assert.ThrowsAsync<ProjectNotFoundException>(() =>
            Repository.SaveAsync(project, ProjectConfigVersions.Initial));

        Assert.Equal(project.Id, exception.ProjectId);
        Assert.Empty(await Repository.ListAsync());
    }

    [Fact]
    public async Task Changing_a_loaded_copy_does_not_change_the_stored_project()
    {
        var project = ProjectExamples.Create();
        await Repository.SaveAsync(project, ProjectConfigVersions.NotStored);
        var loaded = (await Repository.GetAsync(project.Id))!;
        loaded.RecordConfigurationChange(1, "engineer-1", ProjectExamples.CreatedAt.AddMinutes(1));

        var stored = (await Repository.GetAsync(project.Id))!;

        Assert.Equal(1, stored.ConfigVersion);
        Assert.Single(stored.Versions);
    }

    [Fact]
    public async Task Two_simultaneous_updates_of_the_same_version_allow_only_one()
    {
        var project = ProjectExamples.Create();
        await Repository.SaveAsync(project, ProjectConfigVersions.NotStored);

        var left = (await Repository.GetAsync(project.Id))!;
        var right = (await SecondRepository.GetAsync(project.Id))!;
        var at = ProjectExamples.CreatedAt.AddMinutes(1);
        left.RecordConfigurationChange(1, "editor-a", at);
        right.RecordConfigurationChange(1, "editor-b", at);

        var barrier = new Barrier(2);
        var results = await Task.WhenAll(
            SaveAfterBarrier(Repository, left, barrier),
            SaveAfterBarrier(SecondRepository, right, barrier));

        Assert.Equal(1, results.Count(result => result is null));
        var conflict = Assert.Single(results.OfType<ProjectVersionConflictException>());
        Assert.Equal(project.Id, conflict.ProjectId);
        Assert.Equal(1, conflict.ExpectedConfigVersion);
        Assert.Equal(2, conflict.ActualConfigVersion);

        var stored = (await Repository.GetAsync(project.Id))!;
        Assert.Equal(2, stored.ConfigVersion);
        Assert.Equal(2, stored.Versions.Count);
        Assert.Equal(ProjectConfigChangeReason.ConfigChanged, stored.Versions[1].Reason);
        Assert.Contains(stored.Versions[1].ChangedBy, new[] { "editor-a", "editor-b" });
    }

    [Fact]
    public async Task Unit_of_work_commits_every_save()
    {
        var first = ProjectExamples.Create(name: "Prvi projekat");
        var second = ProjectExamples.Create(name: "Drugi projekat");

        await UnitOfWork.ExecuteAsync(async cancellationToken =>
        {
            await Repository.SaveAsync(first, ProjectConfigVersions.NotStored, cancellationToken);
            await Repository.SaveAsync(second, ProjectConfigVersions.NotStored, cancellationToken);
        });

        Assert.NotNull(await Repository.GetAsync(first.Id));
        Assert.NotNull(await Repository.GetAsync(second.Id));
    }

    [Fact]
    public async Task Unit_of_work_rolls_back_inserts_and_version_updates()
    {
        var existing = ProjectExamples.Create(name: "Vec sacuvan");
        await Repository.SaveAsync(existing, ProjectConfigVersions.NotStored);
        var first = ProjectExamples.Create(name: "Uvoz jedan");
        var second = ProjectExamples.Create(name: "Uvoz dva");

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            UnitOfWork.ExecuteAsync(async cancellationToken =>
            {
                var loaded = (await Repository.GetAsync(existing.Id, cancellationToken))!;
                loaded.RecordConfigurationChange(1, "importer", ProjectExamples.CreatedAt.AddMinutes(1));
                await Repository.SaveAsync(loaded, ProjectConfigVersions.Initial, cancellationToken);
                await Repository.SaveAsync(first, ProjectConfigVersions.NotStored, cancellationToken);
                await Repository.SaveAsync(second, ProjectConfigVersions.NotStored, cancellationToken);
                throw new InvalidOperationException("section import failed");
            }));

        var stored = (await Repository.GetAsync(existing.Id))!;
        Assert.Equal(1, stored.ConfigVersion);
        Assert.Single(stored.Versions);
        Assert.Null(await Repository.GetAsync(first.Id));
        Assert.Null(await Repository.GetAsync(second.Id));
        Assert.Single(await Repository.ListAsync());
    }

    [Fact]
    public async Task Unit_of_work_cannot_be_nested()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            UnitOfWork.ExecuteAsync(cancellationToken =>
                UnitOfWork.ExecuteAsync(_ => Task.CompletedTask, cancellationToken)));

        Assert.Empty(await Repository.ListAsync());
    }

    [Fact]
    public async Task Lookup_reports_existence_and_records_a_configuration_change()
    {
        var missingId = Guid.NewGuid();
        Assert.False(await Lookup.ExistsAsync(missingId));
        Assert.Null(await Lookup.GetConfigVersionAsync(missingId));

        var project = ProjectExamples.Create(origin: ProjectConfigChangeReason.Copied);
        await Repository.SaveAsync(project, ProjectConfigVersions.NotStored);

        Assert.True(await Lookup.ExistsAsync(project.Id));
        Assert.Equal(1, await Lookup.GetConfigVersionAsync(project.Id));

        var newVersion = await Lookup.RecordConfigurationChangeAsync(
            project.Id,
            expectedConfigVersion: 1,
            changedBy: "tag-service",
            occurredAtUtc: ProjectExamples.CreatedAt.AddMinutes(4));

        Assert.Equal(2, newVersion);
        Assert.Equal(2, await Lookup.GetConfigVersionAsync(project.Id));
        var stored = (await Repository.GetAsync(project.Id))!;
        Assert.Equal(ProjectConfigChangeReason.Copied, stored.Versions[0].Reason);
        Assert.Equal(ProjectConfigChangeReason.ConfigChanged, stored.Versions[1].Reason);
        Assert.Equal("tag-service", stored.Versions[1].ChangedBy);
    }

    [Fact]
    public async Task Lookup_does_not_write_when_the_project_is_missing_or_the_version_is_stale()
    {
        var missing = await Assert.ThrowsAsync<ProjectNotFoundException>(() =>
            Lookup.RecordConfigurationChangeAsync(Guid.NewGuid(), 1, "tag-service", ProjectExamples.CreatedAt.AddMinutes(1)));
        Assert.Equal(ProjectNotFoundException.ErrorCode, missing.Code);

        var project = ProjectExamples.Create();
        await Repository.SaveAsync(project, ProjectConfigVersions.NotStored);
        await Lookup.RecordConfigurationChangeAsync(
            project.Id,
            1,
            "tag-service",
            ProjectExamples.CreatedAt.AddMinutes(1));

        var conflict = await Assert.ThrowsAsync<ProjectVersionConflictException>(() =>
            Lookup.RecordConfigurationChangeAsync(
                project.Id,
                expectedConfigVersion: 1,
                changedBy: "other-service",
                occurredAtUtc: ProjectExamples.CreatedAt.AddMinutes(2)));

        Assert.Equal(2, conflict.ActualConfigVersion);
        var stored = (await Repository.GetAsync(project.Id))!;
        Assert.Equal(2, stored.ConfigVersion);
        Assert.Equal("tag-service", stored.Versions[1].ChangedBy);
    }

    private static async Task<Exception?> SaveAfterBarrier(
        IProjectRepository repository,
        ScadaProject project,
        Barrier barrier)
    {
        await Task.Yield();
        barrier.SignalAndWait();
        try
        {
            await repository.SaveAsync(project, ProjectConfigVersions.Initial);
            return null;
        }
        catch (ProjectVersionConflictException exception)
        {
            return exception;
        }
    }
}
