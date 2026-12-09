using ScadaLattice.Domain.HMI;
using ScadaLattice.Domain.HMI.Exceptions;
using ScadaLattice.Infrastructure.HMI.Postgres.Entities;

namespace ScadaLattice.Infrastructure.HMI.Postgres.Repository;

internal static class HmiMapper
{
    private static readonly ScreenDefinitionSerializer DefinitionSerializer = new();

    public static HmiScreen ToDomain(HmiScreenEntity entity)
    {
        ArgumentNullException.ThrowIfNull(entity);

        var versions = entity.Versions
            .OrderBy(version => version.VersionNumber)
            .Select(ToDomain)
            .ToList();

        return HmiScreen.Restore(
            entity.Id,
            entity.ProjectId,
            entity.Name,
            entity.Description,
            entity.Width,
            entity.Height,
            entity.EditVersion,
            entity.CreatedBy,
            entity.CreatedAt,
            entity.UpdatedAt,
            versions);
    }

    public static HmiScreenVersion ToDomain(HmiScreenVersionEntity entity)
    {
        ArgumentNullException.ThrowIfNull(entity);

        ScreenDefinition definition;
        try
        {
            definition = DefinitionSerializer.Deserialize(entity.DefinitionJson);
        }
        catch (InvalidScreenDefinitionJsonException exception)
        {
            throw new InvalidOperationException(
                $"Stored definition for HMI screen version '{entity.Id}' is not valid screen definition JSON.",
                exception);
        }

        if (!string.Equals(definition.SchemaVersion, entity.SchemaVersion, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                $"Stored schema version for HMI screen version '{entity.Id}' does not match its definition.");
        }

        ScreenDefinitionValidator.Validate(definition);

        return HmiScreenVersion.Restore(
            entity.Id,
            entity.VersionNumber,
            ParseState(entity.State),
            entity.SchemaVersion,
            definition,
            entity.CreatedBy,
            entity.CreatedAt,
            entity.PublishedBy,
            entity.PublishedAt);
    }

    public static HmiScreenEntity ToEntity(HmiScreen screen)
    {
        ArgumentNullException.ThrowIfNull(screen);

        var entity = new HmiScreenEntity
        {
            Id = screen.Id,
            ProjectId = screen.ProjectId,
            Name = screen.Name,
            Description = screen.Description,
            Width = screen.Width,
            Height = screen.Height,
            EditVersion = screen.EditVersion,
            CreatedBy = screen.CreatedBy,
            CreatedAt = screen.CreatedAt,
            UpdatedAt = screen.UpdatedAt
        };

        entity.Versions.AddRange(screen.Versions.Select(version => ToEntity(screen.Id, version)));
        return entity;
    }

    public static HmiScreenVersionEntity ToEntity(Guid screenId, HmiScreenVersion version)
    {
        ArgumentNullException.ThrowIfNull(version);

        return new HmiScreenVersionEntity
        {
            Id = version.Id,
            ScreenId = screenId,
            VersionNumber = version.VersionNumber,
            State = ToStateToken(version.State),
            SchemaVersion = version.SchemaVersion,
            DefinitionJson = DefinitionSerializer.Serialize(version.Definition),
            CreatedBy = version.CreatedBy,
            CreatedAt = version.CreatedAt,
            PublishedBy = version.PublishedBy,
            PublishedAt = version.PublishedAt
        };
    }

    public static void CopyTo(HmiScreenEntity entity, HmiScreen screen)
    {
        ArgumentNullException.ThrowIfNull(entity);
        ArgumentNullException.ThrowIfNull(screen);

        entity.ProjectId = screen.ProjectId;
        entity.Name = screen.Name;
        entity.Description = screen.Description;
        entity.Width = screen.Width;
        entity.Height = screen.Height;
        entity.EditVersion = screen.EditVersion;
        entity.CreatedBy = screen.CreatedBy;
        entity.CreatedAt = screen.CreatedAt;
        entity.UpdatedAt = screen.UpdatedAt;
    }

    public static void CopyTo(HmiScreenVersionEntity entity, Guid screenId, HmiScreenVersion version)
    {
        ArgumentNullException.ThrowIfNull(entity);
        ArgumentNullException.ThrowIfNull(version);

        entity.ScreenId = screenId;
        entity.VersionNumber = version.VersionNumber;
        entity.State = ToStateToken(version.State);
        entity.SchemaVersion = version.SchemaVersion;
        entity.DefinitionJson = DefinitionSerializer.Serialize(version.Definition);
        entity.CreatedBy = version.CreatedBy;
        entity.CreatedAt = version.CreatedAt;
        entity.PublishedBy = version.PublishedBy;
        entity.PublishedAt = version.PublishedAt;
    }

    private static ScreenState ParseState(string state) => state switch
    {
        "DRAFT" => ScreenState.Draft,
        "PUBLISHED" => ScreenState.Published,
        "ARCHIVED" => ScreenState.Archived,
        _ => throw new InvalidOperationException($"Stored HMI screen state '{state}' is not recognized.")
    };

    private static string ToStateToken(ScreenState state) => state switch
    {
        ScreenState.Draft => "DRAFT",
        ScreenState.Published => "PUBLISHED",
        ScreenState.Archived => "ARCHIVED",
        _ => throw new InvalidOperationException($"HMI screen state '{state}' is not recognized.")
    };
}
