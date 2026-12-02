using UKPS.Api.Persistence.Enums;

namespace UKPS.Api.Persistence.Entities.Identity;

internal class UserOnboardingRecord
{
    public required Guid SetupToken { get; init; }
    public required OnboardingFlow OnboardingFlow { get; init; }
    public Guid? CorrelationId { get; init; }
    public required DateTime CreatedAt { get; init; }
    public required int CreatedByUserId { get; init; }
    public DateTime? ConsumedAt { get; private set; }
    public int ResendCount { get; init; }
    public int SmsSetupAttemptCount { get; private set; }
    public DateTime? LastSmsSetupAttemptAt { get; private set; }
    public SetupTokenConsumptionState ConsumptionState { get; private set; } =
        SetupTokenConsumptionState.Unused;

    internal void RecordSmsSetupAttempt(DateTime dateTime)
    {
        SmsSetupAttemptCount++;
        LastSmsSetupAttemptAt = dateTime;
    }

    public User? CreatedByUser { get; init; }
    public User? ResultingUser { get; init; }
    public int ResultingUserId { get; init; }

    internal void MarkAsConsumed(DateTime dateTime)
    {
        if (ConsumptionState == SetupTokenConsumptionState.Consumed)
        {
            throw new InvalidOperationException("Setup token has already been consumed.");
        }

        ConsumedAt = dateTime;
        ConsumptionState = SetupTokenConsumptionState.Consumed;
    }

    internal SetupTokenState GetCurrentState(DateTime currentTime, TimeSpan expiryTime)
    {
        // TODO URP 415 - Device how/if we are going to handle this corrupted entity gracefully.
        if (currentTime < CreatedAt)
        {
            throw new ArgumentException(
                "Current time cannot be earlier than the CreatedAt datetime.",
                nameof(currentTime)
            );
        }

        // A token claimed by an in-flight setup request is treated as consumed so that
        // concurrent requests cannot use it.
        if (ConsumedAt is not null || ConsumptionState != SetupTokenConsumptionState.Unused)
        {
            return SetupTokenState.Consumed;
        }

        if (currentTime > CreatedAt.Add(expiryTime))
        {
            return SetupTokenState.Expired;
        }

        return SetupTokenState.Valid;
    }

    public enum SetupTokenConsumptionState
    {
        Unused = 0,
        InProgress = 1,
        Consumed = 2,
    }
}
