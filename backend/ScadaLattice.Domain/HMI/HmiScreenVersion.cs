using ScadaLattice.Domain.HMI.Exceptions;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace ScadaLattice.Domain.HMI
{
    public sealed class HmiScreenVersion
    {
        public Guid Id { get; private set; }
        public int VersionNumber { get; private set; }
        public ScreenState State { get; private set; }
        public string SchemaVersion { get; private set; }
        public ScreenDefinition Definition { get; private set; }
        public string CreatedBy { get; private set; }
        public DateTimeOffset CreatedAt { get; private set; }
        public string? PublishedBy { get; private set; }
        public DateTimeOffset? PublishedAt { get; private set; }

        internal HmiScreenVersion(Guid id, int versionNumber, ScreenDefinition definition, string createdBy, DateTimeOffset createdAt)
        {
            Id = id;
            VersionNumber = versionNumber;
            State = ScreenState.Draft;
            SchemaVersion = definition.SchemaVersion;
            Definition = definition;
            CreatedBy = createdBy;
            CreatedAt = createdAt;
        }

        internal static HmiScreenVersion Restore(
            Guid id,
            int versionNumber,
            ScreenState state,
            string schemaVersion,
            ScreenDefinition definition,
            string createdBy,
            DateTimeOffset createdAt,
            string? publishedBy,
            DateTimeOffset? publishedAt)
        {
            var version = new HmiScreenVersion(id, versionNumber, definition, createdBy, createdAt)
            {
                State = state,
                SchemaVersion = schemaVersion,
                PublishedBy = publishedBy,
                PublishedAt = publishedAt
            };
            return version;
        }

        internal void ReplaceDefinition(ScreenDefinition definition)
        {
            // Objavljena i arhivirana verzija su nepromenljive.
            if (State != ScreenState.Draft)
                throw new ScreenRuleViolationException("VERSION_IMMUTABLE", "Only HMI screen at state DRAFT can be changed.");

            Definition = definition;
        }

        internal void MarkPublished(string actor, DateTimeOffset dateTime)
        {
            State = ScreenState.Published;
            PublishedBy = actor;
            PublishedAt = dateTime;
        }

        internal void MarkArchived()
        {
            State = ScreenState.Archived;
        }
    }
}
