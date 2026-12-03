using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ScadaLattice.Application.Projects;
using ScadaLattice.Domain.Project;

namespace ScadaLattice.Infrastructure.ProjectIdempotency.Postgres;

/// <summary>
/// PostgreSQL mapping for successful idempotency receipts.
/// </summary>
public sealed class ProjectIdempotencyRecordConfiguration : IEntityTypeConfiguration<ProjectIdempotencyRecord>
{
    public void Configure(EntityTypeBuilder<ProjectIdempotencyRecord> record)
    {
        record.ToTable("project_idempotency", table =>
        {
            table.HasCheckConstraint("ck_project_idempotency_user_id",
                $"char_length(user_id) BETWEEN 1 AND {ExternalUserIdRules.MaxLength} AND user_id = btrim(user_id)");
            table.HasCheckConstraint("ck_project_idempotency_action", "action IN ('CREATE', 'COPY', 'IMPORT')");
            table.HasCheckConstraint("ck_project_idempotency_key",
                $"idempotency_key ~ '^[A-Za-z0-9._:-]{{1,{IdempotencyKeyRules.MaxLength}}}$'");
            table.HasCheckConstraint("ck_project_idempotency_fingerprint",
                "request_fingerprint ~ '^[0-9A-F]{64}$'");
            table.HasCheckConstraint("ck_project_idempotency_result_contract",
                "char_length(result_contract) BETWEEN 1 AND 128 AND result_contract = btrim(result_contract)");
            table.HasCheckConstraint("ck_project_idempotency_result_object", "jsonb_typeof(result_json) = 'object'");
        });

        record.HasKey(row => new { row.UserId, row.Action, row.IdempotencyKey })
            .HasName("pk_project_idempotency");
        record.Property(row => row.UserId).HasColumnName("user_id")
            .HasMaxLength(ExternalUserIdRules.MaxLength).UseCollation("C").IsRequired();
        record.Property(row => row.Action).HasColumnName("action")
            .HasMaxLength(16).UseCollation("C").IsRequired();
        record.Property(row => row.IdempotencyKey).HasColumnName("idempotency_key")
            .HasMaxLength(IdempotencyKeyRules.MaxLength).UseCollation("C").IsRequired();
        record.Property(row => row.RequestFingerprint).HasColumnName("request_fingerprint")
            .HasMaxLength(64).IsRequired();
        record.Property(row => row.ResultContract).HasColumnName("result_contract")
            .HasMaxLength(128).IsRequired();
        record.Property(row => row.ResultJson).HasColumnName("result_json").HasColumnType("jsonb").IsRequired();
        record.Property(row => row.CompletedAt).HasColumnName("completed_at")
            .HasColumnType("timestamp with time zone").IsRequired();
    }
}
