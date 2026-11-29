namespace ScadaLattice.Domain.Project;

public sealed class InvalidProjectNameException : ProjectException
{
    public const string ErrorCode = "PROJECT_NAME_INVALID";

    public InvalidProjectNameException(ProjectNameViolation violation, int? length)
        : base(ErrorCode, Describe(violation, length))
    {
        Violation = violation;
        Length = length;
    }

    public ProjectNameViolation Violation { get; }

    public int? Length { get; }

    private static string Describe(ProjectNameViolation violation, int? length) => violation switch
    {
        ProjectNameViolation.Missing => "Project name is required.",
        ProjectNameViolation.TooShort =>
            $"Project name must be at least {ProjectNameRules.MinLength} characters (was {length}).",
        ProjectNameViolation.TooLong =>
            $"Project name must be at most {ProjectNameRules.MaxLength} characters (was {length}).",
        ProjectNameViolation.ContainsControlCharacter => "Project name cannot contain control characters.",
        _ => "Project name is invalid."
    };
}
