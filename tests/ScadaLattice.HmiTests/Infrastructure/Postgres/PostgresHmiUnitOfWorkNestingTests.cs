using ScadaLattice.Domain.HMI;
using ScadaLattice.Infrastructure.HMI.Postgres;
using ScadaLattice.Infrastructure.HMI.Postgres.Repository;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace ScadaLattice.HmiTests.Infrastructure.Postgres
{
    [Collection("Postgres HMI")]
    public sealed class PostgresHmiUnitOfWorkNestingTests
    {
        private static readonly DateTimeOffset Now = new(2026, 10, 8, 12, 0, 0, TimeSpan.Zero);

        private readonly PostgresHmiDatabase _database;

        public PostgresHmiUnitOfWorkNestingTests(PostgresHmiDatabase database)
        {
            _database = database;
        }

        [Fact]
        public async Task Pre_cancelled_token_prevents_work_from_starting()
        {
            using var cancellation = new CancellationTokenSource();
            cancellation.Cancel();
            var workStarted = false;

            await using var context = _database.CreateHmiContext();
            var unitOfWork = new HmiUnitOfWork(context);

            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                unitOfWork.ExecuteInTransactionAsync(_ =>
                {
                    workStarted = true;
                    return Task.CompletedTask;
                }, cancellation.Token));

            Assert.False(workStarted);
        }

        [Fact]
        public async Task Update_inside_an_outer_transaction_is_committed_with_it()
        {
            var (projectId, screenId) = await SeedScreenAsync();

            await using (var context = _database.CreateHmiContext())
            {
                var unitOfWork = new HmiUnitOfWork(context);
                var repository = new HmiRepository(context, unitOfWork);

                await unitOfWork.ExecuteInTransactionAsync(async ct =>
                {
                    var screen = (await repository.GetScreenAsync(projectId, screenId, ct))!;
                    var expected = screen.EditVersion;
                    screen.SaveDraft(Definition("a"), expected, "eng-1", Now);
                    await repository.UpdateScreenAsync(screen, expected, ct);
                });
            }

            var stored = await LoadAsync(projectId, screenId);
            Assert.NotNull(stored.Draft);
        }

        [Fact]
        public async Task Failure_after_update_rolls_back_the_screen_change()
        {
            var (projectId, screenId) = await SeedScreenAsync();
            var versionBefore = (await LoadAsync(projectId, screenId)).EditVersion;

            await using (var context = _database.CreateHmiContext())
            {
                var unitOfWork = new HmiUnitOfWork(context);
                var repository = new HmiRepository(context, unitOfWork);

                await Assert.ThrowsAsync<InvalidOperationException>(() =>
                    unitOfWork.ExecuteInTransactionAsync(async ct =>
                    {
                        var screen = (await repository.GetScreenAsync(projectId, screenId, ct))!;
                        var expected = screen.EditVersion;
                        screen.SaveDraft(Definition("a"), expected, "eng-1", Now);
                        await repository.UpdateScreenAsync(screen, expected, ct);
                        throw new InvalidOperationException("audit pao");
                    }));
            }

            var stored = await LoadAsync(projectId, screenId);
            Assert.Null(stored.Draft);
            Assert.Equal(versionBefore, stored.EditVersion);
        }

        private async Task<(Guid ProjectId, Guid ScreenId)> SeedScreenAsync()
        {
            var projectId = await PostgresTestProjects.InsertAsync(_database);
            var screen = HmiScreen.Create(projectId, "Main", 1280, 720, "eng-1", Now);

            await using var context = _database.CreateHmiContext();
            await new HmiRepository(context, new HmiUnitOfWork(context)).AddScreenAsync(screen);
            return (projectId, screen.Id);
        }

        private async Task<HmiScreen> LoadAsync(Guid projectId, Guid screenId)
        {
            await using var context = _database.CreateHmiContext();
            var repository = new HmiRepository(context, new HmiUnitOfWork(context));
            return (await repository.GetScreenAsync(projectId, screenId))!;
        }

        private static ScreenDefinition Definition(string elementId) => new()
        {
            SchemaVersion = ScreenDefinitionValidator.SupportedSchemaVersion,
            Elements = { new ScreenElement { ElementId = elementId, Kind = "pump", W = 80, H = 80 } }
        };
    }
}
