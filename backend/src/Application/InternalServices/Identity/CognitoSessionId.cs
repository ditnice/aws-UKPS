namespace UKPS.Api.Application.InternalServices.Identity;

/// <summary>
/// Identifies a sign-in session in Amazon Cognito.
/// </summary>
public readonly record struct CognitoSessionId
{
    /// <summary>
    /// Gets the value of the session identifier.
    /// </summary>
    public required string Value { get; init; }

    /// <summary>
    /// Returns the string representation of the session identifier.
    /// </summary>
    /// <returns>The value of the session identifier.</returns>
    public override string ToString() => Value;

    /// <summary>
    /// Creates a session identifier from the specified value.
    /// </summary>
    /// <param name="arg">The value of the session identifier.</param>
    /// <returns>A <see cref="CognitoSessionId"/> containing the specified value.</returns>
    internal static CognitoSessionId Parse(string arg)
    {
        return new CognitoSessionId() { Value = arg };
    }
}
