using Microsoft.EntityFrameworkCore;
using ScadaLattice.Domain.AccessControl;
using ScadaLattice.Domain.Project;

namespace ScadaLattice.Infrastructure.Authentication;

internal static class CredentialsModel
{
    public static void Configure(ModelBuilder builder)
    {
        builder.Entity<UserCredentialRecord>(credential =>
        {
            credential.ToTable("user_credentials", table =>
                table.HasCheckConstraint("ck_user_credentials_hash", "char_length(password_hash) > 0"));
            credential.HasKey(row => row.UserId).HasName("pk_user_credentials");
            credential.Property(row => row.UserId).HasColumnName("user_id")
                .HasMaxLength(ExternalUserIdRules.MaxLength).ValueGeneratedNever();
            credential.Property(row => row.PasswordHash).HasColumnName("password_hash")
                .HasMaxLength(512).IsRequired();
            credential.Property(row => row.UpdatedAt).HasColumnName("updated_at");
            // Deleting an account deletes its credentials.
            credential.HasOne<User>().WithMany().HasForeignKey(row => row.UserId)
                .OnDelete(DeleteBehavior.Cascade).HasConstraintName("fk_user_credentials_users");
        });
    }
}
