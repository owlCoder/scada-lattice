namespace ScadaLattice.Application.ProjectTransfer;

/// <summary>
/// The document contains a section, or a section version, that no registered module handles.
/// </summary>
public sealed class UnknownSectionException : ProjectTransferException
{
    public const string ErrorCode = "UNKNOWN_SECTION";

    public UnknownSectionException(string sectionPath)
        : base(ErrorCode, "The export document contains a section that is not supported.")
    {
        SectionPath = sectionPath;
    }

    /// <summary>JSON path of the section, for example <c>$.sections[2]</c>.</summary>
    public string SectionPath { get; }
}
