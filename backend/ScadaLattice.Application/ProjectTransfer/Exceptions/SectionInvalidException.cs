namespace ScadaLattice.Application.ProjectTransfer;

/// <summary>
/// One or more sections reported content problems, or the same element is declared more than once.
/// </summary>
public sealed class SectionInvalidException : ProjectTransferException
{
    public const string ErrorCode = "SECTION_INVALID";

    public SectionInvalidException(IReadOnlyList<SectionValidationError> errors)
        : base(ErrorCode, "The export document contains invalid section data.")
    {
        ArgumentNullException.ThrowIfNull(errors);
        if (errors.Count == 0)
        {
            throw new ArgumentException("At least one error is required.", nameof(errors));
        }

        Errors = errors;
    }

    public IReadOnlyList<SectionValidationError> Errors { get; }
}

public sealed record SectionValidationError(string Section, string Path, string Message);
