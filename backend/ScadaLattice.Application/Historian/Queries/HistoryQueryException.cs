using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace ScadaLattice.Application.Historian.Queries;
/// <summary>A history request with an invalid field. Maps to 400 VALIDATION_ERROR; nothing is read.</summary>
/// <summary>A history request with an invalid field. Maps to 400 VALIDATION_ERROR; nothing is read.</summary>
public sealed class InvalidHistoryQueryException : Exception
{
    public const string ErrorCode = "INVALID_HISTORY_QUERY";

    public InvalidHistoryQueryException(string field, string message)
        : base(message)
    {
        Field = field;
    }

    /// <summary>Name of the request field, for example <c>bucketSeconds</c>.</summary>
    public string Field { get; }

    public string Code => ErrorCode;
}

/// <summary>
/// A requested tag that does not exist in the project or instance. Maps to 404 NOT_FOUND, so a tag of another
/// project looks exactly like a missing one (SC-S4).
/// </summary>
public sealed class HistoryTagNotFoundException : Exception
{
    public const string ErrorCode = "TAG_NOT_FOUND";

    public HistoryTagNotFoundException(Guid tagId)
        : base("Tag was not found.")
    {
        TagId = tagId;
    }

    public Guid TagId { get; }

    public string Code => ErrorCode;
}
