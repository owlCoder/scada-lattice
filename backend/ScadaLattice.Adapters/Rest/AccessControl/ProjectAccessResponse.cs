namespace ScadaLattice.Adapters.Rest.AccessControl;

/// <summary>The caller's role in the project and the permissions it grants, by their enum names.</summary>
public sealed record ProjectAccessResponse(Guid ProjectId, string Role, IReadOnlyList<string> Permissions);
