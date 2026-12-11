using System.Diagnostics.CodeAnalysis;
using UKPS.Api.Application.Authentication.Dtos;

namespace UKPS.Api.Application.Users.Dtos;

/// <summary>
/// Base record for complete user information, extending <see cref="UserInformationDto"/>
/// with the user's multi-factor authentication (MFA) settings and organisation
/// selection information.
/// </summary>
/// <remarks>
/// Use <see cref="CurrentUserInformationDto"/> for the authenticated user's own details,
/// or <see cref="UserInformationAdminViewDto"/> for a user's details as viewed by a super user.
/// </remarks>
public abstract record CompleteUserInformationDto : UserInformationDto
{
    /// <summary>
    /// Gets the MFA method in use for the current user, or <see langword="null"/> when no method is known.
    /// </summary>
    public required MfaMethod? MfaMethod { get; init; }

    /// <summary>
    /// Gets the backup MFA method configured for the user.
    /// </summary>
    public required MfaMethod? BackupMfaMethod { get; init; }

    /// <summary>
    /// Gets the obfuscated phone number used for SMS MFA, if applicable.
    /// </summary>
    public required string MfaPhoneNumber { get; init; }

    /// <summary>
    /// Gets whether the user can select more than one organisation.
    /// </summary>
    public bool HasMultipleOrganisations { get; init; }

    /// <summary>
    /// Initializes a new instance of the <see cref="CompleteUserInformationDto"/> record.
    /// </summary>
    /// <remarks>
    /// Intended for object initializers and serializers. All required members
    /// must be set when using this constructor.
    /// </remarks>
    protected CompleteUserInformationDto() { }

    /// <summary>
    /// Initializes a new instance of the <see cref="CompleteUserInformationDto"/> record
    /// by copying an existing <see cref="UserInformationDto"/> and adding the
    /// current user's MFA details and organisation selection information.
    /// </summary>
    /// <param name="mfaMethod">The MFA method in use for the current user.</param>
    /// <param name="backupMfaMethod">The backup MFA method configured.</param>
    /// <param name="mfaPhoneNumber">
    /// The obfuscated phone number used for SMS MFA, if applicable.
    /// </param>
    /// <param name="hasMultipleOrganisations">
    /// Whether the current user can select more than one organisation.
    /// </param>
    /// <param name="userInformationDto">
    /// The base user information to copy into this instance.
    /// </param>
    [SetsRequiredMembers]
    protected CompleteUserInformationDto(
        MfaMethod? mfaMethod,
        MfaMethod? backupMfaMethod,
        string mfaPhoneNumber,
        bool hasMultipleOrganisations,
        UserInformationDto userInformationDto
    )
        : base(userInformationDto)
    {
        MfaMethod = mfaMethod;
        BackupMfaMethod = backupMfaMethod;
        MfaPhoneNumber = mfaPhoneNumber;
        HasMultipleOrganisations = hasMultipleOrganisations;
    }
}
