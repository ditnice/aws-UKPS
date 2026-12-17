using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using UKPS.Api.Persistence.Entities.Identity;

namespace UKPS.Api.Persistence.Configurations.Identity;

internal sealed class UserSessionConfiguration : IEntityTypeConfiguration<UserSession>
{
    public void Configure(EntityTypeBuilder<UserSession> builder)
    {
        builder.ToTable("user_session");
        builder.HasKey(x => x.UserId);
        builder.Property(x => x.SessionHash).HasMaxLength(64);
        builder.Property(x => x.PasswordCheckPassedAt).HasColumnType("timestamptz");
        builder.Property(x => x.MfaCompletedAt).HasColumnType("timestamptz");
        builder.Ignore(x => x.SignedInWithCurrentPassword);
        builder.Property(x => x.Version).IsRowVersion();
        builder
            .HasOne<User>()
            .WithOne()
            .HasForeignKey<UserSession>(x => x.UserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
