using System.Buffers.Binary;
using System.Data;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;
using ScadaLattice.Application.Exceptions;
using ScadaLattice.Application.Projects;
using ScadaLattice.Application.ProjectTransfer;
using ScadaLattice.Domain.Project;
using ScadaLattice.Infrastructure.ProjectRepository.Postgres;

namespace ScadaLattice.Infrastructure.ProjectIdempotency.Postgres;

/// <summary>
/// Durable project idempotency. Register as scoped with the same ProjectDbContext and unit of work
/// used by the project repository. The caller must check authentication and permission before each call.
/// </summary>
public sealed class PostgresProjectIdempotencyPort : IProjectIdempotencyPort
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly ProjectDbContext _context;
    private readonly IUnitOfWork _unitOfWork;
    private readonly TimeProvider _timeProvider;

    public PostgresProjectIdempotencyPort(ProjectDbContext context, IUnitOfWork unitOfWork, TimeProvider timeProvider)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
        _unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
        _timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
    }

    public async Task<TResult> ExecuteAsync<TResult>(
        string userId,
        ProjectAction action,
        string idempotencyKey,
        string requestFingerprint,
        Func<CancellationToken, Task<TResult>> operation,
        CancellationToken cancellationToken = default)
        where TResult : notnull
    {
        var normalizedUserId = ExternalUserIdRules.Normalize(userId);
        var key = IdempotencyKeyRules.Require(idempotencyKey);
        ArgumentNullException.ThrowIfNull(operation);
        ArgumentNullException.ThrowIfNull(requestFingerprint);
        cancellationToken.ThrowIfCancellationRequested();
        if (requestFingerprint.Length != 64
            || requestFingerprint.Any(character => character is not (>= '0' and <= '9' or >= 'A' and <= 'F')))
        {
            throw new ArgumentException("A fingerprint must be an uppercase hexadecimal SHA-256 value.", nameof(requestFingerprint));
        }

        var (actionToken, resultContract) = GetContract<TResult>(action);
        var lockId = CreateLockId(normalizedUserId, actionToken, key);
        TResult result = default!;

        try
        {
            await _unitOfWork.ExecuteAsync(async token =>
            {
                var transaction = _context.Database.CurrentTransaction
                    ?? throw new InvalidOperationException("Idempotency and project writes must share a transaction.");
                // A fresh read after waiting for the lock must see the preceding transaction's receipt.
                if (transaction.GetDbTransaction().IsolationLevel != IsolationLevel.ReadCommitted)
                {
                    throw new InvalidOperationException("Project idempotency requires Read Committed isolation.");
                }

                // Parameterized SQL; the lock is released automatically when this transaction ends.
                await _context.Database.ExecuteSqlInterpolatedAsync(
                    $"SELECT pg_advisory_xact_lock({lockId})", token).ConfigureAwait(false);

                var saved = await _context.ProjectIdempotencyRecords.AsNoTracking()
                    .SingleOrDefaultAsync(row => row.UserId == normalizedUserId
                        && row.Action == actionToken && row.IdempotencyKey == key, token)
                    .ConfigureAwait(false);
                if (saved is not null)
                {
                    if (!string.Equals(saved.RequestFingerprint, requestFingerprint, StringComparison.Ordinal))
                    {
                        throw new IdempotencyConflictException();
                    }

                    if (!string.Equals(saved.ResultContract, resultContract, StringComparison.Ordinal))
                    {
                        throw new InvalidOperationException("The saved idempotency result contract is not supported.");
                    }

                    var replay = JsonSerializer.Deserialize<TResult>(saved.ResultJson, JsonOptions);
                    EnsureValidResult(replay);
                    result = replay!;
                    return;
                }

                result = await operation(token).ConfigureAwait(false);
                EnsureValidResult(result);
                _context.ProjectIdempotencyRecords.Add(new ProjectIdempotencyRecord
                {
                    UserId = normalizedUserId,
                    Action = actionToken,
                    IdempotencyKey = key,
                    RequestFingerprint = requestFingerprint,
                    ResultContract = resultContract,
                    ResultJson = JsonSerializer.Serialize(result, JsonOptions),
                    CompletedAt = _timeProvider.GetUtcNow()
                });
                await _context.SaveChangesAsync(token).ConfigureAwait(false);
            }, cancellationToken).ConfigureAwait(false);
        }
        catch (NpgsqlException exception) when (exception.IsTransient && !cancellationToken.IsCancellationRequested)
        {
            throw new DependencyUnavailableException();
        }
        catch (DbUpdateException exception) when (exception.InnerException is NpgsqlException { IsTransient: true }
            && !cancellationToken.IsCancellationRequested)
        {
            throw new DependencyUnavailableException();
        }

        // A receipt is returned only after the unit of work has committed successfully.
        return result;
    }

    private static (string Action, string ResultContract) GetContract<TResult>(ProjectAction action)
    {
        return action switch
        {
            ProjectAction.Create when typeof(TResult) == typeof(CreateProjectResult) => ("CREATE", "sc01.create-result/1"),
            ProjectAction.Copy when typeof(TResult) == typeof(CopyProjectResult) => ("COPY", "sc01.copy-result/1"),
            ProjectAction.Import when typeof(TResult) == typeof(ImportProjectResult) => ("IMPORT", "sc01.import-result/1"),
            _ => throw new ArgumentException("Unsupported project action or result contract.", nameof(action))
        };
    }

    private static void EnsureValidResult<TResult>(TResult? result)
    {
        var valid = result switch
        {
            CreateProjectResult created => created.ProjectId != Guid.Empty && created.ConfigVersion == 1,
            CopyProjectResult copied => copied.ProjectId != Guid.Empty && copied.ConfigVersion == 1,
            ImportProjectResult imported => imported.ProjectId != Guid.Empty && imported.ConfigVersion == 1,
            _ => false
        };
        if (!valid)
        {
            throw new InvalidOperationException("The project operation result is missing or invalid.");
        }
    }

    private static long CreateLockId(string userId, string action, string key)
    {
        // Valid user IDs and keys cannot contain NUL, so these scope components are unambiguous.
        var scope = Encoding.UTF8.GetBytes($"SC01:PROJECT_IDEMPOTENCY:1\0{userId}\0{action}\0{key}");
        // A hash collision only serializes unrelated scopes; the receipt lookup still uses the full key.
        return BinaryPrimitives.ReadInt64BigEndian(SHA256.HashData(scope));
    }
}
