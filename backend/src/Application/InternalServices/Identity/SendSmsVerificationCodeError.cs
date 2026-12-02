namespace UKPS.Api.Application.InternalServices.Identity;

/// <summary>
/// Represents errors that can occur when sending an SMS verification code.
/// </summary>
public abstract record SendSmsVerificationCodeError
{
    /// <summary>
    /// Indicates that the verification code could not be delivered.
    /// </summary>
    public sealed record CodeDeliveryFailed : SendSmsVerificationCodeError;

    /// <summary>
    /// Indicates that too many requests were made.
    /// </summary>
    public sealed record TooManyRequests : SendSmsVerificationCodeError;

    internal TResult Match<TResult>(
        Func<CodeDeliveryFailed, TResult> codeDeliveryFailed,
        Func<TooManyRequests, TResult> tooManyRequests
    ) =>
        this switch
        {
            CodeDeliveryFailed x => codeDeliveryFailed(x),
            TooManyRequests x => tooManyRequests(x),
            _ => throw new NotSupportedException("Unknown SMS verification code error."),
        };
}
