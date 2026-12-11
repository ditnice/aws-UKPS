using System.Diagnostics.CodeAnalysis;
using UKPS.Api.Application.Authentication.Dtos;

namespace UKPS.Api.Application.Users.Dtos;

/// <summary>
/// Represents the information about a user within an organisation as viewed by a super user,
/// including their multi-factor authentication (MFA) settings.
/// </summary>
public sealed record UserInformationAdminViewDto : CompleteUserInformationDto
{
    /// <inheritdoc cref="CompleteUserInformationDto()"/>
    public UserInformationAdminViewDto() { }

    /// <inheritdoc cref="CompleteUserInformationDto(MfaMethod?, MfaMethod?, string, bool, UserInformationDto)"/>
    [SetsRequiredMembers]
    public UserInformationAdminViewDto(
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
}
