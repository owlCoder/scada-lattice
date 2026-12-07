using ScadaLattice.Application.Abstractions;
using ScadaLattice.Application.Exceptions;
using ScadaLattice.Domain.Commands;

namespace ScadaLattice.Application.Commands;

public sealed class ListCommandTargetsHandler(
    ICurrentUser currentUser,
    ICommandAuthorizationPort authorization,
    ICommandTargetReader targets)
{
    public async Task<IReadOnlyList<CommandTargetSnapshot>> HandleAsync(
        Guid projectId, CancellationToken cancellationToken = default)
    {
        var userId = currentUser.UserId;
        if (string.IsNullOrWhiteSpace(userId))
        {
            throw new UnauthenticatedException();
        }

        if (projectId == Guid.Empty || !await authorization.CanViewAsync(userId, projectId, cancellationToken))
        {
            throw new CommandInstanceNotFoundException();
        }

        return await targets.ListAsync(projectId, cancellationToken);
    }
}
