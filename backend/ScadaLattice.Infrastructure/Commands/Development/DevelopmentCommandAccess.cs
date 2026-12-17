using ScadaLattice.Application.Commands;

namespace ScadaLattice.Infrastructure.Commands.Development;

public sealed class DevelopmentCommandAccess(Guid demoProjectId) : ICommandAuthorizationPort
{
    public const string Operator = "sc06-demo-operator";
    public const string Viewer = "sc06-demo-viewer";

    public Task<CommandAccess> CheckAsync(string userId, Guid projectId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var access = projectId == demoProjectId
            ? userId switch
            {
                Operator => CommandAccess.Allowed,
                Viewer => CommandAccess.Forbidden,
                _ => CommandAccess.NotMember
            }
            : CommandAccess.NotMember;
        return Task.FromResult(access);
    }

    public async Task<bool> CanViewAsync(string userId, Guid projectId, CancellationToken cancellationToken = default) =>
        await CheckAsync(userId, projectId, cancellationToken) != CommandAccess.NotMember;
}
