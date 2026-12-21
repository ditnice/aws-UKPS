using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using UKPS.Api.Persistence.Entities.Identity;

namespace UKPS.Api.Persistence.Configurations.Identity;

internal sealed class PasswordSignInAttemptConfiguration
    : IEntityTypeConfiguration<PasswordSignInAttempt>
{
    public void Configure(EntityTypeBuilder<PasswordSignInAttempt> builder)
    {
        builder.ToTable("password_sign_in_attempt");
        builder.HasKey(x => x.Id);
        builder.HasIndex(x => new { x.UserId, x.SessionHash }).IsUnique();
        builder.Property(x => x.SessionHash).HasMaxLength(64);
        builder.Property(x => x.PasswordCheckPassedAt).HasColumnType("timestamptz");
        builder.Property(x => x.MfaCompletedAt).HasColumnType("timestamptz");
        builder.Ignore(x => x.SignedInWithCurrentPassword);
        builder.Property(x => x.Version).IsRowVersion();
        builder
            .HasOne<User>()
            .WithMany()
            .HasForeignKey(x => x.UserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
