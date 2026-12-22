using System.Text.Json;
using ScadaLattice.Application.Abstractions;
using ScadaLattice.Application.Exceptions;
using ScadaLattice.Domain.AccessControl;
using ScadaLattice.Domain.Project;

namespace ScadaLattice.Application.AccessControl;

/// <summary>
/// Assigns project roles and removes members. Every outcome is recorded through
/// <see cref="IAccessControlAuditPort"/> (user.role.assign, user.member.remove).
/// </summary>
public sealed class ProjectMembershipService(
    ICurrentUser currentUser,
    IProjectMembershipRepository memberships,
    IUnitOfWork unitOfWork,
    IAccessControlAuditPort audit,
    ICorrelationContext correlation,
    TimeProvider timeProvider)
{
    private sealed record RoleChange(RoleType? Previous, RoleType? Next);

    public Task AssignRoleAsync(Guid projectId, string userId, RoleType role, CancellationToken cancellationToken = default) =>
        ChangeAsync(AccessControlAuditActions.UserRoleAssign, projectId, userId, Permission.UserAssignRole, async token =>
        {
            var membership = new ProjectMembership(userId, projectId, role);
            var previous = await memberships.GetRoleAsync(membership.UserId, projectId, token);
            if (!await memberships.AssignRoleAsync(membership, token))
            {
                throw new UserNotFoundException();
            }

            return new RoleChange(previous, membership.Role);
        }, cancellationToken);

    public Task RemoveMemberAsync(Guid projectId, string userId, CancellationToken cancellationToken = default) =>
        ChangeAsync(AccessControlAuditActions.UserMemberRemove, projectId, userId, Permission.ProjectMemberRemove, async token =>
        {
            var target = ExternalUserIdRules.Normalize(userId);
            var previous = await memberships.GetRoleAsync(target, projectId, token);
            await memberships.RemoveAsync(target, projectId, token);
            return new RoleChange(previous, null);
        }, cancellationToken);

    private async Task ChangeAsync(
        string action,
        Guid projectId,
        string? targetUserId,
        Permission permission,
        Func<CancellationToken, Task<RoleChange>> change,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        // The audit rejects an empty Guid and a malformed user id, so those are recorded as absent.
        Guid? auditProjectId = projectId == Guid.Empty ? null : projectId;
        var resourceId = TryNormalizeUserId(targetUserId);

        var actorId = currentUser.UserId;
        if (string.IsNullOrWhiteSpace(actorId))
        {
            await WriteAuditAsync(action, null, auditProjectId, resourceId, AccessControlAuditOutcomes.Denied,
                UnauthenticatedException.ErrorCode, null, cancellationToken);
            throw new UnauthenticatedException();
        }

        RoleChange? result = null;
        try
        {
            await unitOfWork.ExecuteAsync(async token =>
            {
                // A revocation and a write authorized by that role must have a single order.
                await memberships.LockProjectAsync(projectId, token);
                var role = await memberships.GetRoleAsync(actorId, projectId, token);
                if (role is null)
                {
                    throw new ProjectNotFoundException(projectId);
                }

                if (!RolePermissions.Allows(role, permission))
                {
                    throw new ForbiddenException();
                }

                result = await change(token);
            }, cancellationToken);
        }
        catch (Exception exception) when (Classify(exception) is { } rejection)
        {
            // Written after the unit of work, so a rollback cannot remove the audit record.
            await WriteAuditAsync(action, actorId, auditProjectId, resourceId, rejection.Outcome, rejection.Reason,
                null, cancellationToken);
            throw;
        }

        // Written only after the change is committed.
        await WriteAuditAsync(action, actorId, auditProjectId, resourceId, AccessControlAuditOutcomes.Succeeded,
            null, result, cancellationToken);
    }

    private static (string Outcome, string Reason)? Classify(Exception exception) => exception switch
    {
        UnauthenticatedException unauthenticated => (AccessControlAuditOutcomes.Denied, unauthenticated.Code),
        ForbiddenException forbidden => (AccessControlAuditOutcomes.Denied, forbidden.Code),
        ProjectException projectError => (AccessControlAuditOutcomes.Failed, projectError.Code),
        UserNotFoundException userNotFound => (AccessControlAuditOutcomes.Failed, userNotFound.Code),
        InvalidProjectRoleException invalidRole => (AccessControlAuditOutcomes.Failed, invalidRole.Code),
        DependencyUnavailableException unavailable => (AccessControlAuditOutcomes.Failed, unavailable.Code),
        _ => null
    };

    private static string? TryNormalizeUserId(string? userId)
    {
        try
        {
            return ExternalUserIdRules.Normalize(userId);
        }
        catch (InvalidExternalUserIdException)
        {
            return null;
        }
    }

    private static string? RoleState(RoleType? role) =>
        role is null ? null : JsonSerializer.Serialize(new { role = role.Value.ToString().ToLowerInvariant() });

    private Task WriteAuditAsync(
        string action,
        string? actorId,
        Guid? projectId,
        string? resourceId,
        string outcome,
        string? reason,
        RoleChange? change,
        CancellationToken cancellationToken) =>
        audit.WriteAsync(new AccessControlAuditEvent(
            EventId: Guid.NewGuid(),
            OccurredAt: timeProvider.GetUtcNow(),
            ActorId: actorId,
            Action: action,
            ProjectId: projectId,
            ResourceId: resourceId,
            Outcome: outcome,
            Reason: reason,
            CorrelationId: correlation.CorrelationId,
            PreviousState: RoleState(change?.Previous),
            NewState: RoleState(change?.Next)), cancellationToken);
}
