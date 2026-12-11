namespace ScadaLattice.Application.HMI.Queries;

public sealed record ListScreensQuery(Guid ProjectId, string ActorId, string CorrelationId);
