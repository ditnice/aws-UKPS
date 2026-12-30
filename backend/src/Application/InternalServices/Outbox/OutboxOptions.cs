using System.ComponentModel.DataAnnotations;
using UKPS.Api.WebApi.Configuration;

namespace UKPS.Api.Application.InternalServices.Outbox;

internal sealed record OutboxOptions : IAppOptions, IValidatableObject
{
    public static string SectionName => "Outbox";

    /// <summary>Set to false to stop this process draining the outbox. Messages are still saved.</summary>
    public bool DrainEnabled { get; init; } = true;

    /// <summary>
    /// How often to drain without being triggered, which picks up due retries and missed triggers.
    /// Failed and old messages are checked at the same interval.
    /// </summary>
    [Range(1, 60 * 60)]
    public int DrainIntervalSeconds { get; init; } = 60;

    [Range(1, 10 * 60)]
    public int HandlerTimeoutSeconds { get; init; } = 30;

    /// <summary>
    /// How long a drain holds a message it is handling. Must be longer than the handler timeout, or
    /// another drain could handle the message at the same time.
    /// </summary>
    [Range(1, 60 * 60)]
    public int LockSeconds { get; init; } = 2 * 60;

    /// <summary>With the default delays, ten attempts take about three hours.</summary>
    [Range(1, 100)]
    public int MaxAttempts { get; init; } = 10;

    /// <summary>The delay after the first failed attempt. It doubles after each one that follows.</summary>
    [Range(1, 60 * 60)]
    public int FirstRetryDelaySeconds { get; init; } = 30;

    [Range(1, 24 * 60 * 60)]
    public int MaxRetryDelaySeconds { get; init; } = 60 * 60;

    /// <summary>An error is logged while a message has been waiting for longer than this.</summary>
    [Range(1, 24 * 60)]
    public int PendingAlertMinutes { get; init; } = 15;

    [Range(1, 365)]
    public int FailedRetentionDays { get; init; } = 30;

    public TimeSpan DrainInterval => TimeSpan.FromSeconds(DrainIntervalSeconds);
    public TimeSpan HandlerTimeout => TimeSpan.FromSeconds(HandlerTimeoutSeconds);
    public TimeSpan LockDuration => TimeSpan.FromSeconds(LockSeconds);
    public TimeSpan PendingAlertAge => TimeSpan.FromMinutes(PendingAlertMinutes);
    public TimeSpan FailedRetention => TimeSpan.FromDays(FailedRetentionDays);

    public TimeSpan GetRetryDelay(int attemptCount) =>
        TimeSpan.FromSeconds(
            Math.Min(FirstRetryDelaySeconds * Math.Pow(2, attemptCount - 1), MaxRetryDelaySeconds)
        );

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (LockSeconds <= HandlerTimeoutSeconds)
        {
            yield return new ValidationResult(
                $"{nameof(LockSeconds)} must be longer than {nameof(HandlerTimeoutSeconds)}.",
                [nameof(LockSeconds)]
            );
        }
    }
}
