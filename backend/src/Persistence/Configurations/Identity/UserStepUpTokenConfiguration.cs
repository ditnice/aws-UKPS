using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using UKPS.Api.Application.InternalServices.Identity;
using UKPS.Api.Persistence.Entities.Identity;

namespace UKPS.Api.Persistence.Configurations.Identity;

internal sealed class UserStepUpTokenConfiguration : IEntityTypeConfiguration<UserStepUpToken>
{
    public void Configure(EntityTypeBuilder<UserStepUpToken> builder)
    {
        builder.ToTable("user_step_up_token");
        builder.HasKey(x => x.UserId);
        builder.Property(x => x.TokenHash).HasMaxLength(64).IsRequired();
        builder.Property(x => x.ExpiresAt).HasColumnType("timestamptz");
        builder.Property(x => x.IssuedAt).HasColumnType("timestamptz");
        builder
            .Property(x => x.SessionId)
            .HasMaxLength(64)
            .HasConversion(x => x.Value, x => CognitoSessionId.Parse(x));
        builder
            .HasOne<User>()
            .WithOne(x => x.StepUpToken)
            .HasForeignKey<UserStepUpToken>(x => x.UserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
