namespace ScadaLattice.Application.Commands;

/// <summary>
/// Decides on the server whether a user may send commands in a project (specification 9.2: hiding a button is not
/// authorization). The handler asks on every request, including a repeated one with the same idempotency key.
/// </summary>
/// <remarks>
/// The SC-12 adapter answers from the user's project role and its <c>CommandExecute</c> permission, which only the
/// operator role has (specification 9.1).
/// </remarks>
public interface ICommandAuthorizationPort
{
    /// <summary>Whether the user may send commands in the project.</summary>
    Task<CommandAccess> CheckAsync(string userId, Guid projectId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Whether the user may read the project's command history. Every project member may, a viewer included
    /// (specification 9.1: a viewer sees the process but does not send commands).
    /// </summary>
    Task<bool> CanViewAsync(string userId, Guid projectId, CancellationToken cancellationToken = default);
}

/// <summary>Answer of <see cref="ICommandAuthorizationPort"/>.</summary>
public enum CommandAccess
{
    /// <summary>The user may send commands in the project.</summary>
    Allowed,

    /// <summary>The user is a project member but the role may not send commands, for example a viewer (403).</summary>
    Forbidden,

    /// <summary>The user is not a member of the project. The API answers 404 so the project is not revealed.</summary>
    NotMember
}
