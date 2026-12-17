using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using UKPS.Api.Persistence.Entities.Identity;

namespace UKPS.Api.Persistence.Configurations.Identity;

internal sealed class UserPasswordSignInConfiguration : IEntityTypeConfiguration<UserPasswordSignIn>
{
    public void Configure(EntityTypeBuilder<UserPasswordSignIn> builder)
    {
        builder.ToTable("user_password_sign_in");
        builder.HasKey(x => x.UserId);
        builder.Property(x => x.PasswordSetAt).HasColumnType("timestamptz");
        builder.Property(x => x.FirstSignInAt).HasColumnType("timestamptz");
        builder.Property(x => x.LastSignInAt).HasColumnType("timestamptz");
        builder.Ignore(x => x.HasSignedInWithCurrentPassword);
        builder
            .HasOne<User>()
            .WithOne(x => x.PasswordSignIn)
            .HasForeignKey<UserPasswordSignIn>(x => x.UserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
