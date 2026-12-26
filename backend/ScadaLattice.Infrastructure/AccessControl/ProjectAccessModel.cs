using Microsoft.EntityFrameworkCore;
using ScadaLattice.Domain.AccessControl;
using ScadaLattice.Domain.Project;
using ScadaLattice.Infrastructure.ProjectRepository.Postgres;

namespace ScadaLattice.Infrastructure.AccessControl;

internal static class ProjectAccessModel
{
    public static void Configure(ModelBuilder builder)
    {
        builder.Entity<User>(user =>
        {
            user.ToTable("users", table => table.HasCheckConstraint("ck_users_id",
                "char_length(id) > 0 AND id = btrim(id)"));
            user.HasKey(row => row.Id).HasName("pk_users");
            user.Property(row => row.Id).HasColumnName("id").HasMaxLength(ExternalUserIdRules.MaxLength)
                .ValueGeneratedNever();
        });

        builder.Entity<ProjectMembership>(member =>
        {
            var roles = string.Join(", ", Enum.GetValues<RoleType>().Select(role => (int)role));
            member.ToTable("project_memberships", table =>
                table.HasCheckConstraint("ck_project_memberships_role", $"role IN ({roles})"));
            member.HasKey(row => new { row.UserId, row.ProjectId }).HasName("pk_project_memberships");
            member.Property(row => row.UserId).HasColumnName("user_id").HasMaxLength(ExternalUserIdRules.MaxLength);
            member.Property(row => row.ProjectId).HasColumnName("project_id");
            member.Property(row => row.Role).HasColumnName("role").HasConversion<int>();
            member.HasOne<User>().WithMany().HasForeignKey(row => row.UserId)
                .OnDelete(DeleteBehavior.Cascade).HasConstraintName("fk_project_memberships_users");
            member.HasOne<ProjectRecord>().WithMany().HasForeignKey(row => row.ProjectId)
                .OnDelete(DeleteBehavior.Cascade).HasConstraintName("fk_project_memberships_projects");
            member.HasIndex(row => row.ProjectId).HasDatabaseName("ix_project_memberships_project_id");
        });
    }
}
