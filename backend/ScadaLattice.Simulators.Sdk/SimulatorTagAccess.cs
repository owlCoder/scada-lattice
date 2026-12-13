namespace ScadaLattice.Simulators.Sdk;

/// <summary>Whether the platform may only read a tag or also change it through a command.</summary>
public enum SimulatorTagAccess
{
    Read,
    ReadWrite
}