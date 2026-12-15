using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using UKPS.Api.Persistence.Entities.Identity;

namespace UKPS.Api.Persistence.Configurations.Identity;

internal sealed class UserPasswordSessionConfiguration
    : IEntityTypeConfiguration<UserPasswordSession>
{
    public void Configure(EntityTypeBuilder<UserPasswordSession> builder)
    {
        builder.ToTable("user_password_session");
        builder.HasKey(x => new { x.UserId, x.SessionHash });
        builder.Property(x => x.SessionHash).HasMaxLength(64);
        builder.Property(x => x.CheckStartedAt).HasColumnType("timestamptz");
        builder
            .HasOne<User>()
            .WithMany()
            .HasForeignKey(x => x.UserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
