using System.Globalization;
using ScadaLattice.Application.Exceptions;
using ScadaLattice.Application.HMI.Interfaces;
using ScadaLattice.Domain.Audit;
using ScadaLattice.Domain.HMI.Exceptions;

namespace ScadaLattice.Application.HMI;

internal static class HmiScreenUseCaseSupport
{
    public static async Task<ProjectRole> RequireRoleAsync(
        IProjectAccessReader accessReader,
        IHmiAuditPort audit,
        TimeProvider timeProvider,
        Guid projectId,
        Guid? resourceId,
        string actorId,
        string correlationId,
        string action,
        Func<ProjectRole, bool> isAllowed,
        CancellationToken cancellationToken)
    {
        var role = await accessReader.GetRoleAsync(projectId, actorId, cancellationToken).ConfigureAwait(false);
        if (role is null)
        {
            await WriteAuditAsync(
                audit, timeProvider, projectId, resourceId, actorId, correlationId,
                action, AuditOutcome.Denied, NotFoundException.ErrorCode, null, cancellationToken).ConfigureAwait(false);
            throw new NotFoundException();
        }

        if (!isAllowed(role.Value))
        {
            await WriteAuditAsync(
                audit, timeProvider, projectId, resourceId, actorId, correlationId,
                action, AuditOutcome.Denied, ForbiddenException.ErrorCode, null, cancellationToken).ConfigureAwait(false);
            throw new ForbiddenException();
        }

        return role.Value;
    }

    public static async Task WriteAuditAsync(
        IHmiAuditPort audit,
        TimeProvider timeProvider,
        Guid projectId,
        Guid? resourceId,
        string actorId,
        string correlationId,
        string action,
        AuditOutcome outcome,
        string? reason,
        IReadOnlyDictionary<string, string>? details,
        CancellationToken cancellationToken)
    {
        var auditEvent = new HmiAuditEvent(
            Guid.NewGuid(),
            timeProvider.GetUtcNow(),
            actorId,
            action,
            projectId,
            resourceId,
            outcome,
            reason,
            correlationId,
            details ?? new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["projectId"] = projectId.ToString("D")
            });

        // TODO(SC-09): audit i HMI se potvrđuju odvojeno; izmena može ostati bez audit zapisa ako audit padne; trajno rešenje (zajednička konekcija ili outbox) je odluka sa timom za audit.
        await audit.WriteAsync(auditEvent, cancellationToken).ConfigureAwait(false);
    }

    public static IReadOnlyDictionary<string, string> EditVersionDetails(
        Guid projectId,
        int previousEditVersion,
        int newEditVersion) =>
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["projectId"] = projectId.ToString("D"),
            ["previousEditVersion"] = previousEditVersion.ToString(CultureInfo.InvariantCulture),
            ["newEditVersion"] = newEditVersion.ToString(CultureInfo.InvariantCulture)
        };

    public static bool IsAuditableFailure(Exception exception) =>
        exception is ScreenVersionConflictException
            or HmiConcurrencyException
            or HmiDuplicateScreenNameException
            or ScreenRuleViolationException
            or InvalidScreenDefinitionException;

    public static (string Reason, Guid? ResourceId) FailureDetails(Exception exception) =>
        exception switch
        {
            ScreenVersionConflictException => ("CONFLICT", null),
            HmiConcurrencyException concurrency => ("CONFLICT", concurrency.ScreenId),
            HmiDuplicateScreenNameException => ("CONFLICT", null),
            ScreenRuleViolationException => ("DOMAIN_RULE", null),
            InvalidScreenDefinitionException => ("VALIDATION_ERROR", null),
            _ => throw new ArgumentOutOfRangeException(nameof(exception), exception, "Unsupported HMI rejection.")
        };
}
