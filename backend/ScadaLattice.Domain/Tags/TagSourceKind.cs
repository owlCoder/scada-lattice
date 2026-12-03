namespace ScadaLattice.Domain.Tags;

/// <summary>
/// What produces the values of a tag (the "source" attribute of specification 4.1).
/// For <see cref="Simulator"/> the source id is the simulator instance id (SC-02).
/// For <see cref="Csv"/> it is the id of an imported dataset, an independent telemetry source without an instance (SC-11).
/// </summary>
public enum TagSourceKind
{
    Simulator,
    Csv
}
