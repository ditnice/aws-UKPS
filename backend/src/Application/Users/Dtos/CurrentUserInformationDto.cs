using System.Diagnostics.CodeAnalysis;
using UKPS.Api.Application.Authentication.Dtos;
using UKPS.Api.Persistence.Enums;

namespace UKPS.Api.Application.Users.Dtos;

/// <summary>
/// Represents the information for the currently authenticated user, including
/// their multi-factor authentication (MFA) settings.
/// </summary>
public sealed record CurrentUserInformationDto : CompleteUserInformationDto
{
    /// <inheritdoc cref="CompleteUserInformationDto()"/>
    public CurrentUserInformationDto() { }

    /// <inheritdoc cref="CompleteUserInformationDto(MfaMethod?, MfaMethod?, string, bool, UserInformationDto)"/>
    [SetsRequiredMembers]
    public CurrentUserInformationDto(
        MfaMethod? mfaMethod,
        MfaMethod? backupMfaMethod,
        string mfaPhoneNumber,
        bool hasMultipleOrganisations,
        UserInformationDto userInformationDto
    )
        : base(
            mfaMethod,
            backupMfaMethod,
            mfaPhoneNumber,
            hasMultipleOrganisations,
            userInformationDto
        ) { }

    /// <summary>
    /// Gets the approval body the user acts for in their selected organisation, if it is one.
    /// </summary>
    public ApprovalBody? ApprovalBody { get; init; }
}
