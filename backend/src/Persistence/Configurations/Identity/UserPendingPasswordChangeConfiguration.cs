using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using UKPS.Api.Persistence.Entities.Identity;

namespace UKPS.Api.Persistence.Configurations.Identity;

internal sealed class UserPendingPasswordChangeConfiguration
    : IEntityTypeConfiguration<UserPendingPasswordChange>
{
    public void Configure(EntityTypeBuilder<UserPendingPasswordChange> builder)
    {
        builder.ToTable("user_pending_password_change");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.StartedAt).HasColumnType("timestamptz");
        builder
            .HasOne<User>()
            .WithMany()
            .HasForeignKey(x => x.UserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
