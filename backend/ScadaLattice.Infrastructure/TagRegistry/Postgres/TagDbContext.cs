using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using ScadaLattice.Domain.Tags;
using ScadaLattice.Infrastructure.CurrentTagValues.Postgres;

namespace ScadaLattice.Infrastructure.TagRegistry.Postgres;

/// <summary>
/// Tables of SC-04 in the project database. The module has its own migrations, so it does not change
/// the model of another module.
/// </summary>
public sealed class TagDbContext : DbContext
{
    public const string MigrationsHistoryTable = "__EFMigrationsHistory_Tags";

    public TagDbContext(DbContextOptions<TagDbContext> options)
        : base(options)
    {
    }

    public DbSet<TagRecord> Tags => Set<TagRecord>();

    public DbSet<TagCurrentValueRecord> CurrentValues => Set<TagCurrentValueRecord>();

    /// <summary>A context on a connection that belongs to the caller. Disposing the context does not dispose the connection.</summary>
    public static TagDbContext On(DbConnection connection)
    {
        ArgumentNullException.ThrowIfNull(connection);
        return new TagDbContext(new DbContextOptionsBuilder<TagDbContext>()
            .UseNpgsql(connection, npgsql => npgsql.MigrationsHistoryTable(MigrationsHistoryTable))
            .Options);
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfiguration(new TagCurrentValueConfiguration());

        modelBuilder.Entity<TagRecord>(tag =>
        {
            tag.ToTable("tags", table =>
            {
                table.HasCheckConstraint("ck_tags_source_kind", "source_kind IN ('simulator', 'csv')");
                table.HasCheckConstraint("ck_tags_key", "key ~ '^[A-Za-z][A-Za-z0-9._-]*$'");
                table.HasCheckConstraint("ck_tags_data_type", "data_type IN ('float', 'integer', 'boolean')");
                table.HasCheckConstraint("ck_tags_access", "access IN ('read', 'readwrite')");
                table.HasCheckConstraint(
                    "ck_tags_range_type",
                    "(data_type = 'float' OR (min_float IS NULL AND max_float IS NULL))"
                    + " AND (data_type = 'integer' OR (min_integer IS NULL AND max_integer IS NULL))");
                table.HasCheckConstraint("ck_tags_range_order", "min_float < max_float AND min_integer < max_integer");
                table.HasCheckConstraint("ck_tags_unit", "unit IS NULL OR data_type <> 'boolean'");
            });

            tag.HasKey(row => row.Id).HasName("pk_tags");
            tag.Property(row => row.Id).HasColumnName("id").ValueGeneratedNever();
            tag.Property(row => row.ProjectId).HasColumnName("project_id");
            tag.Property(row => row.SourceKind).HasColumnName("source_kind").HasMaxLength(16).IsRequired();
            tag.Property(row => row.SourceId).HasColumnName("source_id");

            // Collation "C" compares and orders keys ordinally, as the tag model requires, on every database.
            tag.Property(row => row.Key).HasColumnName("key").HasMaxLength(TagKeyRules.MaxLength).UseCollation("C").IsRequired();
            tag.Property(row => row.DataType).HasColumnName("data_type").HasMaxLength(16).IsRequired();
            tag.Property(row => row.Access).HasColumnName("access").HasMaxLength(16).IsRequired();
            tag.Property(row => row.Unit).HasColumnName("unit").HasMaxLength(TagDefinition.MaxUnitLength);
            tag.Property(row => row.MinFloat).HasColumnName("min_float");
            tag.Property(row => row.MaxFloat).HasColumnName("max_float");
            tag.Property(row => row.MinInteger).HasColumnName("min_integer");
            tag.Property(row => row.MaxInteger).HasColumnName("max_integer");

            // Also serves every query by project and source.
            tag.HasIndex(row => new { row.ProjectId, row.SourceId, row.Key })
                .IsUnique()
                .HasDatabaseName("uq_tags_project_id_source_id_key");
        });
    }
}
