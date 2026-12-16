using System.Diagnostics.CodeAnalysis;
using System.Text.Json.Serialization;

namespace UKPS.Api.Application.Users.Dtos;

/// <summary>The state of each of a user's MFA methods.</summary>
public record MfaInformationDto
{
    /// <summary>The state of authenticator app MFA.</summary>
    public required IAuthAppMfaInformation AuthApp { get; init; }

    /// <summary>The state of SMS MFA.</summary>
    public required ISmsMfaInformation Sms { get; init; }

    /// <summary>Creates an instance where the state of every method is unknown.</summary>
    public static MfaInformationDto UnknownInformation()
    {
        return new()
        {
            AuthApp = new AuthAppMfaInformationUnknown(),
            Sms = new SmsMfaInformationUnknown(),
        };
    }

    /// <summary>The state of authenticator app MFA.</summary>
    [JsonPolymorphic(TypeDiscriminatorPropertyName = "$type")]
    [JsonDerivedType(typeof(AuthAppMfaInformationSet), "set")]
    [JsonDerivedType(typeof(AuthAppMfaInformationUnknown), "unknown")]
    [JsonDerivedType(typeof(AuthAppMfaInformationNotEnabled), "notEnabled")]
    [SuppressMessage(
        "Design",
        "CA1040:Avoid empty interfaces",
        Justification = "Base type for a discriminated union."
    )]
    public interface IAuthAppMfaInformation;

    /// <summary>Authenticator app MFA is set up.</summary>
    /// <param name="UpdatedAt">When the method was last updated, or <see langword="null"/> if not recorded.</param>
    public record AuthAppMfaInformationSet(DateTime? UpdatedAt) : IAuthAppMfaInformation;

    /// <summary>Authenticator app MFA state could not be retrieved.</summary>
    public record AuthAppMfaInformationUnknown : IAuthAppMfaInformation;

    /// <summary>Authenticator app MFA is not set up.</summary>
    public record AuthAppMfaInformationNotEnabled : IAuthAppMfaInformation;

    /// <summary>The state of SMS MFA.</summary>
    [JsonPolymorphic(TypeDiscriminatorPropertyName = "$type")]
    [JsonDerivedType(typeof(SmsMfaInformationSet), "set")]
    [JsonDerivedType(typeof(SmsMfaInformationUnknown), "unknown")]
    [JsonDerivedType(typeof(SmsMfaInformationNotEnabled), "notEnabled")]
    [SuppressMessage(
        "Design",
        "CA1040:Avoid empty interfaces",
        Justification = "Base type for a discriminated union."
    )]
    public interface ISmsMfaInformation;

    /// <summary>SMS MFA is set up.</summary>
    /// <param name="UpdatedAt">When the method was last updated, or <see langword="null"/> if not recorded.</param>
    /// <param name="PhoneNumber">The obfuscated phone number that codes are sent to. If the phone number is <see langword="null"/> it could not be found.</param>
    public record SmsMfaInformationSet(DateTime? UpdatedAt, string? PhoneNumber)
        : ISmsMfaInformation;

    /// <summary>SMS MFA state could not be retrieved.</summary>
    public record SmsMfaInformationUnknown : ISmsMfaInformation;

    /// <summary>SMS MFA is not set up.</summary>
    public record SmsMfaInformationNotEnabled : ISmsMfaInformation;
}
