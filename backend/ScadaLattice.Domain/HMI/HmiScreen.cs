using ScadaLattice.Domain.HMI.Exceptions;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace ScadaLattice.Domain.HMI
{
    public sealed class HmiScreen
    {
        public Guid Id { get; private set; }

        public Guid ProjectId { get; private set; }

        public string Name { get; private set; } = string.Empty;

        public string? Description { get; private set; }

        public int Width { get; private set; }

        public int Height { get; private set; }

        public int EditVersion { get; private set; } = 1;

        public string CreatedBy { get; private set; } = string.Empty;

        public DateTimeOffset CreatedAt { get; private set; }

        public DateTimeOffset UpdatedAt { get; private set; }

        private readonly List<HmiScreenVersion> _versions = new();
        public IReadOnlyList<HmiScreenVersion> Versions => _versions;
        public HmiScreenVersion? Draft => _versions.SingleOrDefault(v => v.State == ScreenState.Draft);     // da postoji najvise jedan DRAFT/PUBLISHED
        public HmiScreenVersion? Published => _versions.SingleOrDefault(v => v.State == ScreenState.Published);

        private HmiScreen(Guid id, Guid projectId, string name, string? description, int width, int height, string createdBy, DateTimeOffset now)
        {
            Id = id;
            ProjectId = projectId;
            Name = name;
            Description = description;
            Width = width;
            Height = height;
            EditVersion = 1;
            CreatedBy = createdBy;
            CreatedAt = now;
            UpdatedAt = now;
        }

        public static HmiScreen Create(Guid projectId, string name, int width, int height, string createdBy, DateTimeOffset now, string? description = null)
        {
            if (projectId == Guid.Empty)
                throw new ScreenRuleViolationException("INVALID_PROJECT", "Project is required.");
            if (string.IsNullOrWhiteSpace(name) || name.Length > 200)
                throw new ScreenRuleViolationException("INVALID_NAME", "Naziv ekrana je obavezan (najviše 200 znakova).");
            if (name.Any(char.IsControl))
                throw new ScreenRuleViolationException("INVALID_NAME", "Naziv ekrana ne sme sadržati kontrolne znakove.");
            if (width <= 0 || height <= 0)
                throw new ScreenRuleViolationException("INVALID_SIZE", "Širina i visina moraju biti veće od nule.");
            if (string.IsNullOrWhiteSpace(createdBy) || createdBy.Any(char.IsControl))
                throw new ScreenRuleViolationException("INVALID_ACTOR", "Autor je obavezan.");
            RequireUtc(now);

            return new HmiScreen(Guid.NewGuid(), projectId, name.Trim(), description, width, height, createdBy, now);
        }

        internal static HmiScreen Restore(
            Guid id,
            Guid projectId,
            string name,
            string? description,
            int width,
            int height,
            int editVersion,
            string createdBy,
            DateTimeOffset createdAt,
            DateTimeOffset updatedAt,
            IEnumerable<HmiScreenVersion> versions)
        {
            var screen = new HmiScreen(id, projectId, name, description, width, height, createdBy, createdAt)
            {
                EditVersion = editVersion,
                UpdatedAt = updatedAt
            };
            screen._versions.AddRange(versions);
            return screen;
        }

        /// <summary>
        /// Pravi jedini DRAFT ili menja postojeći. Ako je ekran bio objavljen,
        /// nacrt je nova verzija, a objavljena ostaje netaknuta.
        /// </summary>
        public HmiScreenVersion SaveDraft(ScreenDefinition definition, int expectedEditVersion, string actor, DateTimeOffset now)
        {
            ScreenDefinitionValidator.Validate(definition);
            RequireActor(actor);
            RequireUtc(now);
            EnsureExpectedVersion(expectedEditVersion);

            var draft = Draft;
            if (draft is null)
            {
                var next = _versions.Count == 0 ? 1 : _versions.Max(v => v.VersionNumber) + 1;
                draft = new HmiScreenVersion(Guid.NewGuid(), next, definition, actor, now);
                _versions.Add(draft);
            }
            else
            {
                draft.ReplaceDefinition(definition);
            }

            Touch(now);
            return draft;
        }

        /// <summary>
        /// DRAFT postaje PUBLISHED, prethodni PUBLISHED postaje ARCHIVED.
        /// Repozitorijum mora ovo upisati u jednoj transakciji.
        /// </summary>
        public HmiScreenVersion Publish(int expectedEditVersion, string actor, DateTimeOffset now)
        {
            RequireActor(actor);
            RequireUtc(now);
            EnsureExpectedVersion(expectedEditVersion);

            var draft = Draft ?? throw new ScreenRuleViolationException("NO_DRAFT", "Ne postoji nacrt za objavu.");

            Published?.MarkArchived();
            draft.MarkPublished(actor, now);

            Touch(now);
            return draft;
        }

        private void EnsureExpectedVersion(int expected)
        {
            if (expected != EditVersion)
                throw new ScreenVersionConflictException(expected, EditVersion);
        }

        private void Touch(DateTimeOffset now)
        {
            EditVersion++;
            UpdatedAt = now;
        }

        private static void RequireActor(string actor)
        {
            if (string.IsNullOrWhiteSpace(actor) || actor.Any(char.IsControl))
                throw new ScreenRuleViolationException("INVALID_ACTOR", "Actor is required.");
        }

        private static void RequireUtc(DateTimeOffset timestamp)
        {
            if (timestamp == default || timestamp.Offset != TimeSpan.Zero)
                throw new ScreenRuleViolationException("INVALID_TIMESTAMP", "Timestamp must use UTC.");
        }

    }
}
