using ScadaLattice.Domain.HMI;
using ScadaLattice.Infrastructure.HMI.InMemory;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace ScadaLattice.HmiTests.Infrastructure.InMemory
{
    public sealed class InMemoryHmiUnitOfWorkTests
    {
        private static readonly DateTimeOffset Now = new(2026, 10, 8, 12, 0, 0, TimeSpan.Zero);

        private readonly InMemoryHmiRepository _repository = new();
        private readonly InMemoryHmiUnitOfWork _unitOfWork;

        public InMemoryHmiUnitOfWorkTests()
        {
            _unitOfWork = new InMemoryHmiUnitOfWork(_repository);
        }

        private static HmiScreen NewScreen(Guid projectId, string name = "Main") =>
            HmiScreen.Create(projectId, name, 1280, 720, "engineer-1", Now);

        [Fact]
        public async Task Successful_work_is_kept()
        {
            var projectId = Guid.NewGuid();
            var screen = NewScreen(projectId);

            await _unitOfWork.ExecuteInTransactionAsync(async ct => await _repository.AddScreenAsync(screen, ct));

            Assert.NotNull(await _repository.GetScreenAsync(projectId, screen.Id));
        }

        [Fact]
        public async Task Work_result_is_returned()
        {
            var result = await _unitOfWork.ExecuteInTransactionAsync(_ => Task.FromResult(42));

            Assert.Equal(42, result);
        }

        [Fact]
        public async Task Failure_rolls_back_a_newly_added_screen()
        {
            var projectId = Guid.NewGuid();
            var screen = NewScreen(projectId);

            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                _unitOfWork.ExecuteInTransactionAsync(async ct =>
                {
                    await _repository.AddScreenAsync(screen, ct);
                    throw new InvalidOperationException("audit pao");
                }));

            Assert.Null(await _repository.GetScreenAsync(projectId, screen.Id));
        }

        [Fact]
        public async Task Failure_rolls_back_an_update_of_an_existing_screen()
        {
            var projectId = Guid.NewGuid();
            var screen = NewScreen(projectId);
            await _repository.AddScreenAsync(screen);
            var versionBefore = screen.EditVersion;

            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                _unitOfWork.ExecuteInTransactionAsync(async ct =>
                {
                    var loaded = (await _repository.GetScreenAsync(projectId, screen.Id, ct))!;
                    loaded.SaveDraft(Definition(), loaded.EditVersion, "engineer-1", Now);
                    await _repository.UpdateScreenAsync(loaded, versionBefore, ct);
                    throw new InvalidOperationException("audit pao");
                }));

            var stored = (await _repository.GetScreenAsync(projectId, screen.Id))!;
            Assert.Null(stored.Draft);
            Assert.Equal(versionBefore, stored.EditVersion);
        }

        [Fact]
        public async Task Original_exception_is_propagated_unchanged()
        {
            var original = new InvalidOperationException("izvorna greška");

            var thrown = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                _unitOfWork.ExecuteInTransactionAsync(_ => throw original));

            Assert.Same(original, thrown);
        }

        [Fact]
        public async Task Rollback_does_not_touch_screens_saved_before_the_transaction()
        {
            var projectId = Guid.NewGuid();
            var kept = NewScreen(projectId, "Sacuvan");
            await _repository.AddScreenAsync(kept);

            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                _unitOfWork.ExecuteInTransactionAsync(async ct =>
                {
                    await _repository.AddScreenAsync(NewScreen(projectId, "Privremen"), ct);
                    throw new InvalidOperationException("audit pao");
                }));

            Assert.NotNull(await _repository.GetByProjectAndNameAsync(projectId, "Sacuvan"));
            Assert.Null(await _repository.GetByProjectAndNameAsync(projectId, "Privremen"));
        }

        [Fact]
        public async Task Nested_work_is_rolled_back_when_outer_work_fails()
        {
            var projectId = Guid.NewGuid();
            var screen = NewScreen(projectId);

            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                _unitOfWork.ExecuteInTransactionAsync(async ct =>
                {
                    await _unitOfWork.ExecuteInTransactionAsync(
                        innerCt => _repository.AddScreenAsync(screen, innerCt),
                        ct);
                    throw new InvalidOperationException("outer work failed");
                }));

            Assert.Null(await _repository.GetScreenAsync(projectId, screen.Id));
        }

        [Fact]
        public async Task Caught_nested_failure_does_not_rollback_outer_transaction()
        {
            var projectId = Guid.NewGuid();
            var screen = NewScreen(projectId);

            await _unitOfWork.ExecuteInTransactionAsync(async ct =>
            {
                var exception = await Record.ExceptionAsync(() =>
                    _unitOfWork.ExecuteInTransactionAsync(async innerCt =>
                    {
                        await _repository.AddScreenAsync(screen, innerCt);
                        throw new InvalidOperationException("nested work failed");
                    }, ct));

                Assert.IsType<InvalidOperationException>(exception);
            });

            Assert.NotNull(await _repository.GetScreenAsync(projectId, screen.Id));
        }

        [Fact]
        public async Task Null_work_is_rejected_by_both_overloads()
        {
            await Assert.ThrowsAsync<ArgumentNullException>(() =>
                _unitOfWork.ExecuteInTransactionAsync<int>(null!));
            await Assert.ThrowsAsync<ArgumentNullException>(() =>
                _unitOfWork.ExecuteInTransactionAsync((Func<CancellationToken, Task>)null!));
        }

        [Fact]
        public async Task Pre_cancelled_token_prevents_work_from_starting()
        {
            using var cancellation = new CancellationTokenSource();
            cancellation.Cancel();
            var workStarted = false;

            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                _unitOfWork.ExecuteInTransactionAsync(_ =>
                {
                    workStarted = true;
                    return Task.CompletedTask;
                }, cancellation.Token));

            Assert.False(workStarted);
        }

        private static ScreenDefinition Definition() => new()
        {
            SchemaVersion = ScreenDefinitionValidator.SupportedSchemaVersion,
            Elements = { new ScreenElement { ElementId = "a", Kind = "pump", W = 80, H = 80 } }
        };
    }
}
