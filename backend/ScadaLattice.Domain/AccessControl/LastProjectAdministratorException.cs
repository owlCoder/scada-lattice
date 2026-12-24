using ScadaLattice.Domain.Project;

namespace ScadaLattice.Domain.AccessControl;

/// <summary>
/// A project must keep at least one administrator: the last one cannot be removed or given a lower role.
/// Otherwise nobody could manage the project's members again.
/// </summary>
public sealed class LastProjectAdministratorException()
    : ProjectException(ErrorCode, "A project must keep at least one administrator.")
{
    public const string ErrorCode = "LAST_ADMINISTRATOR";
}
