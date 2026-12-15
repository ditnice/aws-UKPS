namespace UKPS.Api.Persistence.Entities.Identity;

/// <summary>
/// Written before Cognito is asked to change a password and removed once the outcome is recorded,
/// so a lost write cannot leave the user counted as signed in with the current password. Kept off
/// <see cref="User"/> so that failed resets, which need no sign-in, never change its row version.
/// </summary>
internal sealed class UserPendingPasswordChange
{
    public Guid Id { get; init; }
    public int UserId { get; init; }
    public DateTime StartedAt { get; init; }
}
