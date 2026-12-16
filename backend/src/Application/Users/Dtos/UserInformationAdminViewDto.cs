using System.Diagnostics.CodeAnalysis;

namespace UKPS.Api.Application.Users.Dtos;

/// <summary>
/// Represents the information about a user within an organisation as viewed by a super user,
/// including their multi-factor authentication (MFA) settings.
/// </summary>
public sealed record UserInformationAdminViewDto : CompleteUserInformationDto
{
    /// <inheritdoc cref="CompleteUserInformationDto()"/>
    public UserInformationAdminViewDto() { }

    /// <inheritdoc cref="CompleteUserInformationDto(MfaInformationDto, bool, UserInformationDto)"/>
    [SetsRequiredMembers]
    public UserInformationAdminViewDto(
        MfaInformationDto mfaInformation,
        bool hasMultipleOrganisations,
        UserInformationDto userInformationDto
    )
        : base(mfaInformation, hasMultipleOrganisations, userInformationDto) { }
}
