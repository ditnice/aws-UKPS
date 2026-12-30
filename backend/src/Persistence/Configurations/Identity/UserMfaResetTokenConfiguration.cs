using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using UKPS.Api.Persistence.Entities.Identity;

namespace UKPS.Api.Persistence.Configurations.Identity;

internal sealed class UserMfaResetTokenConfiguration : IEntityTypeConfiguration<UserMfaResetToken>
{
    public void Configure(EntityTypeBuilder<UserMfaResetToken> builder)
    {
        builder.ToTable("user_mfa_reset_token");
        builder.HasKey(x => x.UserId);
        builder.Property(x => x.TokenHash).HasMaxLength(64).IsRequired();
        builder.HasIndex(x => x.TokenHash).IsUnique();
        builder.Property(x => x.IssuedAt).HasColumnType("timestamptz");
        builder.Property(x => x.ExpiresAt).HasColumnType("timestamptz");
        builder
            .HasOne(x => x.User)
            .WithOne()
            .HasForeignKey<UserMfaResetToken>(x => x.UserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
