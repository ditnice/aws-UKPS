using System.Diagnostics.CodeAnalysis;
using System.Text.Json.Serialization;
using UKPS.Api.Application.Authentication.Dtos;

namespace UKPS.Api.Application.InternalServices.Identity;

/// <summary>
/// Represents an action the user can take during authentication.
/// </summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "$type")]
[JsonDerivedType(typeof(MfaMethodAction), "MfaMethod")]
[JsonDerivedType(typeof(AccountRecoveryResetMfaAction), "AccountRecoveryResetMfa")]
public abstract record AuthenticationAction
{
    /// <summary>
    /// Switch to another MFA method.
    /// </summary>
    public record MfaMethodAction : AuthenticationAction
    {
        /// <summary>
        /// Gets the MFA method to switch to.
        /// </summary>
        public required MfaMethod Method { get; init; }

        /// <summary>
        /// Initialises a new instance of the <see cref="MfaMethodAction"/> record.
        /// </summary>
        /// <param name="method">The MFA method to switch to.</param>
        [SetsRequiredMembers]
        public MfaMethodAction(MfaMethod method)
        {
            Method = method;
        }
    }

    /// <summary>
    /// Reset MFA through account recovery.
    /// </summary>
    public record AccountRecoveryResetMfaAction : AuthenticationAction { }

    /// <summary>
    /// Creates an action from an MFA method.
    /// </summary>
    /// <param name="method">The MFA method to switch to.</param>
    public static AuthenticationAction FromMfaMethod(MfaMethod method) =>
        new MfaMethodAction(method);

    /// <summary>
    /// Converts an MFA method to an action.
    /// </summary>
    /// <param name="method">The MFA method to switch to.</param>
    public static implicit operator AuthenticationAction(MfaMethod method) => FromMfaMethod(method);
}
