namespace UKPS.Api.Application.Users.Dtos;

/// <summary>
/// Represents the multi-factor authentication (MFA) methods a user has set up.
/// </summary>
/// <remarks>
/// <para>
/// An instance is in one of two states:
/// </para>
/// <list type="bullet">
///   <item>
///     <description>
///     <b>Known</b> (<see cref="Unknown"/> is <see langword="false"/>): each MFA method
///     property holds that method's details, or <see langword="null"/> if the user has
///     not set it up.
///     </description>
///   </item>
///   <item>
///     <description>
///     <b>Unknown</b> (<see cref="Unknown"/> is <see langword="true"/>): the user's MFA
///     setup could not be found. Every MFA method property is <see langword="null"/>,
///     and that does not mean the methods are missing.
///     </description>
///   </item>
/// </list>
/// <para>
/// Use <see cref="UnknownInformation"/> to create an unknown instance. Callers should check
/// <see cref="Unknown"/> before reading the method properties, so "no MFA set up" is not
/// confused with "MFA status unknown".
/// </para>
/// </remarks>
public record MfaInformationDto
{
    /// <summary>
    /// Gets the details of the user's authenticator app MFA.
    /// </summary>
    /// <value>
    /// The authenticator app details, or <see langword="null"/> if the user has not set up
    /// an authenticator app or if <see cref="Unknown"/> is <see langword="true"/>.
    /// </value>
    public required AuthAppMfaInformation? AuthApp { get; init; }

    /// <summary>
    /// Gets the details of the user's SMS MFA.
    /// </summary>
    /// <value>
    /// The SMS MFA details, or <see langword="null"/> if the user has not set up SMS MFA
    /// or if <see cref="Unknown"/> is <see langword="true"/>.
    /// </value>
    public required SmsMfaInformation? Sms { get; init; }

    /// <summary>
    /// Gets a value indicating whether the user's MFA setup could not be found.
    /// </summary>
    /// <value>
    /// <see langword="true"/> if the MFA setup is unknown. In that case
    /// <see cref="AuthApp"/> and <see cref="Sms"/> are always <see langword="null"/> and say
    /// nothing about which methods the user has. Otherwise, <see langword="false"/>.
    /// </value>
    public bool Unknown { get; private set; }

    /// <summary>
    /// Creates an instance that represents an MFA setup that could not be found.
    /// </summary>
    /// <returns>
    /// A new <see cref="MfaInformationDto"/> with <see cref="Unknown"/> set to
    /// <see langword="true"/> and every MFA method set to <see langword="null"/>.
    /// </returns>
    public static MfaInformationDto UnknownInformation()
    {
        return new()
        {
            AuthApp = null,
            Sms = null,
            Unknown = true,
        };
    }

    /// <summary>
    /// Represents an authenticator app the user has set up for MFA.
    /// </summary>
    /// <param name="UpdatedAt">The date and time the authenticator app was set up or last changed, or <see langword="null"/> if not recorded.</param>
    public record AuthAppMfaInformation(DateTime? UpdatedAt);

    /// <summary>
    /// Represents SMS MFA the user has set up.
    /// </summary>
    /// <param name="UpdatedAt">The date and time SMS MFA was set up or last changed, or <see langword="null"/> if not recorded.</param>
    /// <param name="PhoneNumber">The phone number that MFA codes are sent to.</param>
    public record SmsMfaInformation(DateTime? UpdatedAt, string PhoneNumber);
}
