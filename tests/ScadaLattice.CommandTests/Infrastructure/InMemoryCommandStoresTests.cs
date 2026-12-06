using ScadaLattice.Application.Commands;
using ScadaLattice.Domain.Commands;
using ScadaLattice.Infrastructure.Commands;

namespace ScadaLattice.CommandTests.Infrastructure;

public sealed class InMemoryCommandExecutionRepositoryTests : CommandExecutionRepositoryContract
{
    protected override ICommandExecutionRepository CreateRepository() => new InMemoryCommandExecutionRepository();
}

public sealed class InMemoryCommandIdempotencyTests : CommandIdempotencyContract
{
    protected override ICommandIdempotencyPort CreatePort() => new InMemoryCommandIdempotency();
}
