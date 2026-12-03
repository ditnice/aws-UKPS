using System.ComponentModel.DataAnnotations;
using UKPS.Api.WebApi.Validators;

namespace UKPS.Api.Application.Organisations.Dtos;

/// <summary>
/// The details given when an organisation registers to use UK PharmaScan.
/// </summary>
public sealed record RegisterOrganisationCommandDto
{
    /// <summary>
    /// Gets the type of organisation being registered.
    /// </summary>
    [Required]
    public required OrganisationRegistrationType OrganisationType { get; init; }

    /// <summary>
    /// Gets the organisation's full registered name.
    /// </summary>
    [Required]
    [NotEmptyOrWhitespace]
    public required string OrganisationName { get; init; }

    /// <summary>
    /// Gets the head office address.
    /// </summary>
    [Required]
    [NotEmptyOrWhitespace]
    public required string HeadOfficeAddress { get; init; }

    /// <summary>
    /// Gets the head office email address.
    /// </summary>
    [Required]
    [EmailAddress]
    public required string HeadOfficeEmail { get; init; }

    /// <summary>
    /// Gets the head office phone number.
    /// </summary>
    [Required]
    [PhoneNumber]
    public required string HeadOfficeTelephone { get; init; }

    /// <summary>
    /// Gets the full name of the person who will sign the user agreement.
    /// </summary>
    [Required]
    [NotEmptyOrWhitespace]
    public required string SigningAuthorityName { get; init; }

    /// <summary>
    /// Gets the signing authority's role within the organisation.
    /// </summary>
    [Required]
    [NotEmptyOrWhitespace]
    public required string SigningAuthorityRole { get; init; }

    /// <summary>
    /// Gets the email address the user agreement is sent to for signing.
    /// </summary>
    [Required]
    [EmailAddress]
    public required string SigningAuthorityEmail { get; init; }

    /// <summary>
    /// Gets the full name of the person registering, who becomes the champion user.
    /// </summary>
    [Required]
    [NotEmptyOrWhitespace]
    public required string ChampionFullName { get; init; }

    /// <summary>
    /// Gets the champion's email address, where their account setup link is sent.
    /// </summary>
    [Required]
    [EmailAddress]
    public required string ChampionEmail { get; init; }

    /// <summary>
    /// Gets the champion's phone number.
    /// </summary>
    [Required]
    [PhoneNumber]
    public required string ChampionTelephone { get; init; }
}
